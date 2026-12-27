using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AntigravityProxyApp
{    public static class KillSwitchManager
    {
        private const string RulePrefix = "ZeroG_KS_";
        private const string RuleGroup = "ZeroG Kill Switch";
        private const int PROFILE_DOMAIN = 1;
        private const int PROFILE_PRIVATE = 2;
        private const int PROFILE_PUBLIC = 4;
        private const int DIR_OUT = 2;
        private const int ACTION_BLOCK = 0;
        private const int ACTION_ALLOW = 1;
        private const int PROTO_TCP = 6;
        private const int PROTO_UDP = 17;

        private static readonly object _ksLock = new object();
        private static long _ruleGenCounter = 0;
        public static volatile KillSwitchState CurrentState = KillSwitchState.Disabled;
        public static volatile string LastError = "";

        public static string StateFile
        {
            get { return Path.Combine(AppCore.AppRoot, "ks_state.json"); }
        }

        private static object CreateFwPolicy()
        {
            Type t = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (t == null) throw new InvalidOperationException("HNetCfg.FwPolicy2 COM type unavailable");
            return Activator.CreateInstance(t);
        }

        private static object CreateFwRule()
        {
            Type t = Type.GetTypeFromProgID("HNetCfg.FwRule");
            if (t == null) throw new InvalidOperationException("HNetCfg.FwRule COM type unavailable");
            return Activator.CreateInstance(t);
        }

        private static object ComGet(object obj, string prop)
        {
            return obj.GetType().InvokeMember(prop, BindingFlags.GetProperty, null, obj, null);
        }

        private static void ComSet(object obj, string prop, object val)
        {
            obj.GetType().InvokeMember(prop, BindingFlags.SetProperty, null, obj, new object[] { val });
        }

        private static object ComGetIdx(object obj, string prop, int idx)
        {
            return obj.GetType().InvokeMember(prop, BindingFlags.GetProperty, null, obj, new object[] { idx });
        }

        private static void ComSetIdx(object obj, string prop, int idx, object val)
        {
            obj.GetType().InvokeMember(prop, BindingFlags.SetProperty, null, obj, new object[] { idx, val });
        }

        private static object ComCall(object obj, string method, params object[] args)
        {
            return obj.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, obj, args);
        }

        public static KillSwitchStateFile LoadStateFile()
        {
            string notice;
            string json = SettingsStorage.ReadJsonWithBackupRecovery(StateFile, out notice);
            if (!string.IsNullOrEmpty(notice)) AppCore.Log("KS LoadStateFile: " + notice);
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    var ser = new JavaScriptSerializer();
                    var st = ser.Deserialize<KillSwitchStateFile>(json);
                    if (st != null)
                    {
                        if (st.cachedProxyIps == null) st.cachedProxyIps = new List<string>();
                        return st;
                    }
                }
                catch (Exception ex) { AppCore.Log("KS LoadStateFile parse: " + ex.Message); }
            }
            return null;
        }

        private static bool SaveStateFile(KillSwitchStateFile st)
        {
            try
            {
                var ser = new JavaScriptSerializer();
                string json = ser.Serialize(st);
                SettingsStorage.WriteTextAtomicWithBackup(StateFile, json, true, true, true);
                return true;
            }
            catch (Exception ex)
            {
                AppCore.Log("KS SaveStateFile: " + ex.Message);
                return false;
            }
        }

        private static void DeleteStateFile()
        {
            string bak = SettingsStorage.GetBackupPath(StateFile);
            try
            {
                if (File.Exists(StateFile)) File.Delete(StateFile);
            }
            catch (Exception ex) { AppCore.Log("KS DeleteStateFile: " + ex.Message); }
            try
            {
                if (File.Exists(bak)) File.Delete(bak);
            }
            catch (Exception ex) { AppCore.Log("KS DeleteStateFile(.bak): " + ex.Message); }
        }

        private static string NextGenerationPrefix()
        {
            long g = System.Threading.Interlocked.Increment(ref _ruleGenCounter);
            return RulePrefix + "G" + g + "_" + ((DateTime.UtcNow.Ticks & 0xFFFFF).ToString("X")) + "_";
        }

        private static int CountRulesInternal(object policy)
        {
            return CollectOurRuleNames(policy).Count;
        }

        public static int CountActiveRules()
        {
            try
            {
                object policy = CreateFwPolicy();
                return CountRulesInternal(policy);
            }
            catch { return 0; }
        }

        public static bool HasLingeringLock()
        {
            if (File.Exists(StateFile)) return true;
            return CountActiveRules() > 0;
        }

        private static List<string> CollectOurRuleNames(object policy)
        {
            object rules = ComGet(policy, "Rules");
            var names = new List<string>();
            foreach (object r in (IEnumerable)rules)
            {
                try
                {
                    string name = (ComGet(r, "Name") as string) ?? "";
                    string grp = (ComGet(r, "Grouping") as string) ?? "";
                    if (name.StartsWith(RulePrefix, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(grp, RuleGroup, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrEmpty(name)) names.Add(name);
                    }
                }
                catch { }
            }
            return names;
        }

        private static List<string> RemoveRulesByNamesChecked(object policy, IEnumerable<string> names)
        {
            var errors = new List<string>();
            if (names == null) return errors;
            object rules = ComGet(policy, "Rules");
            foreach (var n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                try { ComCall(rules, "Remove", n); }
                catch (Exception ex)
                {
                    string msg = "Не удалось удалить правило " + n + ": " + ex.Message;
                    errors.Add(msg);
                    AppCore.Log("KS " + msg);
                }
            }
            return errors;
        }

        private static void RemoveRulesByNames(object policy, IEnumerable<string> names)
        {
            RemoveRulesByNamesChecked(policy, names);
        }

        private static bool VerifyProtectionActiveInternal(object policy, string mode, List<string> expectedRuleNames, bool requireOutboundBlock)
        {
            try
            {
                bool vDom = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN));
                bool vPriv = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE));
                bool vPub = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC));
                if (!vDom || !vPriv || !vPub)
                {
                    LastError = "Не удалось подтвердить включение Windows Firewall на всех профилях";
                    return false;
                }
                if (requireOutboundBlock)
                {
                    int oDom = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_DOMAIN));
                    int oPriv = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PRIVATE));
                    int oPub = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PUBLIC));
                    if (oDom != ACTION_BLOCK || oPriv != ACTION_BLOCK || oPub != ACTION_BLOCK)
                    {
                        LastError = "Не удалось подтвердить политику DefaultOutboundAction=Block в Windows Firewall";
                        return false;
                    }
                }

                if (expectedRuleNames != null && expectedRuleNames.Count > 0)
                {
                    object rules = ComGet(policy, "Rules");
                    var enabledNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (object r in (IEnumerable)rules)
                    {
                        try
                        {
                            string rName = (ComGet(r, "Name") as string) ?? "";
                            bool rEnabled = Convert.ToBoolean(ComGet(r, "Enabled"));
                            if (!string.IsNullOrEmpty(rName) && rEnabled)
                            {
                                enabledNames.Add(rName);
                            }
                        }
                        catch { }
                    }
                    int missing = 0;
                    foreach (var exp in expectedRuleNames)
                    {
                        if (!enabledNames.Contains(exp)) missing++;
                    }
                    if (missing > 0)
                    {
                        LastError = string.Format("Не удалось подтвердить {0} правил(а) Kill Switch в Windows Firewall (режим {1})", missing, mode);
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                AppCore.Log("KS VerifyProtectionActive error: " + ex.Message);
                LastError = "Ошибка проверки активных правил Windows Firewall: " + ex.Message;
                return false;
            }
        }

        private static void RemoveAllOurRules(object policy)
        {
            RemoveRulesByNames(policy, CollectOurRuleNames(policy));
        }

        private static void AddRuleTracked(object rules, string name, int action, string appPath, string remoteAddrs, int proto, string remotePorts, string interfaceName, List<string> createdNames)
        {
            object[] ifaces = string.IsNullOrEmpty(interfaceName) ? null : new object[] { interfaceName };
            AddRuleIfacesTracked(rules, name, action, appPath, remoteAddrs, proto, remotePorts, ifaces, createdNames);
        }

        private static void AddRuleIfacesTracked(object rules, string name, int action, string appPath, string remoteAddrs, int proto, string remotePorts, object[] interfaceNames, List<string> createdNames)
        {
            object rule = CreateFwRule();
            ComSet(rule, "Name", name);
            ComSet(rule, "Grouping", RuleGroup);
            ComSet(rule, "Description", "ZeroG Fail-Closed Kill Switch rule");
            ComSet(rule, "Direction", DIR_OUT);
            ComSet(rule, "Action", action);
            ComSet(rule, "Profiles", int.MaxValue);
            ComSet(rule, "Enabled", true);
            if (!string.IsNullOrEmpty(appPath)) ComSet(rule, "ApplicationName", appPath);
            if (!string.IsNullOrEmpty(remoteAddrs)) ComSet(rule, "RemoteAddresses", remoteAddrs);
            if (proto > 0) ComSet(rule, "Protocol", proto);
            if (!string.IsNullOrEmpty(remotePorts)) ComSet(rule, "RemotePorts", remotePorts);
            if (interfaceNames != null && interfaceNames.Length > 0)
            {
                ComSet(rule, "Interfaces", interfaceNames);
            }
            ComCall(rules, "Add", rule);
            if (createdNames != null) createdNames.Add(name);
        }

        private struct Ipv4Range
        {
            public ulong Start;
            public ulong End;
            public Ipv4Range(ulong start, ulong end) { Start = start; End = end; }
        }

        private static string FormatIpv4(uint ip)
        {
            return ((ip >> 24) & 0xFF) + "." + ((ip >> 16) & 0xFF) + "." + ((ip >> 8) & 0xFF) + "." + (ip & 0xFF);
        }

        public static string BuildExternalBlockIpv4(bool allowLan, List<string> excludeIps)
        {
            var excl = new List<Ipv4Range>();
            // Always exclude IPv4 loopback
            excl.Add(new Ipv4Range(0x7F000000UL, 0x7FFFFFFFUL));
            if (allowLan)
            {
                excl.Add(new Ipv4Range(0x0A000000UL, 0x0AFFFFFFUL)); // 10.0.0.0/8
                excl.Add(new Ipv4Range(0xA9FE0000UL, 0xA9FEFFFFUL)); // 169.254.0.0/16
                excl.Add(new Ipv4Range(0xAC100000UL, 0xAC1FFFFFUL)); // 172.16.0.0/12
                excl.Add(new Ipv4Range(0xC0A80000UL, 0xC0A8FFFFUL)); // 192.168.0.0/16
                excl.Add(new Ipv4Range(0xE0000000UL, 0xFFFFFFFFUL)); // 224.0.0.0/4 + broadcast
            }
            if (excludeIps != null)
            {
                foreach (var raw in excludeIps)
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    IPAddress addr;
                    if (IPAddress.TryParse(raw.Trim(), out addr) && addr.AddressFamily == AddressFamily.InterNetwork)
                    {
                        byte[] b = addr.GetAddressBytes();
                        ulong v = ((ulong)b[0] << 24) | ((ulong)b[1] << 16) | ((ulong)b[2] << 8) | (ulong)b[3];
                        excl.Add(new Ipv4Range(v, v));
                    }
                }
            }
            excl.Sort((a, b) =>
            {
                int c = a.Start.CompareTo(b.Start);
                return c != 0 ? c : a.End.CompareTo(b.End);
            });

            var merged = new List<Ipv4Range>();
            foreach (var r in excl)
            {
                if (merged.Count == 0)
                {
                    merged.Add(r);
                }
                else
                {
                    var last = merged[merged.Count - 1];
                    if (r.Start <= last.End + 1UL)
                    {
                        if (r.End > last.End) last.End = r.End;
                        merged[merged.Count - 1] = last;
                    }
                    else
                    {
                        merged.Add(r);
                    }
                }
            }

            var parts = new List<string>();
            ulong cur = 0UL;
            const ulong MAX_V4 = 0xFFFFFFFFUL;
            foreach (var r in merged)
            {
                if (r.Start > cur)
                {
                    ulong end = r.Start - 1UL;
                    parts.Add(cur == end ? FormatIpv4((uint)cur) : FormatIpv4((uint)cur) + "-" + FormatIpv4((uint)end));
                }
                if (r.End >= MAX_V4)
                {
                    cur = MAX_V4 + 1UL;
                    break;
                }
                if (r.End + 1UL > cur) cur = r.End + 1UL;
            }
            if (cur <= MAX_V4)
            {
                parts.Add(cur == MAX_V4 ? FormatIpv4((uint)cur) : FormatIpv4((uint)cur) + "-" + FormatIpv4((uint)MAX_V4));
            }
            return string.Join(",", parts.ToArray());
        }

        private struct UInt128Val : IComparable<UInt128Val>
        {
            public ulong Hi;
            public ulong Lo;

            public UInt128Val(ulong hi, ulong lo) { Hi = hi; Lo = lo; }

            public int CompareTo(UInt128Val other)
            {
                int c = Hi.CompareTo(other.Hi);
                return c != 0 ? c : Lo.CompareTo(other.Lo);
            }

            public UInt128Val AddOne()
            {
                if (Lo == ulong.MaxValue) return new UInt128Val(Hi + 1UL, 0UL);
                return new UInt128Val(Hi, Lo + 1UL);
            }

            public UInt128Val SubOne()
            {
                if (Lo == 0UL) return new UInt128Val(Hi - 1UL, ulong.MaxValue);
                return new UInt128Val(Hi, Lo - 1UL);
            }

            public static UInt128Val FromIpv6Bytes(byte[] b)
            {
                ulong hi = 0UL;
                ulong lo = 0UL;
                for (int i = 0; i < 8; i++) hi = (hi << 8) | b[i];
                for (int i = 8; i < 16; i++) lo = (lo << 8) | b[i];
                return new UInt128Val(hi, lo);
            }

            public string ToIpv6String()
            {
                byte[] b = new byte[16];
                ulong hi = Hi;
                ulong lo = Lo;
                for (int i = 7; i >= 0; i--) { b[i] = (byte)(hi & 0xFF); hi >>= 8; }
                for (int i = 15; i >= 8; i--) { b[i] = (byte)(lo & 0xFF); lo >>= 8; }
                return new IPAddress(b).ToString();
            }
        }

        private struct Ipv6Range
        {
            public UInt128Val Start;
            public UInt128Val End;
            public Ipv6Range(UInt128Val start, UInt128Val end) { Start = start; End = end; }
        }

        public static string BuildExternalBlockIpv6(bool allowLan, List<string> excludeIps)
        {
            var exclV6 = new List<UInt128Val>();
            if (excludeIps != null)
            {
                foreach (var raw in excludeIps)
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    string s = raw.Trim();
                    int pct = s.IndexOf('%');
                    if (pct > 0) s = s.Substring(0, pct);
                    IPAddress addr;
                    if (IPAddress.TryParse(s, out addr) && addr.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        exclV6.Add(UInt128Val.FromIpv6Bytes(addr.GetAddressBytes()));
                    }
                }
            }
            if (exclV6.Count == 0)
            {
                return allowLan ? "2000::/3" : "2000::/3,fc00::/7,fe80::/10";
            }

            var ranges = new List<Ipv6Range>();
            ranges.Add(new Ipv6Range(
                new UInt128Val(0x2000000000000000UL, 0x0000000000000000UL),
                new UInt128Val(0x3FFFFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)));
            if (!allowLan)
            {
                ranges.Add(new Ipv6Range(
                    new UInt128Val(0xFC00000000000000UL, 0x0000000000000000UL),
                    new UInt128Val(0xFDFFFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)));
                ranges.Add(new Ipv6Range(
                    new UInt128Val(0xFE80000000000000UL, 0x0000000000000000UL),
                    new UInt128Val(0xFEBFFFFFFFFFFFFFUL, 0xFFFFFFFFFFFFFFFFUL)));
            }

            foreach (var ip in exclV6)
            {
                var next = new List<Ipv6Range>();
                foreach (var r in ranges)
                {
                    if (ip.CompareTo(r.Start) < 0 || ip.CompareTo(r.End) > 0)
                    {
                        next.Add(r);
                    }
                    else
                    {
                        if (ip.CompareTo(r.Start) > 0)
                            next.Add(new Ipv6Range(r.Start, ip.SubOne()));
                        if (ip.CompareTo(r.End) < 0)
                            next.Add(new Ipv6Range(ip.AddOne(), r.End));
                    }
                }
                ranges = next;
            }

            var parts = new List<string>();
            foreach (var r in ranges)
            {
                parts.Add(r.Start.CompareTo(r.End) == 0
                    ? r.Start.ToIpv6String()
                    : r.Start.ToIpv6String() + "-" + r.End.ToIpv6String());
            }
            return string.Join(",", parts.ToArray());
        }

        public static object[] GetNonTunInterfaceNames()
        {
            var list = new List<object>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (string.Equals(ni.Name, "AntigravityTUN", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrEmpty(ni.Name) && !list.Contains(ni.Name))
                        list.Add(ni.Name);
                }
            }
            catch { }
            return list.ToArray();
        }

        private static bool EnsureBaselineSaved(object policy, string mode, List<string> cachedIps, bool modifyingOutbound, bool modifyingFirewallEnabled)
        {
            var existing = LoadStateFile();
            if (existing != null && existing.baselineValid)
            {
                existing.systemPolicyModified = existing.systemPolicyModified || modifyingOutbound;
                existing.firewallEnabledModified = existing.firewallEnabledModified || modifyingFirewallEnabled;
                existing.lastMode = mode;
                if (cachedIps != null && cachedIps.Count > 0)
                {
                    if (existing.cachedProxyIps == null) existing.cachedProxyIps = new List<string>();
                    foreach (var cip in cachedIps)
                        if (!string.IsNullOrEmpty(cip) && !existing.cachedProxyIps.Contains(cip))
                            existing.cachedProxyIps.Add(cip);
                }
                if (!SaveStateFile(existing))
                {
                    LastError = "Не удалось обновить резервную копию политик Windows Firewall (ks_state.json)";
                    return false;
                }
                return true;
            }

            int origOutDom;
            int origOutPriv;
            int origOutPub;
            bool origEnDom;
            bool origEnPriv;
            bool origEnPub;
            try
            {
                origOutDom = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_DOMAIN));
                origOutPriv = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PRIVATE));
                origOutPub = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PUBLIC));
                origEnDom = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN));
                origEnPriv = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE));
                origEnPub = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC));
                if ((origOutDom != 0 && origOutDom != 1) ||
                    (origOutPriv != 0 && origOutPriv != 1) ||
                    (origOutPub != 0 && origOutPub != 1))
                {
                    LastError = "Не удалось сохранить резервную копию политик Windows Firewall";
                    return false;
                }
            }
            catch (Exception ex)
            {
                AppCore.Log("KS EnsureBaselineSaved read error: " + ex.Message);
                LastError = "Не удалось сохранить резервную копию политик Windows Firewall";
                return false;
            }

            var st = new KillSwitchStateFile();
            st.baselineValid = true;
            st.systemPolicyModified = modifyingOutbound;
            st.firewallEnabledModified = modifyingFirewallEnabled;
            st.lastMode = mode;
            st.origOutDomain = origOutDom;
            st.origOutPrivate = origOutPriv;
            st.origOutPublic = origOutPub;
            st.origEnabledDomain = origEnDom;
            st.origEnabledPrivate = origEnPriv;
            st.origEnabledPublic = origEnPub;
            if (cachedIps != null && cachedIps.Count > 0)
            {
                st.cachedProxyIps = new List<string>(cachedIps);
            }

            if (!SaveStateFile(st))
            {
                LastError = "Не удалось записать резервную копию политик Windows Firewall (ks_state.json)";
                return false;
            }
            return true;
        }

        private static bool EnsureFirewallEnabledAndVerified(object policy, string mode, bool setOutboundBlock, List<string> cachedIps)
        {
            bool enDom;
            bool enPriv;
            bool enPub;
            try
            {
                enDom = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN));
                enPriv = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE));
                enPub = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC));
            }
            catch (Exception ex)
            {
                AppCore.Log("KS EnsureFirewallEnabled read error: " + ex.Message);
                LastError = "Служба Windows Firewall недоступна";
                return false;
            }

            bool anyDisabled = !enDom || !enPriv || !enPub;
            if (setOutboundBlock || anyDisabled)
            {
                if (!EnsureBaselineSaved(policy, mode, cachedIps, setOutboundBlock, anyDisabled || setOutboundBlock))
                    return false;
            }

            try
            {
                if (anyDisabled || setOutboundBlock)
                {
                    ComSetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN, true);
                    ComSetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE, true);
                    ComSetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC, true);
                }
                if (setOutboundBlock)
                {
                    ComSetIdx(policy, "DefaultOutboundAction", PROFILE_DOMAIN, ACTION_BLOCK);
                    ComSetIdx(policy, "DefaultOutboundAction", PROFILE_PRIVATE, ACTION_BLOCK);
                    ComSetIdx(policy, "DefaultOutboundAction", PROFILE_PUBLIC, ACTION_BLOCK);
                }
            }
            catch (Exception ex)
            {
                AppCore.Log("KS EnsureFirewallEnabled write error: " + ex.Message);
                LastError = "Не удалось изменить политики Windows Firewall: " + ex.Message;
                return false;
            }

            try
            {
                bool vDom = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_DOMAIN));
                bool vPriv = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PRIVATE));
                bool vPub = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", PROFILE_PUBLIC));
                if (!vDom || !vPriv || !vPub)
                {
                    LastError = "Windows Firewall отключён (возможно, групповой политикой или антивирусом) — Kill Switch не может блокировать трафик";
                    return false;
                }
                if (setOutboundBlock)
                {
                    int oDom = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_DOMAIN));
                    int oPriv = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PRIVATE));
                    int oPub = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", PROFILE_PUBLIC));
                    if (oDom != ACTION_BLOCK || oPriv != ACTION_BLOCK || oPub != ACTION_BLOCK)
                    {
                        LastError = "Не удалось применить политику исходящего трафика Block в Windows Firewall";
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                AppCore.Log("KS EnsureFirewallEnabled verify error: " + ex.Message);
                LastError = "Не удалось проверить состояние Windows Firewall после применения";
                return false;
            }
            return true;
        }

        public static bool RestoreSystemOutboundIfNeeded(object policy, bool restoreFirewallEnabled, out string restoreError)
        {
            restoreError = "";
            var st = LoadStateFile();
            if (st == null)
            {
                return true;
            }
            if (!st.baselineValid)
            {
                if (!st.systemPolicyModified && !st.firewallEnabledModified)
                {
                    return true;
                }
                restoreError = "Нет достоверной резервной копии политик Windows Firewall (baselineValid=false) — политики не изменены, файл состояния сохранён";
                AppCore.Log("KS Restore: " + restoreError);
                return false;
            }

            var errs = new List<string>();
            bool wasPolicyMod = st.systemPolicyModified;
            bool changed = false;

            if (wasPolicyMod)
            {
                int[] profs = { PROFILE_DOMAIN, PROFILE_PRIVATE, PROFILE_PUBLIC };
                string[] pNames = { "Domain", "Private", "Public" };
                int[] origOut = { st.origOutDomain, st.origOutPrivate, st.origOutPublic };
                bool outAllOk = true;
                for (int i = 0; i < profs.Length; i++)
                {
                    if (origOut[i] != 0 && origOut[i] != 1)
                    {
                        outAllOk = false;
                        errs.Add("Недопустимое исходное значение DefaultOutboundAction для " + pNames[i]);
                        continue;
                    }
                    try
                    {
                        ComSetIdx(policy, "DefaultOutboundAction", profs[i], origOut[i]);
                        int actual = Convert.ToInt32(ComGetIdx(policy, "DefaultOutboundAction", profs[i]));
                        if (actual != origOut[i])
                        {
                            outAllOk = false;
                            errs.Add(string.Format("DefaultOutboundAction({0}) осталось {1} вместо {2}", pNames[i], actual, origOut[i]));
                        }
                    }
                    catch (Exception ex)
                    {
                        outAllOk = false;
                        errs.Add("DefaultOutboundAction(" + pNames[i] + "): " + ex.Message);
                    }
                }
                if (outAllOk)
                {
                    st.systemPolicyModified = false;
                    changed = true;
                }
            }

            if (restoreFirewallEnabled && (st.firewallEnabledModified || wasPolicyMod))
            {
                int[] profs = { PROFILE_DOMAIN, PROFILE_PRIVATE, PROFILE_PUBLIC };
                string[] pNames = { "Domain", "Private", "Public" };
                bool[] origEn = { st.origEnabledDomain, st.origEnabledPrivate, st.origEnabledPublic };
                bool enAllOk = true;
                for (int i = 0; i < profs.Length; i++)
                {
                    try
                    {
                        ComSetIdx(policy, "FirewallEnabled", profs[i], origEn[i]);
                        bool actual = Convert.ToBoolean(ComGetIdx(policy, "FirewallEnabled", profs[i]));
                        if (actual != origEn[i])
                        {
                            enAllOk = false;
                            errs.Add(string.Format("FirewallEnabled({0}) осталось {1} вместо {2}", pNames[i], actual, origEn[i]));
                        }
                    }
                    catch (Exception ex)
                    {
                        enAllOk = false;
                        errs.Add("FirewallEnabled(" + pNames[i] + "): " + ex.Message);
                    }
                }
                if (enAllOk)
                {
                    st.firewallEnabledModified = false;
                    changed = true;
                }
            }

            if (changed) SaveStateFile(st);
            if (errs.Count > 0)
            {
                restoreError = string.Join("; ", errs.ToArray());
                AppCore.Log("KS Restore errors: " + restoreError);
                return false;
            }
            return true;
        }

        private static List<string> ResolveHostIps(string host)
        {
            var ips = new List<string>();
            if (string.IsNullOrEmpty(host)) return ips;
            string h = host.Trim();
            IPAddress parsed;
            if (IPAddress.TryParse(h, out parsed))
            {
                ips.Add(parsed.ToString());
                return ips;
            }
            try
            {
                foreach (var a in Dns.GetHostAddresses(h))
                {
                    if (a.AddressFamily == AddressFamily.InterNetwork || a.AddressFamily == AddressFamily.InterNetworkV6)
                    {
                        string s = a.ToString();
                        int pct = s.IndexOf('%');
                        if (pct > 0) s = s.Substring(0, pct);
                        if (!ips.Contains(s)) ips.Add(s);
                    }
                }
            }
            catch { }
            return ips;
        }

        public static List<string> ResolveProtectedApps(AppSettings s)
        {
            var list = new List<string>();
            var ks = (s != null && s.killSwitch != null) ? s.killSwitch : new KillSwitchSettings();
            string selfExe = "";
            string xrayExe = "";
            try { selfExe = Path.GetFullPath(Application.ExecutablePath); } catch { }
            try { string xr = AppCore.FindXrayExe(); if (!string.IsNullOrEmpty(xr)) xrayExe = Path.GetFullPath(xr); } catch { }

            Action<string> addExe = p =>
            {
                if (string.IsNullOrEmpty(p)) return;
                try
                {
                    string full = Path.GetFullPath(p.Trim().Trim('"'));
                    if (!full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
                    if (!File.Exists(full)) return;
                    if (!string.IsNullOrEmpty(selfExe) && string.Equals(full, selfExe, StringComparison.OrdinalIgnoreCase)) return;
                    if (!string.IsNullOrEmpty(xrayExe) && string.Equals(full, xrayExe, StringComparison.OrdinalIgnoreCase)) return;
                    foreach (var ex in list)
                        if (string.Equals(ex, full, StringComparison.OrdinalIgnoreCase)) return;
                    list.Add(full);
                }
                catch { }
            };

            if (ks.protectBuiltInApps)
            {
                try
                {
                    foreach (var ag in AppCore.FindAllAntigravityApps())
                    {
                        addExe(ag);
                        foreach (var ls in AppCore.FindLanguageServers(ag)) addExe(ls);
                    }
                }
                catch { }
                try { foreach (var cx in AppCore.FindAllCodexAndSkydiveExes()) addExe(cx); } catch { }
                try { addExe(AppCore.FindOpenCodeGui()); } catch { }
                try { addExe(AppCore.FindOpenCodeCli()); } catch { }
            }

            if (ks.extraApps != null)
            {
                foreach (var ep in ks.extraApps) addExe(ep);
            }

            return list;
        }

        public static KillSwitchSnapshot GetSnapshot(AppSettings settings)
        {
            var ks = (settings != null && settings.killSwitch != null) ? settings.killSwitch : new KillSwitchSettings();
            int rules = CountActiveRules();
            int apps = ResolveProtectedApps(settings).Count;
            bool lingering = !ks.enabled && (File.Exists(StateFile) || rules > 0);
            return new KillSwitchSnapshot
            {
                State = CurrentState,
                ActiveRulesCount = rules,
                ProtectedAppsCount = apps,
                HasLingeringLock = lingering,
                RequiresAdmin = !AppCore.IsRunAsAdmin(),
                Mode = ks.NormalizedMode(),
                LastError = LastError
            };
        }

        public static void KillXrayProcesses()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("xray"))
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            p.Kill();
                            p.WaitForExit(1500);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static bool Apply(AppSettings settings, ProxyItem activeProxy, bool tunActive, bool lockedDown)
        {
            return Apply(settings, activeProxy, tunActive, lockedDown, true);
        }

        public static bool Apply(AppSettings settings, ProxyItem activeProxy, bool tunActive, bool lockedDown, bool allowRecoveryProbes)
        {
            lock (_ksLock)
            {
                return ApplyInternal(settings, activeProxy, tunActive, lockedDown, allowRecoveryProbes);
            }
        }

        private static bool ApplyInternal(AppSettings settings, ProxyItem activeProxy, bool tunActive, bool lockedDown, bool allowRecoveryProbes)
        {
            LastError = "";
            var ks = (settings != null && settings.killSwitch != null) ? settings.killSwitch : new KillSwitchSettings();
            string mode = ks.NormalizedMode();

            if (!ks.enabled)
            {
                return DisarmInternal();
            }

            if (mode == "system_tun" && !tunActive && !lockedDown)
            {
                if (!AppCore.IsRunAsAdmin())
                {
                    CurrentState = KillSwitchState.Standby;
                    return true;
                }
                DisarmInternal();
                CurrentState = KillSwitchState.Standby;
                return true;
            }

            if (!AppCore.IsRunAsAdmin())
            {
                LastError = "Требуются права администратора";
                return false;
            }

            try
            {
                object policy = CreateFwPolicy();
                object rules = ComGet(policy, "Rules");
                string genPrefix = NextGenerationPrefix();
                var createdNames = new List<string>();

                if (mode == "apps")
                {
                    var apps = ResolveProtectedApps(settings);
                    if (apps.Count == 0)
                    {
                        LastError = "Выберите хотя бы одно приложение для защиты";
                        return false;
                    }

                    // 1. Check and enable Windows Firewall across all profiles FIRST (saving baseline if any profile was off)
                    if (!EnsureFirewallEnabledAndVerified(policy, mode, false, null))
                    {
                        return false;
                    }

                    // 2. Snapshot old rules so they stay active during rule creation (zero leak window)
                    var oldRuleNames = CollectOurRuleNames(policy);

                    string remoteBlock = ks.allowLan
                        ? "0.0.0.0-9.255.255.255,11.0.0.0-126.255.255.255,128.0.0.0-169.253.255.255,169.255.0.0-172.15.255.255,172.32.0.0-192.167.255.255,192.169.0.0-223.255.255.255,2000::/3"
                        : "0.0.0.0-126.255.255.255,128.0.0.0-255.255.255.255,2000::/3,fc00::/7,fe80::/10";

                    object[] blockIfaces = null;
                    if (tunActive && !lockedDown && AppCore.TestTunActive())
                    {
                        var nonTun = GetNonTunInterfaceNames();
                        if (nonTun.Length > 0) blockIfaces = nonTun;
                    }

                    // 3. Add ALL new generation Block rules BEFORE removing any old rule
                    try
                    {
                        for (int i = 0; i < apps.Count; i++)
                        {
                            AddRuleIfacesTracked(rules, genPrefix + "Block_App_" + i, ACTION_BLOCK, apps[i], remoteBlock, 256, null, blockIfaces, createdNames);
                        }
                    }
                    catch
                    {
                        RemoveRulesByNames(policy, createdNames);
                        throw;
                    }

                    // 4. Verify all new rules are actually enabled in Windows Firewall BEFORE removing old rules
                    if (!VerifyProtectionActiveInternal(policy, mode, createdNames, false))
                    {
                        RemoveRulesByNames(policy, createdNames);
                        if (CountRulesInternal(policy) == 0) CurrentState = KillSwitchState.Disabled;
                        return false;
                    }

                    // 5. Only after all new rules are verified: kill xray if locked, restore system outbound if switching from system mode, remove old rules
                    if (lockedDown) KillXrayProcesses();
                    string restoreErr;
                    if (!RestoreSystemOutboundIfNeeded(policy, false, out restoreErr))
                    {
                        AppCore.Log("KS Apply(apps) outbound restore warning: " + restoreErr);
                    }
                    var rmErrs = RemoveRulesByNamesChecked(policy, oldRuleNames);
                    if (rmErrs.Count > 0) AppCore.Log("KS Apply(apps) old rule cleanup warnings: " + string.Join("; ", rmErrs.ToArray()));

                    var st = LoadStateFile() ?? new KillSwitchStateFile();
                    st.lastMode = mode;
                    SaveStateFile(st);

                    CurrentState = lockedDown ? KillSwitchState.Locked : KillSwitchState.Armed;
                    AppCore.Log(string.Format("KS Apply(apps): {0} rule(s), lockedDown={1}, gen={2}", apps.Count, lockedDown, genPrefix));
                    return true;
                }

                // System-wide mode ("system_always" or "system_tun")
                var prevState = LoadStateFile();
                var allProxyIps = new List<string>();
                var activeIps = new List<string>();
                if (activeProxy != null && !string.IsNullOrEmpty(activeProxy.host))
                {
                    activeIps = ResolveHostIps(activeProxy.host);
                    foreach (var ip in activeIps)
                        if (!allProxyIps.Contains(ip)) allProxyIps.Add(ip);
                }
                if (ks.autoFailover && settings != null && settings.proxies != null)
                {
                    foreach (var px in settings.proxies)
                    {
                        if (px != null && !string.IsNullOrEmpty(px.host))
                        {
                            foreach (var ip in ResolveHostIps(px.host))
                                if (!allProxyIps.Contains(ip)) allProxyIps.Add(ip);
                        }
                    }
                }
                if (prevState != null && prevState.cachedProxyIps != null)
                {
                    foreach (var cip in prevState.cachedProxyIps)
                        if (!string.IsNullOrEmpty(cip) && !allProxyIps.Contains(cip)) allProxyIps.Add(cip);
                }

                if (!lockedDown && activeIps.Count == 0)
                {
                    LastError = "Не удалось определить IP активного прокси-сервера";
                    return false;
                }

                // 1. Save verified baseline BEFORE modifying any firewall policy
                if (!EnsureBaselineSaved(policy, mode, allProxyIps, true, true))
                {
                    return false;
                }

                // 2. Snapshot old rules so existing protection stays active until new generation is ready
                var oldSysRuleNames = CollectOurRuleNames(policy);

                var excludeIps = new List<string>();
                if (!lockedDown || allowRecoveryProbes)
                {
                    excludeIps.AddRange(allProxyIps);
                }

                bool useTunScope = !lockedDown && tunActive && AppCore.TestTunActive();
                object[] sysBlockIfaces = null;
                if (useTunScope)
                {
                    var nonTun = GetNonTunInterfaceNames();
                    if (nonTun.Length > 0) sysBlockIfaces = nonTun;
                }

                try
                {
                    // Always allow local IPv4 loopback so 127.0.0.1:10808/10809 & UI probes work
                    // (Do NOT include ::1 — HNetCfg.FwRule throws E_INVALIDARG on ",::1"; IPv6 loopback is implicitly permitted)
                    AddRuleTracked(rules, genPrefix + "Allow_Loopback", ACTION_ALLOW, null, "127.0.0.0/8", 256, null, null, createdNames);

                    if (ks.allowLan)
                    {
                        AddRuleTracked(rules, genPrefix + "Allow_LAN", ACTION_ALLOW, null,
                            "10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,169.254.0.0/16,224.0.0.0/4,255.255.255.255,fe80::/10,fc00::/7",
                            256, null, null, createdNames);
                        AddRuleTracked(rules, genPrefix + "Allow_DHCP", ACTION_ALLOW, null, null, PROTO_UDP, "67-68", null, createdNames);
                    }

                    if ((!lockedDown || allowRecoveryProbes) && allProxyIps.Count > 0)
                    {
                        string selfExe = Path.GetFullPath(Application.ExecutablePath);
                        AddRuleTracked(rules, genPrefix + "Allow_Self_Probes", ACTION_ALLOW, selfExe,
                            string.Join(",", allProxyIps.ToArray()), PROTO_TCP, null, null, createdNames);
                    }

                    if (!lockedDown)
                    {
                        string xrayExe = AppCore.FindXrayExe();
                        if (!string.IsNullOrEmpty(xrayExe) && File.Exists(xrayExe) && activeIps.Count > 0)
                        {
                            string xrFull = Path.GetFullPath(xrayExe);
                            string activePort = (activeProxy != null && !string.IsNullOrEmpty(activeProxy.port)) ? activeProxy.port.Trim() : null;
                            string ipList = string.Join(",", activeIps.ToArray());
                            AddRuleTracked(rules, genPrefix + "Allow_Xray_Proxy_TCP", ACTION_ALLOW, xrFull, ipList, PROTO_TCP, activePort, null, createdNames);
                            if (activeProxy != null && activeProxy.NormalizedProtocol() == "socks")
                            {
                                AddRuleTracked(rules, genPrefix + "Allow_Xray_Proxy_UDP", ACTION_ALLOW, xrFull, ipList, PROTO_UDP, activePort, null, createdNames);
                            }
                        }

                        if (useTunScope)
                        {
                            try
                            {
                                AddRuleTracked(rules, genPrefix + "Allow_TUN", ACTION_ALLOW, null, null, 256, null, "AntigravityTUN", createdNames);
                            }
                            catch (Exception tunEx)
                            {
                                AppCore.Log("KS Allow_TUN skipped: " + tunEx.Message);
                            }
                        }
                    }

                    // Explicit outbound BLOCK rules override third-party Windows Firewall Allow rules!
                    string blockV4 = BuildExternalBlockIpv4(ks.allowLan, excludeIps);
                    if (!string.IsNullOrEmpty(blockV4))
                    {
                        AddRuleIfacesTracked(rules, genPrefix + "Block_External_V4", ACTION_BLOCK, null, blockV4, 256, null, sysBlockIfaces, createdNames);
                    }
                    string blockV6 = BuildExternalBlockIpv6(ks.allowLan, excludeIps);
                    if (!string.IsNullOrEmpty(blockV6))
                    {
                        AddRuleIfacesTracked(rules, genPrefix + "Block_External_V6", ACTION_BLOCK, null, blockV6, 256, null, sysBlockIfaces, createdNames);
                    }

                    // Flip system outbound policy to BLOCK + FirewallEnabled=true across all 3 profiles and verify via read-back
                    if (!EnsureFirewallEnabledAndVerified(policy, mode, true, allProxyIps) ||
                        !VerifyProtectionActiveInternal(policy, mode, createdNames, true))
                    {
                        RemoveRulesByNames(policy, createdNames);
                        if (CountRulesInternal(policy) == 0) CurrentState = KillSwitchState.Disabled;
                        return false;
                    }
                }
                catch
                {
                    RemoveRulesByNames(policy, createdNames);
                    throw;
                }

                // 3. Only after new rules + verified Block policy are active: remove old generation rules
                var rmSysErrs = RemoveRulesByNamesChecked(policy, oldSysRuleNames);
                if (rmSysErrs.Count > 0) AppCore.Log("KS Apply(system) old rule cleanup warnings: " + string.Join("; ", rmSysErrs.ToArray()));
                if (lockedDown) KillXrayProcesses();

                CurrentState = lockedDown ? KillSwitchState.Locked : KillSwitchState.Armed;
                AppCore.Log(string.Format("KS Apply({0}): armed, lockedDown={1}, allowProbes={2}, proxyIps={3}, gen={4}",
                    mode, lockedDown, allowRecoveryProbes, activeIps.Count, genPrefix));
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                try { if (CountActiveRules() == 0) CurrentState = KillSwitchState.Disabled; } catch { }
                AppCore.Log("KS Apply error: " + ex.ToString());
                return false;
            }
        }

        public static bool EnterStrictExitLock(AppSettings settings, bool wasTunActive)
        {
            lock (_ksLock)
            {
                if (!AppCore.IsRunAsAdmin()) return false;
                try
                {
                    var ks = (settings != null && settings.killSwitch != null) ? settings.killSwitch : new KillSwitchSettings();
                    string mode = ks.NormalizedMode();
                    if (mode == "system_tun" && !wasTunActive)
                    {
                        return DisarmInternal();
                    }

                    bool ok = ApplyInternal(settings, null, false, true, false);
                    if (!ok) KillXrayProcesses();
                    AppCore.Log("KS EnterStrictExitLock(" + mode + "): ok=" + ok);
                    return ok;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    AppCore.Log("KS EnterStrictExitLock error: " + ex.Message);
                    return false;
                }
            }
        }

        public static bool Disarm()
        {
            lock (_ksLock)
            {
                return DisarmInternal();
            }
        }

        private static bool DisarmInternal()
        {
            LastError = "";
            if (!AppCore.IsRunAsAdmin())
            {
                if (HasLingeringLock())
                {
                    LastError = "Требуются права администратора для снятия блокировки";
                    return false;
                }
                CurrentState = KillSwitchState.Disabled;
                return true;
            }
            try
            {
                object policy = CreateFwPolicy();
                string policyErr;
                bool policyOk = RestoreSystemOutboundIfNeeded(policy, true, out policyErr);
                var removeErrs = RemoveRulesByNamesChecked(policy, CollectOurRuleNames(policy));
                int remaining = CountRulesInternal(policy);

                if (policyOk && removeErrs.Count == 0 && remaining == 0)
                {
                    DeleteStateFile();
                    CurrentState = KillSwitchState.Disabled;
                    AppCore.Log("KS Disarm: all rules removed, baseline verified and state cleared");
                    return true;
                }

                // Keep ks_state.json and .bak intact until restoration is fully verified!
                var parts = new List<string>();
                if (!policyOk && !string.IsNullOrEmpty(policyErr)) parts.Add(policyErr);
                if (removeErrs.Count > 0) parts.Add(string.Join("; ", removeErrs.ToArray()));
                if (remaining > 0) parts.Add("Осталось активных правил ZeroG_KS: " + remaining);
                LastError = parts.Count > 0
                    ? string.Join(" | ", parts.ToArray())
                    : "Не удалось подтвердить полное восстановление Windows Firewall";
                AppCore.Log("KS Disarm incomplete (state preserved): " + LastError);
                return false;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                AppCore.Log("KS Disarm error: " + ex.Message);
                return false;
            }
        }
    }

}

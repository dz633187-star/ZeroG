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
{    public class ProxyItem
    {
        public string name { get; set; }
        public string protocol { get; set; }
        public string host { get; set; }
        public string port { get; set; }
        public string user { get; set; }
        public string pass { get; set; }

        public ProxyItem()
        {
            name = "Прокси";
            protocol = "http";
            host = "";
            port = "8000";
            user = "";
            pass = "";
        }

        public string NormalizedProtocol()
        {
            if (string.IsNullOrEmpty(protocol)) return "http";
            string p = protocol.Trim().ToLowerInvariant();
            return (p == "socks" || p == "socks5") ? "socks" : "http";
        }

        public ProxyItem Clone()
        {
            return new ProxyItem
            {
                name = this.name,
                protocol = this.NormalizedProtocol(),
                host = this.host,
                port = this.port,
                user = this.user,
                pass = this.pass
            };
        }
    }

    public class CustomAppItem
    {
        public string name { get; set; }
        public string path { get; set; }
        public string args { get; set; }
        public bool chromiumFlag { get; set; }

        public CustomAppItem()
        {
            name = "";
            path = "";
            args = "";
            chromiumFlag = false;
        }
    }

    public class HomeButtonItem
    {
        public string id { get; set; }
        public string label { get; set; }
        public bool visible { get; set; }
        public bool primary { get; set; }
        public string customPath { get; set; }
        public string customArgs { get; set; }
        public bool chromiumFlag { get; set; }

        public HomeButtonItem()
        {
            id = "";
            label = "";
            visible = true;
            primary = false;
            customPath = "";
            customArgs = "";
            chromiumFlag = false;
        }

        public bool IsCustom()
        {
            return !string.IsNullOrEmpty(id) && id.StartsWith("custom:");
        }

        public HomeButtonItem Clone()
        {
            return new HomeButtonItem
            {
                id = this.id,
                label = this.label,
                visible = this.visible,
                primary = this.primary,
                customPath = this.customPath,
                customArgs = this.customArgs,
                chromiumFlag = this.chromiumFlag
            };
        }
    }

    public class KillSwitchSettings
    {
        public bool enabled { get; set; }
        public string mode { get; set; } // "apps", "system_tun", "system_always"
        public bool allowLan { get; set; }
        public bool strictKeepOnExit { get; set; }
        public bool autoFailover { get; set; }
        public int checkIntervalSec { get; set; }
        public bool protectBuiltInApps { get; set; }
        public bool protectSavedApps { get; set; }
        public List<string> extraApps { get; set; }

        public KillSwitchSettings()
        {
            enabled = false;
            mode = "apps";
            allowLan = true;
            strictKeepOnExit = false;
            autoFailover = true;
            checkIntervalSec = 10;
            protectBuiltInApps = true;
            protectSavedApps = false;
            extraApps = new List<string>();
        }

        public string NormalizedMode()
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "system_tun" || m == "system_always" || m == "apps") return m;
            return "apps";
        }

        public KillSwitchSettings Clone()
        {
            return new KillSwitchSettings
            {
                enabled = this.enabled,
                mode = this.NormalizedMode(),
                allowLan = this.allowLan,
                strictKeepOnExit = this.strictKeepOnExit,
                autoFailover = this.autoFailover,
                checkIntervalSec = this.checkIntervalSec < 5 ? 5 : (this.checkIntervalSec > 60 ? 60 : this.checkIntervalSec),
                protectBuiltInApps = this.protectBuiltInApps,
                protectSavedApps = this.protectSavedApps,
                extraApps = this.extraApps != null ? new List<string>(this.extraApps) : new List<string>()
            };
        }
    }

    public enum KillSwitchState
    {
        Disabled = 0,
        Standby = 1,
        Armed = 2,
        Failover = 3,
        Locked = 4
    }

    public class KillSwitchSnapshot
    {
        public KillSwitchState State { get; set; }
        public int ActiveRulesCount { get; set; }
        public int ProtectedAppsCount { get; set; }
        public bool HasLingeringLock { get; set; }
        public bool RequiresAdmin { get; set; }
        public string Mode { get; set; }
        public string LastError { get; set; }
    }

    public class KillSwitchStateFile
    {
        public bool baselineValid { get; set; }
        public bool systemPolicyModified { get; set; }
        public bool firewallEnabledModified { get; set; }
        public int origOutDomain { get; set; }
        public int origOutPrivate { get; set; }
        public int origOutPublic { get; set; }
        public bool origEnabledDomain { get; set; }
        public bool origEnabledPrivate { get; set; }
        public bool origEnabledPublic { get; set; }
        public List<string> cachedProxyIps { get; set; }
        public string lastMode { get; set; }

        public KillSwitchStateFile()
        {
            baselineValid = false;
            systemPolicyModified = false;
            firewallEnabledModified = false;
            origOutDomain = 1;
            origOutPrivate = 1;
            origOutPublic = 1;
            origEnabledDomain = true;
            origEnabledPrivate = true;
            origEnabledPublic = true;
            cachedProxyIps = new List<string>();
            lastMode = "apps";
        }
    }

    public class AppSettings
    {
        public string theme { get; set; }
        public int activeProxyIndex { get; set; }
        public List<ProxyItem> proxies { get; set; }
        public List<CustomAppItem> customApps { get; set; }
        public List<HomeButtonItem> homeButtons { get; set; }
        public bool? showPatchCard { get; set; }
        public bool? autoCheckUpdates { get; set; }
        public bool? authBrowserProxy { get; set; }
        public bool? proxyEnabled { get; set; }
        public KillSwitchSettings killSwitch { get; set; }

        public AppSettings()
        {
            theme = "dark";
            activeProxyIndex = 0;
            proxies = new List<ProxyItem>();
            customApps = new List<CustomAppItem>();
            homeButtons = new List<HomeButtonItem>();
            showPatchCard = true;
            autoCheckUpdates = true;
            authBrowserProxy = true;
            proxyEnabled = true;
            killSwitch = new KillSwitchSettings();
        }
    }

    public class SpeedResult
    {
        public bool Ok { get; set; }
        public double Mbps { get; set; }
        public int PingMs { get; set; }
        public string Error { get; set; }
    }

    public class DirectInfoResult
    {
        public bool Ok { get; set; }
        public string Ip { get; set; }
        public string Country { get; set; }
        public string City { get; set; }
        public int PingMs { get; set; }
        public string Note { get; set; }
        public string Error { get; set; }
    }

    public class ServiceSnapshot
    {
        public bool XrayInstalled { get; set; }
        public bool XrayHttpUp { get; set; }
        public bool XraySocksUp { get; set; }
        public int XrayPid { get; set; }
        public bool SysProxyOn { get; set; }
        public string SysProxyServer { get; set; }
        public bool? PatchApplied { get; set; }
        public string AntigravityPath { get; set; }
        public bool AntigravityRunning { get; set; }
        public bool LanguageServerRunning { get; set; }
        public bool TelegramRunning { get; set; }
        public bool OpenCodeRunning { get; set; }
        public bool CodexRunning { get; set; }
        public bool SkydiveRunning { get; set; }
        public bool AgUnlockerConflict { get; set; }
        public bool PacRunning { get; set; }
        public int PacPort { get; set; }
        public string AutoConfigUrl { get; set; }
        public bool TunActive { get; set; }
        public List<string> GlobalProxyEnvVars { get; set; }
    }

    public class UpdateInfo
    {
        public bool Available { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string TagName { get; set; }
        public string AssetName { get; set; }
        public long AssetSize { get; set; }
        public string Sha256 { get; set; }
        public string ChecksumUrl { get; set; }
        public string DownloadUrl { get; set; }
        public string Notes { get; set; }
        public string Error { get; set; }
    }

}

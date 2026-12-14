package com.antigravity.proxy

import android.Manifest
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.drawable.Drawable
import android.net.Uri
import android.net.VpnService
import android.os.Build
import android.os.Bundle
import android.util.LruCache
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Apps
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.DarkMode
import androidx.compose.material.icons.rounded.Delete
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.Home
import androidx.compose.material.icons.rounded.LightMode
import androidx.compose.material.icons.rounded.OpenInNew
import androidx.compose.material.icons.rounded.PowerSettingsNew
import androidx.compose.material.icons.rounded.Public
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material.icons.rounded.Send
import androidx.compose.material.icons.rounded.Speed
import androidx.compose.material.icons.rounded.VpnKey
import androidx.compose.material3.Icon
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.core.content.ContextCompat
import com.antigravity.proxy.data.AppSettings
import com.antigravity.proxy.data.InstalledApp
import com.antigravity.proxy.data.PresetApps
import com.antigravity.proxy.data.ProxyProfile
import com.antigravity.proxy.data.ProxyProtocol
import com.antigravity.proxy.data.ProxyTestResult
import com.antigravity.proxy.data.SettingsStore
import com.antigravity.proxy.net.ProxyTester
import com.antigravity.proxy.ui.DarkGlassPalette
import com.antigravity.proxy.ui.LightGlassPalette
import com.antigravity.proxy.ui.LiquidGlassBackground
import com.antigravity.proxy.ui.LiquidGlassCard
import com.antigravity.proxy.ui.LiquidGlassNavBar
import com.antigravity.proxy.ui.LiquidGlassPill
import com.antigravity.proxy.ui.LiquidPowerOrb
import com.antigravity.proxy.ui.LocalGlassPalette
import com.antigravity.proxy.ui.NavTab
import com.antigravity.proxy.vpn.ProxyVpnService
import com.antigravity.proxy.vpn.SocksProxyService
import com.antigravity.proxy.vpn.SocksProxyState
import com.antigravity.proxy.vpn.VpnStatus
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.util.UUID

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            AntigravityMobileApp()
        }
    }
}

@Composable
fun AntigravityMobileApp() {
    val context = LocalContext.current
    val store = remember { SettingsStore(context) }
    var settings by remember { mutableStateOf(store.load()) }
    var installedApps by remember { mutableStateOf<List<InstalledApp>>(emptyList()) }
    var selectedTab by remember { mutableIntStateOf(0) }
    var speedResult by remember { mutableStateOf<ProxyTestResult?>(null) }
    var isTestingSpeed by remember { mutableStateOf(false) }
    var editingProfile by remember { mutableStateOf<ProxyProfile?>(null) }

    val vpnState by ProxyVpnService.state.collectAsState()
    val socksState by SocksProxyService.state.collectAsState()
    val scope = rememberCoroutineScope()

    val notifLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { }

    val vpnLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.StartActivityForResult()
    ) { res ->
        if (res.resultCode == android.app.Activity.RESULT_OK) {
            ProxyVpnService.start(context)
        }
    }

    LaunchedEffect(Unit) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            val granted = ContextCompat.checkSelfPermission(
                context,
                Manifest.permission.POST_NOTIFICATIONS
            ) == PackageManager.PERMISSION_GRANTED
            if (!granted) {
                notifLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
            }
        }
        installedApps = withContext(Dispatchers.IO) { store.loadInstalledApps() }
    }

    fun updateSettings(newSettings: AppSettings) {
        settings = newSettings
        store.save(newSettings)
    }

    fun toggleVpn() {
        val running = vpnState.status == VpnStatus.CONNECTED || vpnState.status == VpnStatus.CONNECTING
        if (running) {
            ProxyVpnService.stop(context)
        } else {
            val active = settings.profiles.firstOrNull { it.id == settings.activeProfileId }
                ?: settings.profiles.firstOrNull()
            if (active == null || active.host.isBlank()) {
                selectedTab = 2
                editingProfile = active ?: ProxyProfile()
                return
            }
            if (!settings.routeAllApps && settings.selectedPackages.isEmpty()) {
                selectedTab = 1
                return
            }
            val prep = VpnService.prepare(context)
            if (prep != null) {
                vpnLauncher.launch(prep)
            } else {
                ProxyVpnService.start(context)
            }
        }
    }

    fun toggleSocksProxy() {
        if (socksState.running) {
            SocksProxyService.stop(context)
        } else {
            val active = settings.profiles.firstOrNull { it.id == settings.activeProfileId }
                ?: settings.profiles.firstOrNull()
            if (active == null || active.host.isBlank()) {
                selectedTab = 2
                editingProfile = active ?: ProxyProfile()
                return
            }
            SocksProxyService.start(context)
        }
    }

    val palette = if (settings.darkTheme) DarkGlassPalette else LightGlassPalette

    CompositionLocalProvider(LocalGlassPalette provides palette) {
        val p = LocalGlassPalette.current
        val statusBarPad = WindowInsets.statusBars.asPaddingValues().calculateTopPadding()
        val navBarPad = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding()

        LiquidGlassBackground(isConnected = vpnState.status == VpnStatus.CONNECTED) {
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(top = statusBarPad + 8.dp, bottom = navBarPad + 10.dp)
            ) {
                // Header
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 20.dp, vertical = 6.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Column {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text(
                                text = "ZeroG",
                                color = p.ink,
                                fontSize = 22.sp,
                                fontWeight = FontWeight.Bold
                            )
                            Spacer(Modifier.width(8.dp))
                            Box(
                                modifier = Modifier
                                    .background(p.accent.copy(alpha = 0.16f), RoundedCornerShape(8.dp))
                                    .border(1.dp, p.accent.copy(alpha = 0.35f), RoundedCornerShape(8.dp))
                                    .padding(horizontal = 7.dp, vertical = 2.dp)
                            ) {
                                Text(
                                    text = "v2.0",
                                    color = p.accent,
                                    fontSize = 10.5.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    fontFamily = FontFamily.Monospace
                                )
                            }
                        }
                        val active = settings.profiles.firstOrNull { it.id == settings.activeProfileId }
                        val sub = if (active != null && active.host.isNotBlank()) {
                            "${active.name} · ${active.protocol.displayName}"
                        } else {
                            "Настройте прокси во вкладке «Прокси»"
                        }
                        Text(
                            text = sub,
                            color = p.muted,
                            fontSize = 12.5.sp
                        )
                    }

                    LiquidGlassCard(
                        cornerRadius = 20.dp,
                        contentPadding = PaddingValues(10.dp),
                        modifier = Modifier.clickable {
                            updateSettings(settings.copy(darkTheme = !settings.darkTheme))
                        }
                    ) {
                        Icon(
                            imageVector = if (settings.darkTheme) Icons.Rounded.LightMode else Icons.Rounded.DarkMode,
                            contentDescription = "Сменить тему",
                            tint = p.ink,
                            modifier = Modifier.size(20.dp)
                        )
                    }
                }

                // Body
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .fillMaxWidth()
                ) {
                    when (selectedTab) {
                        0 -> HomeTab(
                            settings = settings,
                            installedApps = installedApps,
                            vpnState = vpnState,
                            socksState = socksState,
                            speedResult = speedResult,
                            isTestingSpeed = isTestingSpeed,
                            onToggleVpn = { toggleVpn() },
                            onToggleSocks = { toggleSocksProxy() },
                            onOpenTelegramProxy = {
                                val tgUri = Uri.parse("tg://socks?server=127.0.0.1&port=${socksState.port}")
                                try {
                                    val i = Intent(Intent.ACTION_VIEW, tgUri).apply {
                                        addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                                    }
                                    context.startActivity(i)
                                } catch (_: Exception) {
                                    Toast.makeText(context, "Telegram не найден на устройстве", Toast.LENGTH_SHORT).show()
                                }
                            },
                            onCopySocks = {
                                val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                                cm.setPrimaryClip(ClipData.newPlainText("ZeroG SOCKS5", "127.0.0.1:${socksState.port}"))
                                Toast.makeText(context, "Скопировано: 127.0.0.1:${socksState.port}", Toast.LENGTH_SHORT).show()
                            },
                            onSelectProfile = { prof ->
                                updateSettings(settings.copy(activeProfileId = prof.id))
                                speedResult = null
                                if (vpnState.status == VpnStatus.CONNECTED) {
                                    ProxyVpnService.start(context)
                                }
                                if (socksState.running) {
                                    SocksProxyService.start(context)
                                }
                            },
                            onTestSpeed = {
                                val active = settings.profiles.firstOrNull { it.id == settings.activeProfileId }
                                if (active != null && active.host.isNotBlank() && !isTestingSpeed) {
                                    isTestingSpeed = true
                                    scope.launch {
                                        speedResult = ProxyTester.testProfile(active, measureSpeed = true)
                                        isTestingSpeed = false
                                    }
                                }
                            },
                            onOpenApp = { pkg ->
                                val launch = context.packageManager.getLaunchIntentForPackage(pkg)
                                if (launch != null) {
                                    launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                                    context.startActivity(launch)
                                }
                            },
                            onToggleRouteAll = { routeAll ->
                                if (settings.routeAllApps != routeAll) {
                                    updateSettings(settings.copy(routeAllApps = routeAll))
                                    if (vpnState.status == VpnStatus.CONNECTED) {
                                        ProxyVpnService.start(context)
                                    }
                                }
                            },
                            onGoToApps = { selectedTab = 1 }
                        )

                        1 -> AppsTab(
                            installedApps = installedApps,
                            selectedPackages = settings.selectedPackages,
                            isVpnRunning = vpnState.status == VpnStatus.CONNECTED,
                            onTogglePackage = { pkg ->
                                val next = settings.selectedPackages.toMutableSet()
                                if (next.contains(pkg)) next.remove(pkg) else next.add(pkg)
                                updateSettings(settings.copy(selectedPackages = next))
                            },
                            onRestartVpn = {
                                ProxyVpnService.start(context)
                            }
                        )

                        2 -> ProxiesTab(
                            settings = settings,
                            onSelectProfile = { id ->
                                updateSettings(settings.copy(activeProfileId = id))
                                if (vpnState.status == VpnStatus.CONNECTED) {
                                    ProxyVpnService.start(context)
                                }
                            },
                            onAddClick = {
                                editingProfile = ProxyProfile(name = "Прокси ${settings.profiles.size + 1}")
                            },
                            onEditClick = { prof ->
                                editingProfile = prof
                            },
                            onDeleteClick = { prof ->
                                if (settings.profiles.size > 1) {
                                    val rest = settings.profiles.filter { it.id != prof.id }
                                    val nextActive = if (settings.activeProfileId == prof.id) rest.first().id else settings.activeProfileId
                                    updateSettings(settings.copy(profiles = rest, activeProfileId = nextActive))
                                }
                            }
                        )
                    }
                }

                // Bottom Liquid Glass Nav Bar
                LiquidGlassNavBar(
                    tabs = listOf(
                        NavTab("Главная", Icons.Rounded.Home),
                        NavTab("Приложения", Icons.Rounded.Apps),
                        NavTab("Прокси", Icons.Rounded.VpnKey)
                    ),
                    selectedIndex = selectedTab,
                    onSelect = { selectedTab = it },
                    modifier = Modifier.padding(horizontal = 18.dp, vertical = 4.dp)
                )
            }

            if (editingProfile != null) {
                ProfileEditorDialog(
                    initial = editingProfile!!,
                    onDismiss = { editingProfile = null },
                    onSave = { saved ->
                        val exists = settings.profiles.any { it.id == saved.id }
                        val nextList = if (exists) {
                            settings.profiles.map { if (it.id == saved.id) saved else it }
                        } else {
                            settings.profiles + saved
                        }
                        updateSettings(
                            settings.copy(
                                profiles = nextList,
                                activeProfileId = saved.id
                            )
                        )
                        editingProfile = null
                        if (vpnState.status == VpnStatus.CONNECTED) {
                            ProxyVpnService.start(context)
                        }
                    }
                )
            }
        }
    }
}

@Composable
private fun HomeTab(
    settings: AppSettings,
    installedApps: List<InstalledApp>,
    vpnState: com.antigravity.proxy.vpn.VpnState,
    socksState: SocksProxyState,
    speedResult: ProxyTestResult?,
    isTestingSpeed: Boolean,
    onToggleVpn: () -> Unit,
    onToggleSocks: () -> Unit,
    onOpenTelegramProxy: () -> Unit,
    onCopySocks: () -> Unit,
    onSelectProfile: (ProxyProfile) -> Unit,
    onTestSpeed: () -> Unit,
    onOpenApp: (String) -> Unit,
    onToggleRouteAll: (Boolean) -> Unit,
    onGoToApps: () -> Unit
) {
    val p = LocalGlassPalette.current
    val active = settings.profiles.firstOrNull { it.id == settings.activeProfileId }
        ?: settings.profiles.firstOrNull()

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 18.dp),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        Spacer(Modifier.height(10.dp))

        LiquidPowerOrb(
            status = vpnState.status,
            icon = Icons.Rounded.PowerSettingsNew,
            onClick = onToggleVpn
        )

        if (vpnState.status == VpnStatus.ERROR && vpnState.error.isNotBlank()) {
            Spacer(Modifier.height(10.dp))
            LiquidGlassCard(
                accentTint = p.err,
                cornerRadius = 16.dp,
                contentPadding = PaddingValues(horizontal = 14.dp, vertical = 10.dp),
                modifier = Modifier.fillMaxWidth()
            ) {
                Text(text = vpnState.error, color = p.err, fontSize = 12.5.sp)
            }
        }

        if (vpnState.status == VpnStatus.CONNECTED) {
            Spacer(Modifier.height(10.dp))
            LiquidGlassCard(
                cornerRadius = 18.dp,
                contentPadding = PaddingValues(horizontal = 16.dp, vertical = 10.dp),
                modifier = Modifier.fillMaxWidth()
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Text(
                        text = if (vpnState.allApps) "Весь трафик устройства" else "Приложений в туннеле: ${vpnState.appCount}",
                        color = p.muted,
                        fontSize = 12.5.sp
                    )
                    Text(
                        text = "↓ ${formatBytes(vpnState.rxBytes)}  ↑ ${formatBytes(vpnState.txBytes)}",
                        color = p.accent,
                        fontSize = 12.5.sp,
                        fontFamily = FontFamily.Monospace
                    )
                }
            }
        }

        Spacer(Modifier.height(14.dp))

        // Active node & speed card
        LiquidGlassCard(
            modifier = Modifier.fillMaxWidth(),
            cornerRadius = 24.dp,
            contentPadding = PaddingValues(16.dp)
        ) {
            Column(modifier = Modifier.fillMaxWidth()) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text("Активный сервер", color = p.muted, fontSize = 12.sp)
                        Spacer(Modifier.height(2.dp))
                        Text(
                            text = if (active != null && active.host.isNotBlank()) {
                                "${active.name} (${active.protocol.displayName} · ${active.host}:${active.port})"
                            } else {
                                "Сервер не настроен"
                            },
                            color = p.ink,
                            fontSize = 14.sp,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                    Spacer(Modifier.width(8.dp))
                    LiquidGlassPill(
                        text = if (isTestingSpeed) "Замер…" else "Скорость",
                        icon = Icons.Rounded.Speed,
                        active = false,
                        onClick = onTestSpeed
                    )
                }

                if (settings.profiles.size > 1) {
                    Spacer(Modifier.height(10.dp))
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .horizontalScroll(rememberScrollState()),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        settings.profiles.forEach { prof ->
                            LiquidGlassPill(
                                text = prof.name,
                                active = prof.id == active?.id,
                                onClick = { onSelectProfile(prof) }
                            )
                        }
                    }
                }

                if (speedResult != null) {
                    Spacer(Modifier.height(10.dp))
                    val txt = if (speedResult.ok) {
                        val loc = if (speedResult.country.isNotBlank()) " (${speedResult.country}, ${speedResult.city})" else ""
                        val spd = if (speedResult.mbps != null) " · ${speedResult.mbps} Мбит/с" else ""
                        "Выход: ${speedResult.ip}$loc · ${speedResult.pingMs} мс$spd"
                    } else {
                        "Ошибка: ${speedResult.error}"
                    }
                    Text(
                        text = txt,
                        color = if (speedResult.ok) p.ok else p.err,
                        fontSize = 12.5.sp,
                        fontFamily = FontFamily.Monospace
                    )
                }
            }
        }

        Spacer(Modifier.height(12.dp))

        // Telegram SOCKS5 proxy card (no VPN)
        LiquidGlassCard(
            modifier = Modifier.fillMaxWidth(),
            accentTint = if (socksState.running) p.accentSecondary else null,
            cornerRadius = 24.dp,
            contentPadding = PaddingValues(16.dp)
        ) {
            Column(modifier = Modifier.fillMaxWidth()) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Box(
                                modifier = Modifier
                                    .size(9.dp)
                                    .background(
                                        when {
                                            socksState.running -> p.ok
                                            socksState.error.isNotBlank() -> p.err
                                            else -> p.muted.copy(alpha = 0.6f)
                                        },
                                        CircleShape
                                    )
                            )
                            Spacer(Modifier.width(8.dp))
                            Text(
                                text = "Telegram SOCKS5 (без VPN)",
                                color = p.ink,
                                fontSize = 14.5.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                        }
                        Spacer(Modifier.height(3.dp))
                        val subText = when {
                            socksState.running -> {
                                val conn = if (socksState.activeConnections > 0) " · подкл.: ${socksState.activeConnections}" else ""
                                "127.0.0.1:${socksState.port} · ${socksState.protocolLabel}$conn"
                            }
                            socksState.error.isNotBlank() -> socksState.error
                            else -> "Локальный прокси 127.0.0.1:${socksState.port} для Telegram"
                        }
                        Text(
                            text = subText,
                            color = if (socksState.error.isNotBlank() && !socksState.running) p.err else p.muted,
                            fontSize = 12.sp,
                            fontFamily = if (socksState.running) FontFamily.Monospace else FontFamily.Default,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                    Spacer(Modifier.width(8.dp))
                    LiquidGlassPill(
                        text = if (socksState.running) "Стоп" else "Включить",
                        active = socksState.running,
                        onClick = onToggleSocks
                    )
                }

                Spacer(Modifier.height(10.dp))

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    LiquidGlassPill(
                        text = "В Telegram",
                        icon = Icons.Rounded.Send,
                        active = socksState.running,
                        onClick = onOpenTelegramProxy
                    )
                    LiquidGlassPill(
                        text = "Копировать",
                        icon = Icons.Rounded.ContentCopy,
                        active = false,
                        onClick = onCopySocks
                    )
                }
            }
        }

        Spacer(Modifier.height(12.dp))

        // Selected apps quick launch card
        val selectedInstalled = remember(installedApps, settings.selectedPackages) {
            installedApps.filter { settings.selectedPackages.contains(it.packageName) }
        }
        LiquidGlassCard(
            modifier = Modifier.fillMaxWidth(),
            cornerRadius = 24.dp,
            contentPadding = PaddingValues(16.dp)
        ) {
            Column(modifier = Modifier.fillMaxWidth()) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = if (settings.routeAllApps) "Режим: весь телефон" else "Приложения через прокси (${settings.selectedPackages.size})",
                        color = p.ink,
                        fontSize = 14.5.sp,
                        fontWeight = FontWeight.SemiBold
                    )
                    Text(
                        text = "Выбрать",
                        color = p.accent,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.SemiBold,
                        modifier = Modifier.clickable(onClick = onGoToApps)
                    )
                }

                Spacer(Modifier.height(10.dp))

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    LiquidGlassPill(
                        text = "Выбранные (${settings.selectedPackages.size})",
                        active = !settings.routeAllApps,
                        onClick = { onToggleRouteAll(false) }
                    )
                    LiquidGlassPill(
                        text = "VPN на всё",
                        active = settings.routeAllApps,
                        onClick = { onToggleRouteAll(true) }
                    )
                }

                Spacer(Modifier.height(10.dp))

                if (settings.routeAllApps) {
                    Text(
                        text = "Весь трафик всех приложений на устройстве направляется через прокси.",
                        color = p.muted,
                        fontSize = 12.5.sp
                    )
                } else if (selectedInstalled.isEmpty()) {
                    Text(
                        text = "Нажмите «Выбрать» и отметьте Gemini, Chrome или другие приложения.",
                        color = p.muted,
                        fontSize = 12.5.sp
                    )
                } else {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .horizontalScroll(rememberScrollState()),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        selectedInstalled.forEach { app ->
                            LiquidGlassPill(
                                text = app.name,
                                icon = Icons.Rounded.OpenInNew,
                                active = false,
                                onClick = { onOpenApp(app.packageName) }
                            )
                        }
                    }
                }
            }
        }

        Spacer(Modifier.height(14.dp))
    }
}

@Composable
private fun AppsTab(
    installedApps: List<InstalledApp>,
    selectedPackages: Set<String>,
    isVpnRunning: Boolean,
    onTogglePackage: (String) -> Unit,
    onRestartVpn: () -> Unit
) {
    val p = LocalGlassPalette.current
    var query by remember { mutableStateOf("") }
    var filterMode by remember { mutableIntStateOf(0) } // 0=Пользовательские, 1=Выбранные, 2=Все

    val filtered = remember(installedApps, query, filterMode, selectedPackages) {
        installedApps.filter { app ->
            val matchQuery = query.isBlank() ||
                app.name.contains(query, ignoreCase = true) ||
                app.packageName.contains(query, ignoreCase = true)
            val matchFilter = when (filterMode) {
                0 -> !app.isSystem || selectedPackages.contains(app.packageName)
                1 -> selectedPackages.contains(app.packageName)
                else -> true
            }
            matchQuery && matchFilter
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(horizontal = 18.dp)
    ) {
        if (isVpnRunning) {
            LiquidGlassCard(
                accentTint = p.accent,
                cornerRadius = 16.dp,
                contentPadding = PaddingValues(horizontal = 14.dp, vertical = 8.dp),
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(bottom = 8.dp)
                    .clickable(onClick = onRestartVpn)
            ) {
                Text(
                    text = "Если изменили список приложений — нажмите сюда для применения",
                    color = p.ink,
                    fontSize = 12.sp
                )
            }
        }

        // Search bar
        LiquidGlassCard(
            cornerRadius = 18.dp,
            contentPadding = PaddingValues(horizontal = 14.dp, vertical = 10.dp),
            modifier = Modifier.fillMaxWidth()
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(Icons.Rounded.Search, contentDescription = null, tint = p.muted, modifier = Modifier.size(18.dp))
                Spacer(Modifier.width(8.dp))
                Box(modifier = Modifier.weight(1f)) {
                    if (query.isEmpty()) {
                        Text("Поиск (например: Gemini, Chrome)…", color = p.muted, fontSize = 13.5.sp)
                    }
                    BasicTextField(
                        value = query,
                        onValueChange = { query = it },
                        singleLine = true,
                        textStyle = TextStyle(color = p.ink, fontSize = 13.5.sp),
                        cursorBrush = SolidColor(p.accent),
                        modifier = Modifier.fillMaxWidth()
                    )
                }
            }
        }

        Spacer(Modifier.height(8.dp))

        // Quick preset chips
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .horizontalScroll(rememberScrollState()),
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            val installedMap = remember(installedApps) { installedApps.associateBy { it.packageName } }
            PresetApps.list.forEach { preset ->
                if (installedMap.containsKey(preset.packageName)) {
                    val on = selectedPackages.contains(preset.packageName)
                    LiquidGlassPill(
                        text = preset.title,
                        icon = if (on) Icons.Rounded.Check else null,
                        active = on,
                        onClick = { onTogglePackage(preset.packageName) }
                    )
                }
            }
        }

        Spacer(Modifier.height(8.dp))

        // Filter row
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            listOf("Основные", "Выбранные (${selectedPackages.size})", "Все").forEachIndexed { idx, label ->
                LiquidGlassPill(
                    text = label,
                    active = filterMode == idx,
                    onClick = { filterMode = idx }
                )
            }
        }

        Spacer(Modifier.height(8.dp))

        LazyColumn(
            modifier = Modifier.weight(1f),
            verticalArrangement = Arrangement.spacedBy(8.dp),
            contentPadding = PaddingValues(bottom = 10.dp)
        ) {
            items(filtered, key = { it.packageName }) { app ->
                val checked = selectedPackages.contains(app.packageName)
                LiquidGlassCard(
                    cornerRadius = 18.dp,
                    accentTint = if (checked) p.accent else null,
                    contentPadding = PaddingValues(horizontal = 12.dp, vertical = 10.dp),
                    modifier = Modifier
                        .fillMaxWidth()
                        .clickable { onTogglePackage(app.packageName) }
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        AppIconView(packageName = app.packageName, drawable = app.icon)
                        Spacer(Modifier.width(12.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = app.name,
                                color = p.ink,
                                fontSize = 14.sp,
                                fontWeight = FontWeight.Medium,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = app.packageName,
                                color = p.muted,
                                fontSize = 11.sp,
                                fontFamily = FontFamily.Monospace,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                        Spacer(Modifier.width(8.dp))
                        Switch(
                            checked = checked,
                            onCheckedChange = { onTogglePackage(app.packageName) },
                            colors = SwitchDefaults.colors(
                                checkedThumbColor = Color(0xFF041316),
                                checkedTrackColor = p.accent,
                                uncheckedThumbColor = p.muted,
                                uncheckedTrackColor = Color.Transparent
                            )
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun ProxiesTab(
    settings: AppSettings,
    onSelectProfile: (String) -> Unit,
    onAddClick: () -> Unit,
    onEditClick: (ProxyProfile) -> Unit,
    onDeleteClick: (ProxyProfile) -> Unit
) {
    val p = LocalGlassPalette.current

    Column(
        modifier = Modifier
            .fillMaxSize()
            .padding(horizontal = 18.dp)
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(
                text = "Профили прокси",
                color = p.ink,
                fontSize = 16.sp,
                fontWeight = FontWeight.SemiBold
            )
            LiquidGlassPill(
                text = "Добавить",
                icon = Icons.Rounded.Add,
                active = true,
                onClick = onAddClick
            )
        }

        Spacer(Modifier.height(10.dp))

        LazyColumn(
            modifier = Modifier.weight(1f),
            verticalArrangement = Arrangement.spacedBy(10.dp),
            contentPadding = PaddingValues(bottom = 10.dp)
        ) {
            items(settings.profiles, key = { it.id }) { prof ->
                val isActive = prof.id == settings.activeProfileId
                LiquidGlassCard(
                    cornerRadius = 22.dp,
                    accentTint = if (isActive) p.accent else null,
                    contentPadding = PaddingValues(14.dp),
                    modifier = Modifier
                        .fillMaxWidth()
                        .clickable { onSelectProfile(prof.id) }
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Public,
                            contentDescription = null,
                            tint = if (isActive) p.accent else p.muted,
                            modifier = Modifier.size(22.dp)
                        )
                        Spacer(Modifier.width(12.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = prof.name,
                                color = p.ink,
                                fontSize = 15.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                            Text(
                                text = if (prof.host.isNotBlank()) {
                                    "${prof.protocol.displayName} · ${prof.host}:${prof.port}"
                                } else {
                                    "Нажмите карандаш, чтобы указать сервер"
                                },
                                color = p.muted,
                                fontSize = 12.5.sp,
                                fontFamily = FontFamily.Monospace
                            )
                        }
                        Icon(
                            imageVector = Icons.Rounded.Edit,
                            contentDescription = "Редактировать",
                            tint = p.ink,
                            modifier = Modifier
                                .clip(CircleShape)
                                .clickable { onEditClick(prof) }
                                .padding(8.dp)
                                .size(20.dp)
                        )
                        if (settings.profiles.size > 1) {
                            Icon(
                                imageVector = Icons.Rounded.Delete,
                                contentDescription = "Удалить",
                                tint = p.err,
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .clickable { onDeleteClick(prof) }
                                    .padding(8.dp)
                                    .size(20.dp)
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun ProfileEditorDialog(
    initial: ProxyProfile,
    onDismiss: () -> Unit,
    onSave: (ProxyProfile) -> Unit
) {
    val p = LocalGlassPalette.current
    val scope = rememberCoroutineScope()
    var name by remember { mutableStateOf(initial.name) }
    var protocol by remember { mutableStateOf(initial.protocol) }
    var host by remember { mutableStateOf(initial.host) }
    var port by remember { mutableStateOf(initial.port.toString()) }
    var user by remember { mutableStateOf(initial.username) }
    var pass by remember { mutableStateOf(initial.password) }
    var testing by remember { mutableStateOf(false) }
    var testRes by remember { mutableStateOf<ProxyTestResult?>(null) }

    Dialog(onDismissRequest = onDismiss) {
        LiquidGlassCard(
            cornerRadius = 26.dp,
            contentPadding = PaddingValues(18.dp),
            modifier = Modifier
                .fillMaxWidth()
                .background(p.bgTop.copy(alpha = 0.85f), RoundedCornerShape(26.dp))
        ) {
            Column(modifier = Modifier.verticalScroll(rememberScrollState())) {
                Text(
                    text = "Настройка прокси",
                    color = p.ink,
                    fontSize = 18.sp,
                    fontWeight = FontWeight.Bold
                )
                Spacer(Modifier.height(12.dp))

                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    LiquidGlassPill(
                        text = "HTTP",
                        active = protocol == ProxyProtocol.HTTP,
                        onClick = { protocol = ProxyProtocol.HTTP }
                    )
                    LiquidGlassPill(
                        text = "SOCKS5",
                        active = protocol == ProxyProtocol.SOCKS5,
                        onClick = { protocol = ProxyProtocol.SOCKS5 }
                    )
                }

                Spacer(Modifier.height(10.dp))
                GlassTextField(label = "Название", value = name, onValueChange = { name = it })
                Spacer(Modifier.height(8.dp))
                GlassTextField(label = "Сервер / Хост", value = host, onValueChange = { host = it })
                Spacer(Modifier.height(8.dp))
                GlassTextField(
                    label = "Порт",
                    value = port,
                    onValueChange = { port = it.filter { ch -> ch.isDigit() } },
                    keyboardType = KeyboardType.Number
                )
                Spacer(Modifier.height(8.dp))
                GlassTextField(label = "Логин (необязательно)", value = user, onValueChange = { user = it })
                Spacer(Modifier.height(8.dp))
                GlassTextField(label = "Пароль", value = pass, onValueChange = { pass = it }, isPassword = true)

                if (testRes != null) {
                    Spacer(Modifier.height(10.dp))
                    val r = testRes!!
                    val txt = if (r.ok) {
                        val loc = if (r.country.isNotBlank()) " (${r.country}, ${r.city})" else ""
                        "OK: ${r.ip}$loc · ${r.pingMs} мс"
                    } else {
                        "Ошибка: ${r.error}"
                    }
                    Text(
                        text = txt,
                        color = if (r.ok) p.ok else p.err,
                        fontSize = 12.sp,
                        fontFamily = FontFamily.Monospace
                    )
                }

                Spacer(Modifier.height(14.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    LiquidGlassPill(
                        text = if (testing) "Проверка…" else "Проверить",
                        icon = Icons.Rounded.Speed,
                        modifier = Modifier.weight(1f),
                        onClick = {
                            if (!testing) {
                                testing = true
                                val candidate = ProxyProfile(
                                    id = initial.id,
                                    name = name.ifBlank { "Прокси" },
                                    protocol = protocol,
                                    host = host.trim(),
                                    port = port.toIntOrNull() ?: 8000,
                                    username = user.trim(),
                                    password = pass
                                )
                                scope.launch {
                                    testRes = ProxyTester.testProfile(candidate, measureSpeed = false)
                                    testing = false
                                }
                            }
                        }
                    )
                    LiquidGlassPill(
                        text = "Сохранить",
                        icon = Icons.Rounded.Check,
                        active = true,
                        modifier = Modifier.weight(1f),
                        onClick = {
                            onSave(
                                ProxyProfile(
                                    id = initial.id.ifBlank { UUID.randomUUID().toString() },
                                    name = name.ifBlank { "Прокси" },
                                    protocol = protocol,
                                    host = host.trim(),
                                    port = port.toIntOrNull() ?: 8000,
                                    username = user.trim(),
                                    password = pass
                                )
                            )
                        }
                    )
                }
            }
        }
    }
}

@Composable
private fun GlassTextField(
    label: String,
    value: String,
    onValueChange: (String) -> Unit,
    keyboardType: KeyboardType = KeyboardType.Text,
    isPassword: Boolean = false
) {
    val p = LocalGlassPalette.current
    Column(modifier = Modifier.fillMaxWidth()) {
        Text(text = label, color = p.muted, fontSize = 11.5.sp)
        Spacer(Modifier.height(4.dp))
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(14.dp))
                .background(p.glassFillBottom)
                .border(1.dp, p.glassHighlight.copy(alpha = 0.45f), RoundedCornerShape(14.dp))
                .padding(horizontal = 12.dp, vertical = 10.dp)
        ) {
            BasicTextField(
                value = value,
                onValueChange = onValueChange,
                singleLine = true,
                keyboardOptions = KeyboardOptions(keyboardType = keyboardType),
                visualTransformation = if (isPassword) PasswordVisualTransformation() else VisualTransformation.None,
                textStyle = TextStyle(color = p.ink, fontSize = 14.sp),
                cursorBrush = SolidColor(p.accent),
                modifier = Modifier.fillMaxWidth()
            )
        }
    }
}

private object AppIconCache {
    private val cache = LruCache<String, ImageBitmap>(128)

    fun getOrRender(packageName: String, drawable: Drawable?): ImageBitmap? {
        if (drawable == null) return null
        cache.get(packageName)?.let { return it }
        return try {
            val b = Bitmap.createBitmap(72, 72, Bitmap.Config.ARGB_8888)
            val c = Canvas(b)
            drawable.setBounds(0, 0, 72, 72)
            drawable.draw(c)
            val img = b.asImageBitmap()
            cache.put(packageName, img)
            img
        } catch (_: Exception) {
            null
        }
    }
}

@Composable
private fun AppIconView(packageName: String, drawable: Drawable?) {
    val bmp = remember(packageName, drawable) {
        AppIconCache.getOrRender(packageName, drawable)
    }
    if (bmp != null) {
        Image(
            bitmap = bmp,
            contentDescription = null,
            modifier = Modifier
                .size(36.dp)
                .clip(RoundedCornerShape(10.dp))
        )
    } else {
        Box(
            modifier = Modifier
                .size(36.dp)
                .clip(RoundedCornerShape(10.dp))
                .background(Brush.linearGradient(listOf(Color(0xFF14B8A6), Color(0xFF2563EB))))
        )
    }
}

private fun formatBytes(bytes: Long): String {
    if (bytes < 1024) return "$bytes Б"
    val kb = bytes / 1024.0
    if (kb < 1024) return String.format("%.1f КБ", kb)
    val mb = kb / 1024.0
    return String.format("%.1f МБ", mb)
}

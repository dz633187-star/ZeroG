package com.antigravity.proxy.ui

import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color

@Immutable
data class GlassPalette(
    val isDark: Boolean,
    val bgTop: Color,
    val bgBottom: Color,
    val orbCyan: Color,
    val orbBlue: Color,
    val orbViolet: Color,
    val glassFillTop: Color,
    val glassFillBottom: Color,
    val glassElevated: Color,
    val glassHighlight: Color,
    val glassBorderLow: Color,
    val ink: Color,
    val muted: Color,
    val accent: Color,
    val accentSecondary: Color,
    val ok: Color,
    val warn: Color,
    val err: Color
)

val DarkGlassPalette = GlassPalette(
    isDark = true,
    bgTop = Color(0xFF050811),
    bgBottom = Color(0xFF0B1120),
    orbCyan = Color(0xFF14B8A6),
    orbBlue = Color(0xFF0EA5E9),
    orbViolet = Color(0xFF6366F1),
    glassFillTop = Color(0x28FFFFFF),
    glassFillBottom = Color(0x0EFFFFFF),
    glassElevated = Color(0x33FFFFFF),
    glassHighlight = Color(0x5CFFFFFF),
    glassBorderLow = Color(0x18FFFFFF),
    ink = Color(0xFFF1F5F9),
    muted = Color(0xFF94A3B8),
    accent = Color(0xFF14B8A6),
    accentSecondary = Color(0xFF6366F1),
    ok = Color(0xFF22C55E),
    warn = Color(0xFFF59E0B),
    err = Color(0xFFEF4444)
)

val LightGlassPalette = GlassPalette(
    isDark = false,
    bgTop = Color(0xFFF4F6FA),
    bgBottom = Color(0xFFE4ECF7),
    orbCyan = Color(0xFF2DD4BF),
    orbBlue = Color(0xFF38BDF8),
    orbViolet = Color(0xFF818CF8),
    glassFillTop = Color(0xD6FFFFFF),
    glassFillBottom = Color(0x94FFFFFF),
    glassElevated = Color(0xE8FFFFFF),
    glassHighlight = Color(0xFFFFFFFF),
    glassBorderLow = Color(0x66DCE2EC),
    ink = Color(0xFF0F172A),
    muted = Color(0xFF475569),
    accent = Color(0xFF0D9488),
    accentSecondary = Color(0xFF4F46E5),
    ok = Color(0xFF16A34A),
    warn = Color(0xFFD97706),
    err = Color(0xFFDC2626)
)

val LocalGlassPalette = staticCompositionLocalOf { DarkGlassPalette }

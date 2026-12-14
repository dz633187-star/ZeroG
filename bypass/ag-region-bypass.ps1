# =============================================================================
#  ag-region-bypass.ps1  —  собственный патчер региона Google Antigravity (Windows)
# -----------------------------------------------------------------------------
#  Убирает экран "Antigravity недоступен в вашем регионе", подменяя локальную
#  байтовую проверку hasValidAuth в Go-бинарниках:
#    - language_server.exe   (Antigravity 2.0 / IDE-бэкенд)
#    - agy.exe               (бэкенд официального расширения VS Code)
#
#  Два режима:
#    1) Интерактивное меню в терминале (запуск без аргументов).
#    2) Неинтерактивный (для управления другой программой):
#         --check / --patch / --restore + --json + коды возврата.
#
#  Запуск (для другой программы):
#    powershell -NoProfile -ExecutionPolicy Bypass -File ag-region-bypass.ps1 --check --json
#  или через обёртку ag-region-bypass.cmd:
#    ag-region-bypass.cmd --patch --json
#
#  Коды возврата:
#    0 = успех (пропатчено / уже пропатчено / восстановлено)
#    1 = ошибка (аргументы, файл не найден, нет прав, IO)
#    2 = stock (--check): патч доступен, но ещё не применён
#    3 = unsupported (сигнатура не распознана)
#    4 = проверка после патча не прошла
# =============================================================================

$ErrorActionPreference = 'Stop'

# Гарантируем UTF-8 для stdout (кириллические пути в JSON не ломаются).
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$script:Tool = 'ag-region-bypass'
$script:Ver  = '1.2.1'

# Аргументы, переданные скрипту (при -File все попадают сюда как строки).
$script:RawArgs = @($args)

# -----------------------------------------------------------------------------
# Сигнатуры (x86-64), контекстно-якорные. 0x00 в Search/Marker = wildcard (см. Mask).
# Offset — смещение внутри найденного паттерна, с которого пишется Replace.
# -----------------------------------------------------------------------------
# language_server:  cmp byte ptr [rax+8],0 ; je ... (проверка hasValidAuth)
#   контекст: [mov r64,[rsp+disp32]; mov [r64+disp8],r64] сразу после ветки.
# agy:              test rax,rax ; je ... ; cmp [rax+8],0 ; jne ...
#   заменяется только cmp -> test rax,rax ; nop (ветка "eligible" всегда берётся).
$script:Signatures = @(
    [ordered]@{
        Kind    = 'language_server'
        Arch    = 'x64'
        # 80 78 08 00 74 ?  48 8B ?  24 ? ? ? ?  48 89 ? ?
        Search  = [byte[]](0x80,0x78,0x08,0x00,0x74,0x00, 0x48,0x8B,0x00, 0x24,0x00,0x00,0x00,0x00, 0x48,0x89,0x00,0x00)
        Mask    = [bool[]]($false,$false,$false,$false,$false,$true, $false,$false,$true, $false,$true,$true,$true,$true, $false,$false,$true,$true)
        Offset  = 0
        Replace = [byte[]](0xC6,0x40,0x08,0x01,0x90,0x90)          # mov [rax+8],1 ; nop ; nop
        Marker  = [byte[]](0xC6,0x40,0x08,0x01,0x90,0x90, 0x48,0x8B,0x00, 0x24,0x00,0x00,0x00,0x00, 0x48,0x89,0x00,0x00)
    },
    [ordered]@{
        Kind    = 'language_server'
        Arch    = 'x64'
        # Переименование ineligible -> inexigible (одинаковая длина): ломает
        # JSON-тег поля, из-за которого клиент показывает
        # "Your account is not eligible ... not available in your location".
        Search  = [byte[]](0x69,0x6E,0x65,0x6C,0x69,0x67,0x69,0x62,0x6C,0x65)   # ineligible
        Mask    = [bool[]]($false,$false,$false,$false,$false,$false,$false,$false,$false,$false)
        Offset  = 0
        Replace = [byte[]](0x69,0x6E,0x65,0x78,0x69,0x67,0x69,0x62,0x6C,0x65)   # inexigible
        Marker  = [byte[]](0x69,0x6E,0x65,0x78,0x69,0x67,0x69,0x62,0x6C,0x65)   # inexigible
    },
    [ordered]@{
        Kind    = 'agy'
        Arch    = 'x64'
        # 48 85 C0  0F 84 ? ? ? ?  80 78 08 00  0F 85 ? ? ? ?
        Search  = [byte[]](0x48,0x85,0xC0, 0x0F,0x84,0x00,0x00,0x00,0x00, 0x80,0x78,0x08,0x00, 0x0F,0x85,0x00,0x00,0x00,0x00)
        Mask    = [bool[]]($false,$false,$false, $false,$false,$true,$true,$true,$true, $false,$false,$false,$false, $false,$false,$true,$true,$true,$true)
        Offset  = 9
        Replace = [byte[]](0x48,0x85,0xC0,0x90)                    # test rax,rax ; nop
        Marker  = [byte[]](0x48,0x85,0xC0, 0x0F,0x84,0x00,0x00,0x00,0x00, 0x48,0x85,0xC0,0x90, 0x0F,0x85,0x00,0x00,0x00,0x00)
    }
)

# -----------------------------------------------------------------------------
# Разбор аргументов (принимает и -flag, и --flag).
# -----------------------------------------------------------------------------
function Parse-Args {
    $o = [ordered]@{
        Check    = $false
        Patch    = $false
        Restore  = $false
        Json     = $false
        Quiet    = $false
        NoBackup = $false
        Help     = $false
        Version  = $false
        Path     = $null
        Kind     = 'all'
    }
    $a = $script:RawArgs
    for ($i = 0; $i -lt $a.Count; $i++) {
        $v = $a[$i]
        switch -exact ($v) {
            '-check'        { $o.Check = $true }
            '--check'       { $o.Check = $true }
            '-patch'        { $o.Patch = $true }
            '--patch'       { $o.Patch = $true }
            '-restore'      { $o.Restore = $true }
            '--restore'     { $o.Restore = $true }
            '-json'         { $o.Json = $true }
            '--json'        { $o.Json = $true }
            '-q'            { $o.Quiet = $true }
            '-quiet'        { $o.Quiet = $true }
            '--quiet'       { $o.Quiet = $true }
            '-no-backup'    { $o.NoBackup = $true }
            '--no-backup'   { $o.NoBackup = $true }
            '-h'            { $o.Help = $true }
            '-help'         { $o.Help = $true }
            '--help'        { $o.Help = $true }
            '-v'            { $o.Version = $true }
            '-version'      { $o.Version = $true }
            '--version'     { $o.Version = $true }
            '-path'         { $i++; if ($i -ge $a.Count) { Fail '--path requires a value' }; $o.Path = $a[$i] }
            '--path'        { $i++; if ($i -ge $a.Count) { Fail '--path requires a value' }; $o.Path = $a[$i] }
            '-kind'         { $i++; if ($i -ge $a.Count) { Fail '--kind requires a value' }; $o.Kind = ($a[$i]).ToLowerInvariant() }
            '--kind'        { $i++; if ($i -ge $a.Count) { Fail '--kind requires a value' }; $o.Kind = ($a[$i]).ToLowerInvariant() }
            '-targets'      { $i++; if ($i -ge $a.Count) { Fail '--targets requires a value' }; $o.Kind = ($a[$i]).ToLowerInvariant() }
            '--targets'     { $i++; if ($i -ge $a.Count) { Fail '--targets requires a value' }; $o.Kind = ($a[$i]).ToLowerInvariant() }
            default         { Fail "Unknown option: $v" }
        }
    }
    return $o
}

function Fail([string]$msg) {
    [Console]::Error.WriteLine("$script:Tool: error: $msg")
    exit 1
}

function Normalize-Kind([string]$kind) {
    switch -exact ($kind.ToLowerInvariant()) {
        'all'                { return 'all' }
        'language_server'    { return 'language_server' }
        'language-server'    { return 'language_server' }
        'language_server.exe' { return 'language_server' }
        'lang'               { return 'language_server' }
        'ls'                 { return 'language_server' }
        'agy'                { return 'agy' }
        'agy.exe'            { return 'agy' }
        'cli'                { return 'agy' }
        default              { return $null }
    }
}

# -----------------------------------------------------------------------------
# Вывод. В --json режиме человеческие сообщения идут в stderr, чтобы stdout
# содержал только JSON.
# -----------------------------------------------------------------------------
function Info([string]$text, [ConsoleColor]$color = [ConsoleColor]::Gray) {
    if ($script:Opt.Json) { [Console]::Error.WriteLine($text) }
    elseif (-not $script:Opt.Quiet) { Write-Host $text -ForegroundColor $color }
}
function Ok([string]$text)   { Info $text ([ConsoleColor]::Green) }
function Warn([string]$text) { Info $text ([ConsoleColor]::Yellow) }
function Bad([string]$text)  { Info $text ([ConsoleColor]::Red) }

# Пишет напрямую в stdout процесса, минуя поток вывода PowerShell
# (иначе `$code = main` перехватил бы JSON/--version и съел вывод).
function Out-Text([string]$text) {
    [Console]::Out.WriteLine($text)
}
function Out-Json($obj) {
    Out-Text (($obj | ConvertTo-Json -Depth 6 -Compress))
}

# Читает строку с stdin (работает и в консоли, и при передаче через пайп),
# в отличие от Read-Host, который падает в неинтерактивной сессии.
# Возвращает $null при EOF (stdin закрыт) — вызывающий код выходит из цикла.
function Read-Line([string]$prompt) {
    Write-Host $prompt -NoNewline
    return [Console]::ReadLine()
}

# -----------------------------------------------------------------------------
# Поиск байт. Эффективно через Latin1-строку (byte<->char 1:1).
# -----------------------------------------------------------------------------
$script:_enc = $null
function Get-Latin1 {
    if ($null -ne $script:_enc) { return $script:_enc }
    $e = $null
    try { $e = [System.Text.Encoding]::Latin1 } catch { $e = $null }   # PS 7+
    if ($null -eq $e) {
        try { $e = [System.Text.Encoding]::GetEncoding(28591) } catch { $e = $null }  # PS 5.1 / ISO-8859-1
    }
    if ($null -eq $e) { throw 'Latin1 encoding is not available' }
    $script:_enc = $e
    return $script:_enc
}

# -----------------------------------------------------------------------------
# Быстрый байтовый поиск через скомпилированный C# (Boyer-Moore-Horspool).
# Если Add-Type недоступен (ConstrainedLanguage) — фолбэк на строковый поиск.
# -----------------------------------------------------------------------------
$script:_bsSource = @'
using System;
using System.Collections.Generic;
public static class ByteSearch {
    // Находит все вхождения pattern (с маской mask) в data. BMH по ведущему
    // фиксированному префиксу + проверка остальных байт по маске.
    public static List<int> FindAll(byte[] data, byte[] pattern, bool[] mask) {
        var list = new List<int>();
        int n = pattern.Length;
        if (data == null || data.Length < n) return list;
        int prefixLen = 0;
        while (prefixLen < n && !mask[prefixLen]) prefixLen++;
        if (prefixLen == 0) return list;
        int m = prefixLen;
        int[] bc = new int[256];
        for (int i = 0; i < 256; i++) bc[i] = m;
        for (int i = 0; i < m - 1; i++) bc[pattern[i]] = m - 1 - i;
        int limit = data.Length - n;
        int pos = 0;
        while (pos <= limit) {
            int j = m - 1;
            while (j >= 0 && data[pos + j] == pattern[j]) j--;
            if (j < 0) {
                bool ok = true;
                for (int k = m; k < n; k++) {
                    if (!mask[k] && data[pos + k] != pattern[k]) { ok = false; break; }
                }
                if (ok) list.Add(pos);
                pos++;
            } else {
                pos += bc[data[pos + m - 1]];
            }
        }
        return list;
    }
}
'@
$script:_bsOk = $false
function Ensure-ByteSearch {
    if ($script:_bsOk) { return }
    try {
        if (-not ('ByteSearch' -as [type])) {
            Add-Type -TypeDefinition $script:_bsSource -Language CSharp
        }
        $script:_bsOk = $true
    } catch {
        $script:_bsOk = $false
    }
}

# Поиск байтового паттерна (с маской). Возвращает int[] смещений.
function Find-Pattern([byte[]]$data, [byte[]]$pattern, [bool[]]$mask, $enc) {
    Ensure-ByteSearch
    if ($script:_bsOk) {
        return [ByteSearch]::FindAll($data, $pattern, $mask)
    }
    # фолбэк: Latin1-строка + IndexOf (медленнее, но работает без Add-Type)
    $n = $pattern.Length
    $prefixLen = 0
    while ($prefixLen -lt $n -and -not $mask[$prefixLen]) { $prefixLen++ }
    if ($prefixLen -eq 0) { throw 'signature has no fixed prefix' }
    $hay = $enc.GetString($data)
    $prefix = New-Object byte[] $prefixLen
    [Array]::Copy($pattern, 0, $prefix, 0, $prefixLen)
    $needle = $enc.GetString($prefix)
    $list = [System.Collections.Generic.List[int]]::new()
    $pos = $hay.IndexOf($needle)
    while ($pos -ge 0) {
        $ok = $true
        for ($j = $prefixLen; $j -lt $n; $j++) {
            if (-not $mask[$j] -and $data[$pos + $j] -ne $pattern[$j]) { $ok = $false; break }
        }
        if ($ok) { $list.Add($pos) }
        $pos = $hay.IndexOf($needle, $pos + 1)
    }
    return $list
}

# -----------------------------------------------------------------------------
# Инспекция одного файла набором сигнатур (с кэшем по размеру+mtime).
# -----------------------------------------------------------------------------
$script:_inspectCache = @{}

function Inspect-Target([string]$path, [object[]]$sigs, $enc) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        return @{ Status = 'missing'; Sites = 0; Kind = '' }
    }
    # Кэш: повторный показ меню не перечитывает 230-МБ файл заново.
    $fi = [System.IO.FileInfo]::new($path)
    $cacheKey = "$path|$($fi.Length)|$($fi.LastWriteTimeUtc.Ticks)"
    if ($script:_inspectCache.ContainsKey($cacheKey)) {
        return $script:_inspectCache[$cacheKey]
    }

    $data = [System.IO.File]::ReadAllBytes($path)
    if ($data.Length -eq 0) {
        $r = @{ Status = 'unsupported'; Sites = 0; Kind = $sigs[0].Kind }
        $script:_inspectCache[$cacheKey] = $r
        return $r
    }
    $stockSites = 0; $patchedSites = 0; $matched = $false
    foreach ($s in $sigs) {
        $off = @(Find-Pattern $data $s.Search $s.Mask $enc)
        if ($off.Count -gt 0) { $stockSites += $off.Count; $matched = $true; continue }
        $m = @(Find-Pattern $data $s.Marker $s.Mask $enc)
        if ($m.Count -gt 0) { $patchedSites += $m.Count; $matched = $true }
    }
    if (-not $matched) { $r = @{ Status = 'unsupported'; Sites = 0; Kind = $sigs[0].Kind } }
    elseif ($stockSites -gt 0) { $r = @{ Status = 'stock'; Sites = $stockSites; Kind = $sigs[0].Kind } }
    else { $r = @{ Status = 'patched'; Sites = $patchedSites; Kind = $sigs[0].Kind } }
    $script:_inspectCache[$cacheKey] = $r
    return $r
}

# -----------------------------------------------------------------------------
# Поиск целей.
# -----------------------------------------------------------------------------
function Get-Signatures-For([string]$kind) {
    if ($kind -eq 'all') { return $script:Signatures }
    return @($script:Signatures | Where-Object { $_.Kind -eq $kind })
}

function Infer-Kind([string]$path) {
    $base = [System.IO.Path]::GetFileName($path).ToLowerInvariant()
    if ($base -like '*language_server*' -or $base -like '*language-server*') { return 'language_server' }
    if ($base -like '*agy*') { return 'agy' }
    return $null
}

function Resolve-Targets {
    $kind = Normalize-Kind $script:Opt.Kind
    if ($null -eq $kind) { Fail "unknown --kind: $($script:Opt.Kind)" }

    $targets = [System.Collections.Generic.List[object]]::new()

    if ($script:Opt.Path) {
        $p = $script:Opt.Path
        if (-not (Test-Path -LiteralPath $p)) { Fail "path not found: $p" }
        if (Test-Path -LiteralPath $p -PathType Container) {
            $found = @()
            try {
                $found = @([System.IO.Directory]::EnumerateFiles($p, '*', 'AllDirectories') |
                    Where-Object { $_.EndsWith('language_server.exe', 'OrdinalIgnoreCase') -or $_.EndsWith('agy.exe', 'OrdinalIgnoreCase') })
            } catch { Fail "cannot enumerate directory: $p" }
            foreach ($f in $found) {
                $k = Infer-Kind $f
                if ($kind -ne 'all' -and $k -ne $kind) { continue }
                if ($null -eq $k) { $k = 'all' }
                $targets.Add([pscustomobject]@{ Path = $f; Sigs = @(Get-Signatures-For $k) })
            }
            return ,$targets
        }
        # это файл
        $k = $kind
        if ($k -eq 'all') {
            $ik = Infer-Kind $p
            if ($ik) { $k = $ik }
            else { $targets.Add([pscustomobject]@{ Path = $p; Sigs = @(Get-Signatures-For 'all') }); return ,$targets }
        }
        $targets.Add([pscustomobject]@{ Path = $p; Sigs = @(Get-Signatures-For $k) })
        return ,$targets
    }

    # авто-поиск стандартных путей Windows
    $local = $env:LOCALAPPDATA
    $userProfile = $env:USERPROFILE
    $cands = @(
        @{ Path = (Join-Path $local 'Programs\antigravity\resources\bin\language_server.exe'); Kind = 'language_server' },
        @{ Path = (Join-Path $local 'Programs\Antigravity\resources\bin\language_server.exe'); Kind = 'language_server' },
        @{ Path = (Join-Path $local 'Programs\Antigravity IDE\resources\bin\language_server.exe'); Kind = 'language_server' },
        @{ Path = (Join-Path $userProfile '.gemini\bin\agy.exe'); Kind = 'agy' },
        @{ Path = (Join-Path $local 'agy\bin\agy.exe'); Kind = 'agy' }
    )
    $seen = @{}
    foreach ($c in $cands) {
        if ($kind -ne 'all' -and $c.Kind -ne $kind) { continue }
        if (-not (Test-Path -LiteralPath $c.Path -PathType Leaf)) { continue }
        if ($seen.ContainsKey($c.Path)) { continue }
        $seen[$c.Path] = $true
        $targets.Add([pscustomobject]@{ Path = $c.Path; Sigs = @(Get-Signatures-For $c.Kind) })
    }
    return ,$targets
}

# -----------------------------------------------------------------------------
# Проверка всех целей.
# -----------------------------------------------------------------------------
function Inspect-All {
    $enc = Get-Latin1
    $targets = Resolve-Targets
    $details = [System.Collections.Generic.List[object]]::new()
    foreach ($t in $targets) {
        $r = Inspect-Target $t.Path $t.Sigs $enc
        $details.Add([pscustomobject]@{
            kind   = $r.Kind
            arch   = 'x64'
            path   = $t.Path
            status = $r.Status
            sites  = $r.Sites
        })
    }
    return @{ Targets = $targets; Details = $details }
}

function Overall-Status($details) {
    if ($details.Count -eq 0) { return 'missing' }
    $hasUnsupported = $false; $hasStock = $false; $hasPatched = $false
    foreach ($d in $details) {
        switch ($d.status) {
            'unsupported' { $hasUnsupported = $true }
            'stock'       { $hasStock = $true }
            'patched'     { $hasPatched = $true }
        }
    }
    if ($hasUnsupported) { return 'unsupported' }
    if ($hasStock)       { return 'stock' }
    if ($hasPatched)     { return 'patched' }
    return 'unknown'
}

# -----------------------------------------------------------------------------
# Действия.
# -----------------------------------------------------------------------------
function Do-Check {
    $res = Inspect-All
    $status = Overall-Status $res.Details

    if ($script:Opt.Json) {
        $out = [ordered]@{
            tool    = $script:Tool
            version = $script:Ver
            mode    = 'check'
            status  = $status
            targets = @($res.Details)
        }
        Out-Json $out
    } else {
        if ($res.Details.Count -eq 0) {
            Warn 'Targets not found (language_server.exe / agy.exe).'
        } else {
            foreach ($d in $res.Details) {
                $label = $d.status.PadRight(12)
                $line  = "  $label $($d.path)  ($($d.sites) site(s))"
                switch ($d.status) {
                    'stock'       { Warn $line }
                    'patched'     { Ok $line }
                    'unsupported' { Bad $line }
                    default       { Info $line }
                }
            }
            switch ($status) {
                'patched'     { Ok 'Patched.' }
                'stock'       { Warn 'Stock binary; patch is available.' }
                'unsupported' { Bad 'Unsupported binary: the expected region check was not found.' }
                default       { Info 'No patchable target.' }
            }
        }
    }
    switch ($status) {
        'patched'     { return 0 }
        'stock'       { return 2 }
        'unsupported' { return 3 }
        'missing'     { return 1 }
        default       { return 1 }
    }
}

function Apply-Signature([string]$path, $sig, $enc) {
    $data = [System.IO.File]::ReadAllBytes($path)
    $offsets = @(Find-Pattern $data $sig.Search $sig.Mask $enc)
    if ($offsets.Count -eq 0) {
        $m = @(Find-Pattern $data $sig.Marker $sig.Mask $enc)
        if ($m.Count -gt 0) { return @{ Status = 'patched'; Sites = $m.Count; Backup = $null; Error = $null } }
        return @{ Status = 'unsupported'; Sites = 0; Backup = $null; Error = $null }
    }

    $backup = "$path.orig"
    if (-not $script:Opt.NoBackup -and -not (Test-Path -LiteralPath $backup)) {
        [System.IO.File]::Copy($path, $backup, $false)
    }

    foreach ($off in $offsets) {
        for ($j = 0; $j -lt $sig.Replace.Length; $j++) {
            $data[$off + $sig.Offset + $j] = $sig.Replace[$j]
        }
    }
    [System.IO.File]::WriteAllBytes($path, $data)

    $verify = [System.IO.File]::ReadAllBytes($path)
    $stillStock = @(Find-Pattern $verify $sig.Search $sig.Mask $enc)
    if ($stillStock.Count -gt 0) {
        if (Test-Path -LiteralPath $backup) { [System.IO.File]::Copy($backup, $path, $true) }
        return @{ Status = 'verify_failed'; Sites = $offsets.Count; Backup = $backup; Error = 'verification failed' }
    }
    return @{ Status = 'patched'; Sites = $offsets.Count; Backup = $backup; Error = $null }
}

function Do-Patch {
    $targets = Resolve-Targets
    if ($targets.Count -eq 0) {
        if ($script:Opt.Json) {
            Out-Json ([ordered]@{ tool = $script:Tool; version = $script:Ver; mode = 'patch'; status = 'missing'; targets = @() })
        } else { Warn 'Targets not found (language_server.exe / agy.exe).' }
        return 1
    }

    $enc = Get-Latin1
    $results = [System.Collections.Generic.List[object]]::new()
    $verifyFail = $false

    foreach ($t in $targets) {
        $kind = $t.Sigs[0].Kind
        $patchedSites = 0
        $appliedCount = 0
        $unsupportedCount = 0
        $backup = $null
        foreach ($s in $t.Sigs) {
            $r = Apply-Signature $t.Path $s $enc
            switch ($r.Status) {
                'patched'       { $patchedSites += $r.Sites; $appliedCount++; if ($r.Backup) { $backup = $r.Backup } }
                'verify_failed' { $verifyFail = $true; $appliedCount++; if ($r.Backup) { $backup = $r.Backup } }
                'unsupported'   { $unsupportedCount++ }
            }
        }
        $targetStatus = 'unsupported'
        if ($verifyFail)  { $targetStatus = 'verify_failed' }
        elseif ($appliedCount -gt 0) { $targetStatus = 'patched' }
        $results.Add([pscustomobject]@{ kind = $kind; path = $t.Path; status = $targetStatus; sites = $patchedSites; backup = $backup })
    }

    $status = Overall-Status $results
    if ($verifyFail) { $status = 'verify_failed' }

    if ($script:Opt.Json) {
        $out = [ordered]@{ tool = $script:Tool; version = $script:Ver; mode = 'patch'; status = $status; targets = @($results) }
        Out-Json $out
    } else {
        foreach ($r in $results) {
            switch ($r.status) {
                'patched'       { Ok   ("  patched       " + $r.path + "  (" + $r.sites + " site(s))") }
                'unsupported'   { Bad  ("  unsupported   " + $r.path) }
                'verify_failed' { Bad  ("  verify FAIL   " + $r.path) }
                default         { Info ("  " + $r.status + "  " + $r.path) }
            }
        }
        switch ($status) {
            'patched'       { Ok 'Done.' }
            'verify_failed' { Bad 'Patched, but verification failed. See above.' }
            'unsupported'   { Bad 'Nothing was patched (unsupported signature).' }
            default         { Info 'Nothing to patch.' }
        }
    }

    switch ($status) {
        'patched'       { return 0 }
        'verify_failed' { return 4 }
        'unsupported'   { return 3 }
        'missing'       { return 1 }
        default         { return 1 }
    }
}

function Do-Restore {
    $targets = Resolve-Targets
    if ($targets.Count -eq 0) {
        if ($script:Opt.Json) {
            Out-Json ([ordered]@{ tool = $script:Tool; version = $script:Ver; mode = 'restore'; status = 'missing'; targets = @() })
        } else { Warn 'Targets not found.' }
        return 1
    }

    $enc = Get-Latin1
    $results = [System.Collections.Generic.List[object]]::new()
    foreach ($t in $targets) {
        $backup = "$($t.Path).orig"
        if (Test-Path -LiteralPath $backup) {
            [System.IO.File]::Copy($backup, $t.Path, $true)
            $results.Add([pscustomobject]@{ kind = $t.Sigs[0].Kind; path = $t.Path; status = 'restored'; sites = 0; backup = $backup })
            if (-not $script:Opt.Json) { Ok "  restored     $($t.Path) <- $backup" }
        } else {
            $results.Add([pscustomobject]@{ kind = $t.Sigs[0].Kind; path = $t.Path; status = 'no_backup'; sites = 0; backup = $null })
            if (-not $script:Opt.Json) { Warn "  no backup   $($t.Path)" }
        }
    }

    if ($script:Opt.Json) {
        $out = [ordered]@{ tool = $script:Tool; version = $script:Ver; mode = 'restore'; status = 'done'; targets = @($results) }
        Out-Json $out
    } else {
        Ok 'Restore finished.'
    }
    return 0
}

# -----------------------------------------------------------------------------
# Интерактивное меню.
# -----------------------------------------------------------------------------
function Show-Targets {
    $res = Inspect-All
    Write-Host ''
    Write-Host '  Targets:' -ForegroundColor Gray
    if ($res.Details.Count -eq 0) {
        Write-Host '    (not found — use --path <file>, or install Antigravity first)' -ForegroundColor DarkYellow
    } else {
        foreach ($d in $res.Details) {
            $mark = switch ($d.status) {
                'stock'       { '(not patched) ' }
                'patched'     { '(patched)     ' }
                'unsupported' { '(unsupported) ' }
                default       { '(unknown)     ' }
            }
            $color = switch ($d.status) {
                'stock'       { 'Yellow' }
                'patched'     { 'Green' }
                'unsupported' { 'Red' }
                default       { 'Gray' }
            }
            Write-Host ("    " + $mark + $d.path) -ForegroundColor $color
        }
    }
    Write-Host ''
    Write-Host '  Actions:' -ForegroundColor Gray
    Write-Host '    [p] patch     - apply the region patch' -ForegroundColor Gray
    Write-Host '    [c] check     - refresh status' -ForegroundColor Gray
    Write-Host '    [r] restore   - restore .orig backups' -ForegroundColor Gray
    Write-Host '    [q] quit' -ForegroundColor Gray
    Write-Host ''
}

function Run-Interactive {
    Write-Host ''
    Write-Host '  ============================================' -ForegroundColor Cyan
    Write-Host '   Antigravity Region Bypass  v' -NoNewline -ForegroundColor Cyan
    Write-Host $script:Ver -ForegroundColor Yellow
    Write-Host '  ============================================' -ForegroundColor Cyan

    while ($true) {
        Show-Targets
        $answer = Read-Line '  > '
        if ($null -eq $answer) { break }   # EOF — выходим без зависания
        switch -exact ($answer.Trim().ToLowerInvariant()) {
            'p'       { $null = Do-Patch }
            'patch'   { $null = Do-Patch }
            'c'       { }
            'check'   { }
            'r'       { $null = Do-Restore }
            'restore' { $null = Do-Restore }
            'q'       { break }
            'quit'    { break }
            'exit'    { break }
            default   { if ($answer.Trim().Length -gt 0) { Write-Host "  unknown: $answer" -ForegroundColor Red } }
        }
    }
    Write-Host '  Bye.' -ForegroundColor Cyan
}

# -----------------------------------------------------------------------------
# Help.
# -----------------------------------------------------------------------------
function Show-Help {
    $help = @"
$script:Tool v$script:Ver - Antigravity region-check bypass (Windows, x64)

Usage:
  ag-region-bypass.cmd [options]                 # interactive menu if no action
  ag-region-bypass.cmd --check [--json]
  ag-region-bypass.cmd --patch [--json]
  ag-region-bypass.cmd --restore [--json]

Options:
  --check           Scan only. Exit 0=patched, 2=stock, 3=unsupported
  --patch           Apply the region patch (creates <file>.orig backup)
  --restore         Restore from <file>.orig backups
  --path FILE|DIR   Explicit language_server.exe / agy.exe (file or directory)
  --kind KIND       all | language_server | agy   (default: all)
  --json            Machine-readable JSON on stdout (single line)
  --quiet, -q       Minimal human output
  --no-backup       Do not create a .orig backup
  -h, --help        Show this help
  -v, --version     Show version

Exit codes:
  0  success / already patched / restored
  1  error (file not found, permission denied, bad args, no targets)
  2  stock binary (--check)
  3  unsupported binary signature
  4  patch verification failed

How it works:
  Two CLIENT-side gates are patched inside language_server.exe / agy.exe:

  1) hasValidAuth (region screen "not available in your region"):
     language_server x64:  cmp byte[rax+8],0 ; je  ->  mov byte[rax+8],1 ; nop; nop
     agy x64:              test rax,rax ; je ; cmp ; jne  ->  test rax,rax ; nop ; jne

  2) ineligible -> inexigible (server's "account not eligible ... not
     available in your location" response). The protobuf/JSON field literal
     is renamed (same length), so the client no longer sees the gate.

  Server-side checks (license #3501, HTTP 400 "location not supported" by IP,
  quotas) are NOT touched.

JSON output shape (for a controller program):
  {"tool":"ag-region-bypass","version":"1.2.0","mode":"check","status":"stock",
   "targets":[{"kind":"language_server","arch":"x64","path":"...","status":"stock","sites":1}]}
"@
    Out-Text $help
}

# -----------------------------------------------------------------------------
# main
# -----------------------------------------------------------------------------
function main {
    $script:Opt = Parse-Args

    if ($script:Opt.Help)    { Show-Help; return 0 }
    if ($script:Opt.Version) { Out-Text "$script:Tool $script:Ver"; return 0 }

    $actions = @($script:Opt.Check, $script:Opt.Patch, $script:Opt.Restore) | Where-Object { $_ }
    if ($actions.Count -gt 1) {
        Fail '--check, --patch and --restore are mutually exclusive'
    }

    if ($script:Opt.Check)   { return (Do-Check) }
    if ($script:Opt.Patch)   { return (Do-Patch) }
    if ($script:Opt.Restore) { return (Do-Restore) }

    Run-Interactive
    return 0
}

$code = 0
try {
    $code = main
} catch {
    [Console]::Error.WriteLine("$script:Tool: error: $($_.Exception.Message)")
    if ($_.InvocationInfo) {
        [Console]::Error.WriteLine("  at $($_.InvocationInfo.PositionMessage.Trim())")
    }
    $code = 1
}
exit $code

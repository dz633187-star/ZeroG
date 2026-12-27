param(
    [string[]]$Files = @(),
    [switch]$EnsureCertOnly,
    [string]$Subject = "CN=ZeroG Release Signing (dz633187-star)",
    [string]$PublicCerOut = ""
)

$ErrorActionPreference = "Stop"

if (-not $PublicCerOut) {
    $PublicCerOut = Join-Path $PSScriptRoot "zerog-signing.cer"
}

function Get-SignToolPath {
    $kits = "C:\Program Files (x86)\Windows Kits\10\bin"
    if (Test-Path $kits) {
        $found = Get-ChildItem -Path $kits -Filter "signtool.exe" -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -like "*\x64\signtool.exe" } |
            Sort-Object FullName |
            Select-Object -Last 1
        if ($found) { return $found.FullName }
    }
    return $null
}

function Resolve-SigningCert {
    # 1. Explicit PFX (CI / commercial CA)
    if ($env:ZEROG_SIGN_PFX -and (Test-Path -LiteralPath $env:ZEROG_SIGN_PFX)) {
        $pwd = if ($env:ZEROG_SIGN_PFX_PASSWORD) { ConvertTo-SecureString $env:ZEROG_SIGN_PFX_PASSWORD -AsPlainText -Force } else { $null }
        $pfxCert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2
        if ($pwd) {
            $pfxCert.Import([System.IO.Path]::GetFullPath($env:ZEROG_SIGN_PFX), $env:ZEROG_SIGN_PFX_PASSWORD, [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable)
        } else {
            $pfxCert.Import([System.IO.Path]::GetFullPath($env:ZEROG_SIGN_PFX))
        }
        return @{ Cert = $pfxCert; PfxPath = [System.IO.Path]::GetFullPath($env:ZEROG_SIGN_PFX); PfxPass = $env:ZEROG_SIGN_PFX_PASSWORD; StoreName = "" }
    }

    # 2. Explicit thumbprint
    if ($env:ZEROG_SIGN_CERT_THUMBPRINT) {
        $tp = $env:ZEROG_SIGN_CERT_THUMBPRINT.Trim().Replace(" ", "").ToUpperInvariant()
        foreach ($store in @("Cert:\CurrentUser\My", "Cert:\LocalMachine\My")) {
            $c = Get-ChildItem -Path $store -CodeSigningCert -ErrorAction SilentlyContinue |
                Where-Object { $_.Thumbprint.ToUpperInvariant() -eq $tp -and $_.HasPrivateKey } |
                Select-Object -First 1
            if ($c) { return @{ Cert = $c; PfxPath = ""; PfxPass = ""; StoreName = $store } }
        }
        throw "Code signing certificate with thumbprint $tp not found in CurrentUser/LocalMachine My store."
    }

    # 3. Existing persistent ZeroG cert in CurrentUser\My
    $minValid = (Get-Date).AddDays(30)
    $existing = Get-ChildItem -Path "Cert:\CurrentUser\My" -CodeSigningCert -ErrorAction SilentlyContinue |
        Where-Object { $_.Subject -eq $Subject -and $_.HasPrivateKey -and $_.NotAfter -gt $minValid } |
        Sort-Object NotAfter -Descending |
        Select-Object -First 1
    if ($existing) {
        return @{ Cert = $existing; PfxPath = ""; PfxPass = ""; StoreName = "Cert:\CurrentUser\My" }
    }

    # 4. Create persistent RSA-3072 Code Signing cert in CurrentUser\My
    Write-Host "[sign] Creating persistent RSA-3072 Code Signing certificate: $Subject"
    $created = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject $Subject `
        -KeyAlgorithm RSA `
        -KeyLength 3072 `
        -HashAlgorithm SHA256 `
        -KeyExportPolicy NonExportable `
        -NotAfter (Get-Date).AddYears(10) `
        -CertStoreLocation "Cert:\CurrentUser\My"
    return @{ Cert = $created; PfxPath = ""; PfxPass = ""; StoreName = "Cert:\CurrentUser\My" }
}

$resolved = Resolve-SigningCert
$cert = $resolved.Cert
$rawBytes = $cert.RawData
$shaObj = [System.Security.Cryptography.SHA256]::Create()
$shaBytes = $shaObj.ComputeHash($rawBytes)
$shaObj.Dispose()
$certSha256 = -join ($shaBytes | ForEach-Object { $_.ToString("x2") })
$thumbprint = $cert.Thumbprint.ToUpperInvariant()

if ($PublicCerOut) {
    [System.IO.File]::WriteAllBytes($PublicCerOut, $rawBytes)
}

Write-Host "CERT_THUMBPRINT=$thumbprint"
Write-Host "CERT_SHA256=$certSha256"

if ($EnsureCertOnly) {
    exit 0
}

if (-not $Files -or $Files.Count -eq 0) {
    throw "No files specified for signing."
}

$expandedFiles = @()
foreach ($entry in $Files) {
    if ($entry) {
        foreach ($part in ($entry -split ',')) {
            $trimmed = $part.Trim().Trim('"')
            if ($trimmed) { $expandedFiles += $trimmed }
        }
    }
}

$signtool = Get-SignToolPath
foreach ($rawFile in $expandedFiles) {
    $file = $rawFile.Trim().Trim('"')
    if (-not $file) { continue }
    $full = [System.IO.Path]::GetFullPath($file)
    if (-not (Test-Path -LiteralPath $full)) {
        throw "File not found for signing: $full"
    }

    $signed = $false
    if ($signtool) {
        if ($resolved.PfxPath) {
            $baseArgs = @("sign", "/f", $resolved.PfxPath)
            if ($resolved.PfxPass) { $baseArgs += @("/p", $resolved.PfxPass) }
            $baseArgs += @("/fd", "SHA256")
        } else {
            $storeArgs = @("sign", "/sha1", $thumbprint, "/fd", "SHA256")
            if ($resolved.StoreName -like "*LocalMachine*") { $storeArgs += "/sm" }
            $baseArgs = $storeArgs
        }

        # Try with RFC 3161 SHA-256 timestamp first
        $tsArgs = $baseArgs + @("/tr", "http://timestamp.digicert.com", "/td", "SHA256", $full)
        & $signtool @tsArgs | Out-Null
        if ($LASTEXITCODE -eq 0) {
            $signed = $true
            Write-Host "[sign] Signed (timestamped): $full"
        } else {
            Write-Host "[sign] Timestamp server unavailable, retrying without timestamp: $full"
            $noTsArgs = $baseArgs + @($full)
            & $signtool @noTsArgs | Out-Null
            if ($LASTEXITCODE -eq 0) {
                $signed = $true
                Write-Host "[sign] Signed (no timestamp): $full"
            }
        }
    }

    if (-not $signed) {
        $res = Set-AuthenticodeSignature -LiteralPath $full -Certificate $cert -HashAlgorithm SHA256
        if (-not $res -or -not $res.SignerCertificate) {
            throw "Failed to sign $full with Set-AuthenticodeSignature"
        }
        Write-Host "[sign] Signed via PowerShell Set-AuthenticodeSignature: $full"
    }

    $check = Get-AuthenticodeSignature -LiteralPath $full
    if ($check.SignatureType -ne "Authenticode" -or -not $check.SignerCertificate) {
        throw "Signature verification failed after signing $full (Status=$($check.Status), Type=$($check.SignatureType))"
    }
    if ($check.Status -eq "NotSigned" -or $check.Status -eq "HashMismatch") {
        throw "Invalid signature status on $full : $($check.Status)"
    }
    Write-Host "[sign] Verified embedded Authenticode on $(Split-Path -Leaf $full) (Status=$($check.Status), Thumbprint=$($check.SignerCertificate.Thumbprint))"
}
exit 0

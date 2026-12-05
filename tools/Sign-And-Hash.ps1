[CmdletBinding()]
param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [string]$CertificatePath = $env:MEMCLEANER_SIGNING_CERTIFICATE,
    [string]$CertificatePassword = $env:MEMCLEANER_SIGNING_PASSWORD,
    [string]$TimestampServer = 'https://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
$files = Get-ChildItem -LiteralPath $Root -Filter '*.exe' -File -Recurse |
    Where-Object { $_.FullName -notmatch '[\\/]obj[\\/]|[\\/]TestResults[\\/]|[\\/]tests[\\/]' } |
    Sort-Object FullName

if ($CertificatePath) {
    if (-not (Test-Path -LiteralPath $CertificatePath -PathType Leaf)) {
        throw 'Файл сертификата подписи не найден.'
    }

    $signTool = Get-Command 'signtool.exe' -ErrorAction SilentlyContinue
    if (-not $signTool) {
        throw 'signtool.exe не найден. Установите Windows SDK.'
    }

    foreach ($file in $files) {
        $signature = Get-AuthenticodeSignature -FilePath $file.FullName
        if ($signature.Status -eq 'Valid') {
            continue
        }

        $arguments = @('sign', '/fd', 'SHA256', '/f', $CertificatePath, '/tr', $TimestampServer, '/td', 'SHA256')
        if ($CertificatePassword) {
            $arguments += @('/p', $CertificatePassword)
        }
        $arguments += $file.FullName
        & $signTool.Source @arguments
        if ($LASTEXITCODE -ne 0) {
            throw "Не удалось подписать $($file.Name)."
        }
    }
}

$hashFile = Join-Path $Root 'SHA256SUMS.txt'
$lines = foreach ($file in $files) {
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $relative = $file.FullName.Substring($Root.TrimEnd('\').Length).TrimStart('\')
    "$hash  $relative"
}
[System.IO.File]::WriteAllLines($hashFile, [string[]]$lines, [System.Text.UTF8Encoding]::new($false))

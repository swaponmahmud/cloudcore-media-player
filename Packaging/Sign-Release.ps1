[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path,
    [switch]$Bundle
)
$ErrorActionPreference = 'Stop'
# Explicit opt-in only. Never copy a key into the project or pass a password on a command line.
$thumb = $env:CC_PLAYER_SIGNING_THUMBPRINT
if ([string]::IsNullOrWhiteSpace($thumb)) { return }
if ($thumb -notmatch '^[a-fA-F0-9]{40}$') { throw 'Invalid signing certificate thumbprint.' }
$cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumb"
$publisher = ([xml](Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '..\Directory.Build.props'))).Project.PropertyGroup.PublisherName
if (!$cert.HasPrivateKey -or !$cert.Verify() -or
    $cert.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false) -cne $publisher -or
    '1.3.6.1.5.5.7.3.3' -notin $cert.EnhancedKeyUsageList.ObjectId.Value) {
    throw 'Choose a valid, trusted code signing certificate for the configured publisher.'
}
$tool = (Get-Command signtool.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
function Invoke-PlayerSignature([string]$File) {
    & $tool sign /sha1 $thumb /fd SHA256 /tr 'http://timestamp.digicert.com' /td SHA256 $File
    if ($LASTEXITCODE) { throw "Signing failed for $File" }
    & $tool verify /pa /all /tw $File
    if ($LASTEXITCODE) { throw "Signature verification failed for $File" }
    $signature = Get-AuthenticodeSignature -LiteralPath $File
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $thumb -or !$signature.TimeStamperCertificate) {
        throw "Missing, unexpected or invalid signature on $File"
    }
}
if ($Bundle) {
    $packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget\packages' }
    $wix = Join-Path $packages 'wixtoolset.sdk\6.0.2\tools\net472\x64\wix.exe'
    $engine = "$Path.engine.exe"
    $rebuilt = "$Path.signed.exe"
    try {
        & $wix burn detach $Path -engine $engine
        if ($LASTEXITCODE) { throw 'Cannot extract the installer engine.' }
        Invoke-PlayerSignature $engine
        & $wix burn reattach $Path -engine $engine -o $rebuilt
        if ($LASTEXITCODE) { throw 'Cannot reattach the signed installer engine.' }
        Invoke-PlayerSignature $rebuilt
        Move-Item -LiteralPath $rebuilt -Destination $Path -Force
    } finally {
        foreach ($temporary in $engine,$rebuilt) {
            if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
        }
    }
} else {
    Invoke-PlayerSignature $Path
}

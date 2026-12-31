[CmdletBinding()]
param(
    [string] $OfflineFeed,
    [string[]] $Samples = @(),
    [switch] $PreviewOnly,
    [switch] $RequireAuthenticode,
    [switch] $SkipIceValidation
)

$ErrorActionPreference = 'Stop'
if ($RequireAuthenticode -and [string]::IsNullOrWhiteSpace($env:CC_PLAYER_SIGNING_THUMBPRINT)) {
    throw 'Set CC_PLAYER_SIGNING_THUMBPRINT to a trusted publisher certificate before requesting an Authenticode build.'
}
$repo = $PSScriptRoot
$parent = Split-Path -Parent $repo
if ((Test-Path -LiteralPath (Join-Path $parent 'AGENTS.md')) -and
    (Test-Path -LiteralPath (Join-Path $parent '.sdk\dotnet.exe')) -and
    -not (Test-Path -LiteralPath (Join-Path $repo '.git'))) {
    $repo = $parent
}
$dotnet = Join-Path $repo '.sdk\dotnet.exe'
if (Test-Path -LiteralPath $dotnet) {
    $env:DOTNET_CLI_HOME = Join-Path $repo '.sdk'
    $env:NUGET_PACKAGES = Join-Path $repo '.sdk\packages'
} else {
    $dotnet = (Get-Command dotnet.exe).Source
}
function Invoke-PlayerSdk {
    & $dotnet @args
    if ($LASTEXITCODE) { throw "SDK step failed with code $LASTEXITCODE" }
}
$project = Join-Path $PSScriptRoot 'CloudCoreMediaPlayer.csproj'
$smoke = Join-Path $PSScriptRoot 'Smoke\Smoke.csproj'
$buildRoot = Join-Path $repo ('artifacts\ccplayer\build-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
$app = Join-Path $buildRoot 'app'
$restore = @()
if ($OfflineFeed) {
    $restore += @('--source', (Resolve-Path -LiteralPath $OfflineFeed).Path)
}
Invoke-PlayerSdk restore $project --locked-mode @restore
Invoke-PlayerSdk restore $smoke @restore
Invoke-PlayerSdk build $smoke --no-restore -c Release
Invoke-PlayerSdk (Join-Path $PSScriptRoot 'Smoke\bin\Release\net10.0-windows\win-x64\Smoke.dll') @Samples
Invoke-PlayerSdk publish $project --no-restore -c Release '-p:DebugSymbols=false' '-p:DebugType=None' -o $app
$exe = Join-Path $app 'CloudCoreMediaPlayer.exe'
& (Join-Path $PSScriptRoot 'Packaging\Sign-Release.ps1') -Path $exe
if ((Get-Item -LiteralPath $exe).VersionInfo.CompanyName -cne 'CloudCoreSoft') { throw 'Incorrect company metadata' }
& (Join-Path $PSScriptRoot 'Packaging\Test-SingleInstance.ps1') -AppPath $exe
foreach ($page in 'about','home') {
    $png = Join-Path $buildRoot "$page.png"
    $process = Start-Process -FilePath $exe -ArgumentList "--verify-$page `"$png`"" -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit(30000) -or $process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $png)) {
        throw "Unable to render or validate $page"
    }
}
if (!$PreviewOnly) {
    & (Join-Path $PSScriptRoot 'Packaging\Build-Setup.ps1') -PublishDir $app -OutputDir $buildRoot -DotNetExe $dotnet -SkipIceValidation:$SkipIceValidation
}
Write-Output "Player build directory $buildRoot"

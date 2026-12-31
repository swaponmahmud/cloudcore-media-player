[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PublishDir,
    [Parameter(Mandatory)][string]$OutputDir,
    [string]$DotNetExe,
    [switch]$SkipIceValidation
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repo = $root
$parent = Split-Path -Parent $repo
if ((Test-Path -LiteralPath (Join-Path $parent 'AGENTS.md')) -and
    (Test-Path -LiteralPath (Join-Path $parent '.sdk\dotnet.exe')) -and
    -not (Test-Path -LiteralPath (Join-Path $repo '.git'))) {
    $repo = $parent
}
$sdk = Join-Path $repo '.sdk\dotnet.exe'
$publish = (Get-Item -LiteralPath $PublishDir).FullName.TrimEnd('\')
$output = [IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir))
if (($output + '\').StartsWith($publish + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose an output directory outside the published application.'
}
if (-not $DotNetExe) {
    $DotNetExe = if (Test-Path -LiteralPath $sdk) { $sdk } else { (Get-Command dotnet.exe).Source }
}

function Invoke-WixBuild {
    param([string]$Project, [string]$Destination, [string[]]$Properties)
    & $DotNetExe build (Join-Path $PSScriptRoot $Project) -c Release -o $Destination "-p:BaseIntermediateOutputPath=$Destination-obj/" @Properties
    if ($LASTEXITCODE) { throw "Building $Project failed with exit code $LASTEXITCODE." }
}

function Find-BuildOutput {
    param([string]$Directory, [string]$FileName)
    # WiX can place localized output under a culture directory.
    $built = @(Get-ChildItem -LiteralPath $Directory -File -Filter $FileName -Recurse)
    if ($built.Count -ne 1) { throw "Expected one $FileName under $Directory." }
    $built[0].FullName
}

$props = ([xml](Get-Content -Raw -LiteralPath (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup
$name = [string]$props.ProductName
$version = [version]$props.Version
$app = Join-Path $publish 'CloudCoreMediaPlayer.exe'
$config = (Get-Content -Raw -LiteralPath (Join-Path $publish 'CloudCoreMediaPlayer.runtimeconfig.json') | ConvertFrom-Json).runtimeOptions
$desktop = $config.frameworks | Where-Object name -CEQ 'Microsoft.WindowsDesktop.App'
$core = $config.frameworks | Where-Object name -CEQ 'Microsoft.NETCore.App'
$minimum = $desktop.version
if ($config.frameworks.Count -ne 2 -or $config.rollForward -cne 'LatestPatch' -or
    $minimum -cnotmatch '^10\.0\.\d+$' -or $core.version -cne $minimum) {
    throw 'Publish a framework-dependent .NET 10 desktop build with LatestPatch roll-forward.'
}
$work = Join-Path $root ('obj\package\' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$associations = Join-Path $work 'Associations.wxs'
$adminTemplate = Join-Path $publish 'Deployment\CCPlayer-DefaultAssociations.xml'
& (Join-Path $PSScriptRoot 'New-Associations.ps1') -Destination $associations -AdminTemplate $adminTemplate
$files = @(Get-ChildItem -LiteralPath $publish -File -Recurse -Force)
if ($files | Where-Object Extension -In '.pdb', '.wixpdb', '.log') {
    throw 'Publish into a clean directory without debug or log files.'
}
foreach ($file in @('CloudCoreMediaPlayer.exe', 'CloudCoreMediaPlayer.dll', 'libvlc.dll', 'libvlccore.dll', 'libavcodec_plugin.dll')) {
    $matchesInPublish = @($files | Where-Object Name -IEQ $file)
    if ($matchesInPublish.Count -ne 1) { throw "Expected one copy of $file in the x64 publish directory." }
    if ($file -eq 'CloudCoreMediaPlayer.dll') { continue }
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($matchesInPublish[0].FullName))
    try {
        $reader.BaseStream.Position = 0x3c
        $reader.BaseStream.Position = $reader.ReadUInt32()
        if ($reader.ReadUInt32() -ne 0x4550 -or $reader.ReadUInt16() -ne 0x8664) {
            throw "The native payload $file must be an x64 Windows binary."
        }
    } finally { $reader.Dispose() }
}
$runtime = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Prerequisites.lock.json') | ConvertFrom-Json
$runtimeFile = "windowsdesktop-runtime-$($runtime.version)-win-x64.exe"
$runtimeUrl = "https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/$($runtime.version)/$runtimeFile"
if ($runtime.version -cnotmatch '^10\.0\.\d+$' -or [version]$runtime.version -lt [version]$minimum -or
    $runtime.fileName -cne $runtimeFile -or $runtime.downloadUrl -cne $runtimeUrl -or
    [long]$runtime.size -le 0 -or $runtime.sha512 -cnotmatch '^[0-9a-f]{128}$') {
    throw 'The locked prerequisite must be Microsoft .NET Desktop Runtime 10 x64 with a published SHA512 hash.'
}

$previousPackages = $env:NUGET_PACKAGES
$previousHome = $env:DOTNET_CLI_HOME
try {
    if ($DotNetExe -eq $sdk) {
        if (-not $previousPackages) { $env:NUGET_PACKAGES = Join-Path $repo '.sdk\packages' }
        if (-not $previousHome) { $env:DOTNET_CLI_HOME = Join-Path $repo '.sdk' }
    }
    # A new intermediate directory prevents reuse of a stale harvested payload.
    $msiDir = Join-Path $work 'msi'
    $bundleDir = Join-Path $work 'bundle'
    $msiProperties = @("-p:RuntimeMinimum=$minimum", "-p:AppPayloadDirectory=$publish", "-p:AssociationSource=$associations")
    if ($SkipIceValidation) {
        Write-Warning 'Development build only. Windows Installer ICE validation is disabled.'
        $msiProperties += '-p:SuppressValidation=true'
    }
    Invoke-WixBuild 'Player.Installer.wixproj' $msiDir $msiProperties
    $msiPath = Find-BuildOutput $msiDir 'CloudCoreMediaPlayer.msi'
    & (Join-Path $PSScriptRoot 'Sign-Release.ps1') -Path $msiPath
    Invoke-WixBuild 'Online\Player.Setup.wixproj' $bundleDir @(
        "-p:RuntimeMinimum=$minimum", "-p:AppInstaller=$msiPath",
        "-p:RuntimeFileName=$runtimeFile", "-p:RuntimeDownloadUrl=$runtimeUrl",
        "-p:RuntimePayloadSize=$($runtime.size)", "-p:RuntimePayloadHash=$($runtime.sha512)"
    )
    $bundlePath = Find-BuildOutput $bundleDir 'CloudCoreMediaPlayerSetup.exe'
    & (Join-Path $PSScriptRoot 'Sign-Release.ps1') -Path $bundlePath -Bundle
    & (Join-Path $PSScriptRoot 'Verify-Packaging.ps1') -AppPath $app -SetupPath $bundlePath -MsiPath $msiPath -ProductName $name -ProductVersion $version
    $null = New-Item -ItemType Directory -Path $output -Force
    $setup = Join-Path $output 'Setup.exe'
    Copy-Item -LiteralPath $bundlePath -Destination $setup -Force
    if ((Get-FileHash -LiteralPath $setup).Hash -cne (Get-FileHash -LiteralPath $bundlePath).Hash) {
        throw 'Setup.exe does not match the verified bundle.'
    }
    Get-Item -LiteralPath $setup
} finally {
    $env:NUGET_PACKAGES = $previousPackages
    $env:DOTNET_CLI_HOME = $previousHome
}

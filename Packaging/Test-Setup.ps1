[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SetupPath,
    [Parameter(Mandatory)][ValidateSet('Missing', 'Installed')][string]$RuntimeScenario,
    [Parameter(Mandatory)][string]$ResultsDirectory,
    [switch]$DisposableGuest,
    [switch]$SkipAssociations,
    [string]$ManifestPath = (Join-Path $PSScriptRoot '..\Library\MediaFormats.txt')
)

$ErrorActionPreference = 'Stop'
if (-not $DisposableGuest) { throw 'Run this test from an interactive desktop in a disposable Windows guest.' }
if (-not [Environment]::Is64BitProcess -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') { throw 'Use x64 PowerShell.' }

$setup = (Get-Item -LiteralPath $SetupPath).FullName
$setupInfo = (Get-Item -LiteralPath $setup).VersionInfo
if ($setupInfo.CompanyName -cne 'CloudCoreSoft' -or $setupInfo.ProductName -cne 'Cloud Core Media Player') {
    throw 'Setup publisher or product metadata is incorrect.'
}

$os = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$product = Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\ProductOptions'
$build = [int]$os.CurrentBuildNumber
if ($product.ProductType -ne 'WinNT' -or $build -lt 10240) { throw 'Use a Windows 10 or Windows 11 guest.' }
$windows = if ($build -ge 22000) { 'Windows 11' } else { 'Windows 10' }
$results = (New-Item -Path $ResultsDirectory -ItemType Directory -Force).FullName
$log = Join-Path $results 'setup.log'
$uninstallLog = Join-Path $results 'uninstall.log'
$about = Join-Path $results 'about.png'
$verdict = Join-Path $results 'verdict.txt'
if ((Test-Path -LiteralPath $log) -or (Test-Path -LiteralPath $uninstallLog) -or
    (Test-Path -LiteralPath $about) -or (Test-Path -LiteralPath $verdict)) {
    throw 'Use a new results directory for each run.'
}

$app = Join-Path $env:ProgramFiles 'CloudCoreSoft\Cloud Core Media Player\CloudCoreMediaPlayer.exe'
$shortcut = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\$($setupInfo.ProductName).lnk"
$dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
$description = "$windows build $build | $RuntimeScenario | Skip associations = $SkipAssociations | Setup SHA256 $hash"
$capabilities = 'SOFTWARE\CloudCoreSoft\Cloud Core Media Player\Capabilities'
$classes = 'SOFTWARE\Classes'
$application = "$classes\Applications\CloudCoreMediaPlayer.exe"

# Read the effective Explorer handler as well as the registered fallback.
# A protected selection may legitimately keep a different player in charge.
if (-not ('CCPlayerTest.Shell' -as [type])) {
    Add-Type -TypeDefinition @"
using System.Runtime.InteropServices;
using System.Text;
namespace CCPlayerTest {
    public static class Shell {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int AssocQueryStringW(uint flags, uint query, string extension,
            string extra, [Out] StringBuilder result, ref uint length);

        public static string Handler(string extension) {
            var name = new StringBuilder(512);
            uint length = (uint)name.Capacity;
            return AssocQueryStringW(0, 20, extension, null, name, ref length) == 0 ? name.ToString() : "";
        }
    }
}
"@
}

function Read-MediaFormats {
    $map = @{}
    foreach ($line in Get-Content -LiteralPath $ManifestPath) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -cnotmatch '^(Audio|Video|Playlist)=(\.[a-z0-9]+(?:,\.[a-z0-9]+)*)$') {
            throw "Invalid media format manifest row: $line"
        }
        $progId = "CloudCoreMediaPlayer.$($Matches[1])"
        foreach ($extension in $Matches[2].Split(',')) {
            if ($map.ContainsKey($extension)) { throw "Duplicate extension: $extension" }
            $map[$extension] = $progId
        }
    }
    foreach ($kind in 'Audio', 'Video', 'Playlist') {
        if (-not $map.ContainsValue("CloudCoreMediaPlayer.$kind")) { throw "Missing $kind formats." }
    }
    return $map
}

function Get-UserChoice {
    param([string]$Extension)
    $path = "SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\FileExts\$Extension\UserChoice"
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($path)
    if ($null -eq $key) { return $null }
    try { return "$($key.GetValue('ProgId'))|$($key.GetValue('Hash'))" }
    finally { $key.Dispose() }
}

function Get-UserClass {
    param([string]$Extension)
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey("SOFTWARE\Classes\$Extension")
    if ($null -eq $key) { return $null }
    try { return $key.GetValue('', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames) }
    finally { $key.Dispose() }
}

function Assert-MachineValue {
    param([string]$Path, [string]$Name, [bool]$Installed, [string]$Expected)
    $key = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($Path)
    try {
        # Empty OpenWithProgids and SupportedTypes values still count as registrations.
        $present = $null -ne $key -and $key.GetValueNames() -contains $Name
        if ($present -ne $Installed) { throw "Unexpected registration state at HKLM\$Path [$Name]. Expected present=$Installed." }
        if ($Installed -and $PSBoundParameters.ContainsKey('Expected') -and $key.GetValue($Name) -cne $Expected) {
            throw "Incorrect registration at HKLM\$Path [$Name]. Expected $Expected."
        }
    } finally { if ($key) { $key.Dispose() } }
}

function Assert-PlayerRegistration {
    param([bool]$Installed)
    Assert-MachineValue 'SOFTWARE\RegisteredApplications' $setupInfo.ProductName $Installed $capabilities
    $command = '"{0}" "%1"' -f $app
    $handlers = @($application) + @($formats.Values | Sort-Object -Unique | ForEach-Object { "$classes\$_" })
    foreach ($handler in $handlers) {
        Assert-MachineValue "$handler\shell\open\command" '' $Installed $command
    }
    foreach ($extension in $formats.Keys) {
        $progId = $formats[$extension]
        Assert-MachineValue "$capabilities\FileAssociations" $extension $Installed $progId
        Assert-MachineValue "$classes\$extension\OpenWithProgids" $progId $Installed
        Assert-MachineValue "$application\SupportedTypes" $extension $Installed
        $expectedClass = $classBefore[$extension]
        if ($Installed -and -not $SkipAssociations -and $progId -cne 'CloudCoreMediaPlayer.Playlist') {
            $expectedClass = $progId
        }
        if ((Get-UserClass $extension) -cne $expectedClass) {
            throw "Unexpected per-user media class for $extension (installed=$Installed, opt-out=$SkipAssociations)."
        }
        if ((Get-UserChoice $extension) -cne $choices[$extension]) {
            throw "Windows-protected choice changed for $extension."
        }
    }
    if (-not $Installed) {
        foreach ($path in ($handlers + $capabilities)) {
            if (Test-Path -LiteralPath "HKLM:\$path") { throw "Unexpected application registry key HKLM\$path." }
        }
    }
}

function Test-DesktopRuntime {
    if (-not (Test-Path -LiteralPath $dotnet)) { return $false }
    $runtimes = & $dotnet --list-runtimes
    $versions = @{}
    foreach ($runtime in $runtimes) {
        if ($runtime -match '^Microsoft\.(WindowsDesktop|NETCore)\.App (10\.0\.\d+) \[') {
            $framework = $Matches[1]
            $version = [version]$Matches[2]
            if (-not $versions.ContainsKey($framework) -or $version -gt $versions[$framework]) {
                $versions[$framework] = $version
            }
        }
    }
    return $versions.ContainsKey('WindowsDesktop') -and $versions.ContainsKey('NETCore') -and
        $versions.NETCore -ge $versions.WindowsDesktop
}

try {
    Set-Content -LiteralPath $verdict -Value "RUNNING $description"
    if (Test-Path -LiteralPath $app) { throw 'Restore a guest without the application installed.' }
    $formats = Read-MediaFormats
    $choices = @{}
    $handlerBefore = @{}
    $classBefore = @{}
    foreach ($extension in $formats.Keys) {
        $choices[$extension] = Get-UserChoice $extension
        $classBefore[$extension] = Get-UserClass $extension
        $handlerBefore[$extension] = [CCPlayerTest.Shell]::Handler($extension)
    }
    Assert-PlayerRegistration $false
    if ((Test-DesktopRuntime) -ne ($RuntimeScenario -eq 'Installed')) {
        throw "Guest runtime state is incompatible with the $RuntimeScenario scenario."
    }

    $option = if ($SkipAssociations) { ' CCASSOCIATE=0' } else { '' }
    $install = Start-Process -FilePath $setup -ArgumentList "/quiet /norestart /log `"$log`"$option" -Wait -PassThru -WindowStyle Hidden
    if ($install.ExitCode -ne 0) { throw "Setup ended with exit code $($install.ExitCode). See $log." }
    if (-not (Test-DesktopRuntime)) { throw 'A compatible x64 .NET Desktop Runtime is missing after setup.' }

    $trace = Get-Content -LiteralPath $log -Raw
    if ($RuntimeScenario -eq 'Installed') {
        if ($trace -notmatch 'Detected package: MicrosoftDesktopRuntime, state: Present' -or
            $trace -match '(?:Acquiring package|Applying execute package): MicrosoftDesktopRuntime') {
            throw 'Setup did not skip runtime download and installation.'
        }
    } else {
        $expected = @(
            'Acquiring package: MicrosoftDesktopRuntime,.*download from: https://builds\.dotnet\.microsoft\.com/'
            'Verified acquired payload: MicrosoftDesktopRuntime at path:'
            'Applying execute package: MicrosoftDesktopRuntime'
            'Applied execute package: MicrosoftDesktopRuntime, result: 0x0'
            'Applying execute package: CloudCoreMediaPlayer'
        )
        $position = 0
        foreach ($pattern in $expected) {
            $match = [regex]::new($pattern).Match($trace, $position)
            if (-not $match.Success) { throw "Setup did not log the expected prerequisite step ($pattern)." }
            $position = $match.Index + $match.Length
        }
    }

    if (-not (Test-Path -LiteralPath $shortcut)) { throw 'Setup did not create the Start menu shortcut.' }
    Assert-PlayerRegistration $true
    $report = foreach ($extension in ($formats.Keys | Sort-Object)) {
        $actual = [CCPlayerTest.Shell]::Handler($extension)
        [pscustomobject]@{
            Extension = $extension
            Before = $handlerBefore[$extension]
            After = $actual
            OpensWithPlayer = $actual -eq $formats[$extension] -or $actual -eq 'Applications\CloudCoreMediaPlayer.exe'
            ExistingUserChoice = $null -ne $choices[$extension]
        }
    }
    $report | Export-Csv -LiteralPath (Join-Path $results 'shell-handlers.csv') -Encoding UTF8 -NoTypeInformation
    $effective = @($report | Where-Object { $_.OpensWithPlayer }).Count
    Write-Output "Explorer currently associates $effective of $($formats.Count) extensions with CC Player."
    $appInfo = (Get-Item -LiteralPath $app).VersionInfo
    if ($appInfo.CompanyName -cne 'CloudCoreSoft' -or $appInfo.ProductName -cne $setupInfo.ProductName -or
        ([version]$appInfo.FileVersion).ToString(3) -cne ([version]$setupInfo.FileVersion).ToString(3)) {
        throw 'Installed app publisher or version does not match setup.'
    }

    $process = Start-Process -FilePath $app -ArgumentList "--verify-about `"$about`"" -PassThru -WindowStyle Hidden
    if (-not $process.WaitForExit(30000)) {
        $process.Kill()
        throw 'The installed app did not complete the About check.'
    }
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $about)) {
        throw 'The installed About check failed.'
    }

    $uninstall = Start-Process -FilePath $setup -ArgumentList "/uninstall /quiet /norestart /log `"$uninstallLog`"" -Wait -PassThru -WindowStyle Hidden
    if ($uninstall.ExitCode -ne 0) { throw "Uninstall ended with exit code $($uninstall.ExitCode). See $uninstallLog." }
    if ((Test-Path -LiteralPath $app) -or (Test-Path -LiteralPath $shortcut)) {
        throw 'Uninstall left the player executable or Start menu shortcut behind.'
    }
    Assert-PlayerRegistration $false
    if (-not (Test-DesktopRuntime)) { throw 'Uninstall removed the shared .NET Desktop Runtime.' }
    Set-Content -LiteralPath $verdict -Value "PASS $description | runtime path, installation, launcher, About, $($formats.Count) registered formats ($effective effective), preserved user choices and uninstall verified."
    Get-Content -LiteralPath $verdict
} catch {
    Set-Content -LiteralPath $verdict -Value "FAIL $description | $($_.Exception.Message)"
    throw
}

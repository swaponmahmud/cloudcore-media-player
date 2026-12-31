[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$AppPath,
    [Parameter(Mandatory)][string]$SetupPath,
    [Parameter(Mandatory)][string]$MsiPath,
    [Parameter(Mandatory)][string]$ProductName,
    [Parameter(Mandatory)][version]$ProductVersion
)

$ErrorActionPreference = 'Stop'

function Assert-Publisher {
    param([string]$Field, [string]$Value)

    if ($Value -cne 'CloudCoreSoft') {
        throw "$Field must be exactly 'CloudCoreSoft'. Found '$Value'."
    }
    Write-Output "Verified $Field = $Value"
}

# Resolve each File row through its Component and Directory. A flat filename
# check can miss VLC plug-ins placed in the wrong subdirectory.
function Assert-InstalledFiles {
    param($Database, [string]$PublishRoot)
    $directories = @{}
    $expected = @{}
    foreach ($item in Get-ChildItem -LiteralPath $PublishRoot -File -Recurse -Force) {
        $expected[$item.FullName.Substring($PublishRoot.Length + 1)] = $item.Length
    }
    $fileCount = $expected.Count
    $view = $Database.OpenView('SELECT `Directory`, `Directory_Parent`, `DefaultDir` FROM `Directory`')
    try {
        $view.Execute()
        while ($row = $view.Fetch()) {
            $directories[$row.StringData(1)] = @{
                Parent = $row.StringData(2)
                Name = ((($row.StringData(3) -split ':', 2)[0]) -split '\|', 2)[-1]
            }
        }
    } finally { $view.Close() }
    $view = $Database.OpenView('SELECT `File`.`FileName`, `File`.`FileSize`, `Component`.`Directory_` FROM `File`, `Component` WHERE `File`.`Component_` = `Component`.`Component`')
    try {
        $view.Execute()
        while ($row = $view.Fetch()) {
            $relative = ($row.StringData(1) -split '\|', 2)[-1]
            $folder = $row.StringData(3)
            $depth = 0
            while ($folder -cne 'PlayerFolder') {
                if (-not $directories.ContainsKey($folder) -or ++$depth -gt $directories.Count) {
                    throw "File outside the app directory or invalid directory tree for $relative."
                }
                $relative = $directories[$folder].Name + '\' + $relative
                $folder = $directories[$folder].Parent
            }
            if (-not $expected.ContainsKey($relative) -or $expected[$relative] -ne [long]$row.StringData(2)) {
                throw "MSI payload differs from publish output for $relative."
            }
            $expected.Remove($relative)
        }
    } finally { $view.Close() }
    if ($expected.Count -ne 0) { throw "MSI is missing files: $($expected.Keys -join ', ')" }
    Write-Output "Verified all $fileCount published file paths and sizes in the MSI."
}

if (-not ('CloudCorePlayerPackaging.IconResources' -as [type])) {
    Add-Type -Namespace CloudCorePlayerPackaging -Name IconResources -MemberDefinition @'
        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern uint ExtractIconEx(string file, int index, System.IntPtr large, System.IntPtr small, uint count);
'@
}

foreach ($path in @($AppPath, $SetupPath)) {
    $file = Get-Item -LiteralPath $path
    $versionInfo = $file.VersionInfo
    Assert-Publisher "$($file.Name) CompanyName" $versionInfo.CompanyName
    if ($versionInfo.ProductName -cne $ProductName -or
        ([version]$versionInfo.FileVersion).ToString(3) -cne $ProductVersion.ToString(3)) {
        throw "$($file.Name) must identify $ProductName $ProductVersion. Found '$($versionInfo.ProductName)' $($versionInfo.FileVersion)."
    }
    $iconCount = [CloudCorePlayerPackaging.IconResources]::ExtractIconEx($file.FullName, -1, [IntPtr]::Zero, [IntPtr]::Zero, 0)
    if ($iconCount -eq 0 -or $iconCount -eq [uint32]::MaxValue) {
        throw "$($file.Name) is missing an embedded icon."
    }
    Write-Output "Verified $($file.Name) product and version, with embedded icon."
}

function Read-MsiValue {
    param($Database, [string]$Query)

    $view = $record = $null
    try {
        $view = $Database.GetType().InvokeMember('OpenView', 'InvokeMethod', $null, $Database, @($Query))
        $null = $view.GetType().InvokeMember('Execute', 'InvokeMethod', $null, $view, $null)
        $record = $view.GetType().InvokeMember('Fetch', 'InvokeMethod', $null, $view, $null)
        if ($null -eq $record) {
            throw "Missing row for MSI query $Query"
        }
        $record.GetType().InvokeMember('StringData', 'GetProperty', $null, $record, @(1))
    } finally {
        if ($view) {
            $null = $view.GetType().InvokeMember('Close', 'InvokeMethod', $null, $view, $null)
        }
        foreach ($comObject in @($record, $view)) {
            if ($comObject) {
                [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($comObject)
            }
        }
    }
}

function Assert-PlayerAssociations {
    param($Database)
    $application = 'SOFTWARE\Classes\Applications\CloudCoreMediaPlayer.exe'
    $capabilities = 'SOFTWARE\CloudCoreSoft\Cloud Core Media Player\Capabilities'
    $command = '"[#PlayerExecutable]" "%1"'
    $icon = '"[#PlayerExecutable]",0'
    $expected = @{
        'SOFTWARE\RegisteredApplications|Cloud Core Media Player' = $capabilities
        "$capabilities|ApplicationName" = 'Cloud Core Media Player'
        "$capabilities|ApplicationDescription" = 'Play video, audio and local playlists with CC Player.'
        "$capabilities|ApplicationIcon" = $icon
        "$application|FriendlyAppName" = 'Cloud Core Media Player'
        "$application\DefaultIcon|" = $icon
        "$application\shell\open\command|" = $command
    }
    $template = Join-Path (Split-Path -Parent $AppPath) 'Deployment\CCPlayer-DefaultAssociations.xml'
    [xml]$policy = Get-Content -LiteralPath $template -Raw
    $admin = @{}
    foreach ($entry in $policy.DefaultAssociations.Association) {
        if ($entry.ApplicationName -cne $ProductName) { throw 'Wrong player in the administrative template.' }
        $admin.Add($entry.Identifier, $entry.ProgId)
    }
    $types = 0
    foreach ($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\Library\MediaFormats.txt')) {
        $kind, $formats = $line.Split('=')
        $handler = "CloudCoreMediaPlayer.$kind"
        $base = "SOFTWARE\Classes\$handler"
        $expected.Add("$base|", "Cloud Core Media Player $kind")
        $expected.Add("$base\DefaultIcon|", $icon)
        $expected.Add("$base\shell\open\command|", $command)
        foreach ($ext in $formats.Split(',')) {
            if ($admin[$ext] -cne $handler) { throw "Template has no matching handler for $ext." }
            $admin.Remove($ext)
            $expected.Add("$capabilities\FileAssociations|$ext", $handler)
            $expected.Add("$application\SupportedTypes|$ext", '')
            $expected.Add("SOFTWARE\Classes\$ext\OpenWithProgids|$handler", '')
            $types++
        }
    }
    if ($admin.Count) { throw 'Unexpected assignments in the administrative template.' }
    Write-Output "Verified $types optional administrator template mappings."
    $count = $expected.Count
    $view = $Database.OpenView('SELECT `Root`, `Key`, `Name`, `Value`, `Component_` FROM `Registry`')
    try {
        $view.Execute()
        while ($row = $view.Fetch()) {
            $entry = $row.StringData(2) + '|' + $row.StringData(3)
            if ($row.StringData(1) -cne '2' -or $row.StringData(5) -cne 'PlayerRegistration' -or
                !$expected.ContainsKey($entry) -or $expected[$entry] -cne [string]$row.StringData(4)) {
                throw "Unexpected MSI registry write: $entry"
            }
            $expected.Remove($entry)
        }
    } finally { $view.Close() }
    if ($expected.Count) { throw "Missing registry values: $($expected.Keys -join ', ')" }
    $flags = Read-MsiValue $Database 'SELECT `Attributes` FROM `Component` WHERE `Component` = ''PlayerRegistration'''
    if (([int]$flags -band 260) -ne 260) { throw 'Expected a 64-bit component with a registry key path.' }
    $null = Read-MsiValue $Database 'SELECT `Feature_` FROM `FeatureComponents` WHERE `Component_` = ''PlayerRegistration'' AND `Feature_` = ''MediaPlayer'''
    Write-Output "Verified all $count MSI registration values for $types formats, including quoted commands and no protected default writes."
}

function Assert-InstallerActions {
    param($Database)
    if ((Read-MsiValue $Database "SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'CCASSOCIATE'") -cne '1') {
        throw 'File association option must be checked by default.'
    }
    foreach ($action in 'InstallMediaClasses','RestoreMediaClasses') {
        $install = $action -ceq 'InstallMediaClasses'
        $command = if ($install) { '--install-media-classes' } else { '--restore-media-classes' }
        $flags = if ($install) { 1618 } else { 1106 }
        $expected = if ($install) { 'NOT Installed AND CCASSOCIATE = "1" AND NOT REMOVE' } else { 'Installed AND REMOVE = "ALL"' }
        $source = Read-MsiValue $Database "SELECT ``Source`` FROM ``CustomAction`` WHERE ``Action`` = '$action'"
        $target = Read-MsiValue $Database "SELECT ``Target`` FROM ``CustomAction`` WHERE ``Action`` = '$action'"
        $kind = Read-MsiValue $Database "SELECT ``Type`` FROM ``CustomAction`` WHERE ``Action`` = '$action'"
        $rule = Read-MsiValue $Database "SELECT ``Condition`` FROM ``InstallExecuteSequence`` WHERE ``Action`` = '$action'"
        if ($source -cne 'PlayerExecutable' -or $target -cne $command -or [int]$kind -ne $flags -or $rule -cne $expected) {
            throw "Invalid MSI settings for $action ($source, $target, $kind, $rule)."
        }
        $order = [int](Read-MsiValue $Database "SELECT ``Sequence`` FROM ``InstallExecuteSequence`` WHERE ``Action`` = '$action'")
        $before = if ($install) { 'InstallFinalize' } else { 'RemoveFiles' }
        $after = if ($install) { 'WriteRegistryValues' } else { 'InstallInitialize' }
        $high = [int](Read-MsiValue $Database "SELECT ``Sequence`` FROM ``InstallExecuteSequence`` WHERE ``Action`` = '$before'")
        $low = [int](Read-MsiValue $Database "SELECT ``Sequence`` FROM ``InstallExecuteSequence`` WHERE ``Action`` = '$after'")
        if ($order -le $low -or $order -ge $high) { throw "$action is out of order." }
    }
    Write-Output 'Verified MSI default-on option, per-user execution context, action arguments and install/uninstall order.'
}

$installer = $database = $summary = $null
try {
    $msi = (Resolve-Path -LiteralPath $MsiPath).Path
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $database = $installer.GetType().InvokeMember('OpenDatabase', 'InvokeMethod', $null, $installer, @($msi, 0))
    Assert-Publisher 'MSI Manufacturer' (Read-MsiValue $database 'SELECT `Value` FROM `Property` WHERE `Property` = ''Manufacturer''')
    $msiProduct = Read-MsiValue $database 'SELECT `Value` FROM `Property` WHERE `Property` = ''ProductName'''
    $msiVersion = Read-MsiValue $database 'SELECT `Value` FROM `Property` WHERE `Property` = ''ProductVersion'''
    if ($msiProduct -cne $ProductName -or ([version]$msiVersion).ToString(3) -cne $ProductVersion.ToString(3)) {
        throw "The MSI must identify $ProductName $ProductVersion. Found '$msiProduct' $msiVersion."
    }

    $summary = $database.GetType().InvokeMember('SummaryInformation', 'GetProperty', $null, $database, @(0))
    Assert-Publisher 'MSI Summary Author' ($summary.GetType().InvokeMember('Property', 'GetProperty', $null, $summary, @(4)))

    $fileNameField = Read-MsiValue $database 'SELECT `FileName` FROM `File` WHERE `File` = ''PlayerExecutable'''
    $fileName = ($fileNameField -split '\|', 2)[-1]
    if ($fileName -cne 'CloudCoreMediaPlayer.exe') {
        throw "The MSI must install CloudCoreMediaPlayer.exe. Found '$fileName'."
    }
    Write-Output "Verified MSI executable name = $fileName"

    $shortcutName = Read-MsiValue $database 'SELECT `Name` FROM `Shortcut` WHERE `Shortcut` = ''PlayerStartMenu'''
    $shortcutIcon = Read-MsiValue $database 'SELECT `Icon_` FROM `Shortcut` WHERE `Shortcut` = ''PlayerStartMenu'''
    $arpIcon = Read-MsiValue $database 'SELECT `Value` FROM `Property` WHERE `Property` = ''ARPPRODUCTICON'''
    $null = Read-MsiValue $database 'SELECT `Name` FROM `Icon` WHERE `Name` = ''PlayerShortcut.exe'''
    if (($shortcutName -split '\|', 2)[-1] -cne $ProductName -or $shortcutIcon -cne 'PlayerShortcut.exe' -or $arpIcon -cne $shortcutIcon) {
        throw 'MSI shortcut name or icon registration is incorrect.'
    }
    Write-Output 'Verified MSI product, version, shortcut, and icon registration.'
    Assert-PlayerAssociations $database
    Assert-InstallerActions $database
    Assert-InstalledFiles $database (Split-Path -Parent (Get-Item -LiteralPath $AppPath).FullName)
} finally {
    foreach ($comObject in @($summary, $database, $installer)) {
        if ($comObject) {
            [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($comObject)
        }
    }
}

[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$AdminTemplate
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$props = ([xml](Get-Content -Raw -LiteralPath (Join-Path $project 'Directory.Build.props'))).Project.PropertyGroup
$name = $props.ProductName
$capabilities = "SOFTWARE\$($props.PublisherName)\$name\Capabilities"
$classes = 'SOFTWARE\Classes'
$application = "$classes\Applications\CloudCoreMediaPlayer.exe"
$command = '"[#PlayerExecutable]" "%1"'
$icon = '"[#PlayerExecutable]",0'

# WiX owns only our values. Other players and the user's defaults are left alone.
[xml]$wix = '<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs"><Fragment><ComponentGroup Id="MediaAssociations" Directory="PlayerFolder"><Component Id="PlayerRegistration" Guid="CC2EFBDA-75FA-405E-9638-BFE99A7415CE" Bitness="always64" /></ComponentGroup></Fragment></Wix>'
$component = $wix.Wix.Fragment.ComponentGroup.Component
function Add-PlayerValue {
    param([string]$Path, [string]$Entry, [string]$Data, [switch]$KeyPath)
    $value = $wix.CreateElement('RegistryValue', $component.NamespaceURI)
    $value.SetAttribute('Root', 'HKLM')
    $value.SetAttribute('Key', $Path)
    if ($Entry) { $value.SetAttribute('Name', $Entry) }
    $value.SetAttribute('Type', 'string')
    $value.SetAttribute('Value', $Data)
    if ($KeyPath) { $value.SetAttribute('KeyPath', 'yes') }
    [void]$component.AppendChild($value)
}

Add-PlayerValue 'SOFTWARE\RegisteredApplications' $name $capabilities -KeyPath
Add-PlayerValue $capabilities 'ApplicationName' $name
Add-PlayerValue $capabilities 'ApplicationDescription' 'Play video, audio and local playlists with CC Player.'
Add-PlayerValue $capabilities 'ApplicationIcon' $icon
Add-PlayerValue $application 'FriendlyAppName' $name
Add-PlayerValue "$application\DefaultIcon" '' $icon
Add-PlayerValue "$application\shell\open\command" '' $command

# Optional deployment data only. Neither the installer nor the player sets
# device policy or modifies the current user's Windows default selections.
[xml]$policy = '<?xml version="1.0" encoding="UTF-8"?><DefaultAssociations/>'
$seen = @{}
$categories = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $project 'Library\MediaFormats.txt')) {
    if ($line -cnotmatch '^(Audio|Video|Playlist)=(\.[a-z0-9]+(?:,\.[a-z0-9]+)*)$') {
        throw "Malformed media association list: $line"
    }
    $kind = $Matches[1]
    $extensions = $Matches[2].Split(',')
    $categories.Add($kind, $true)
    $progId = "CloudCoreMediaPlayer.$kind"
    Add-PlayerValue "$classes\$progId" '' "$name $kind"
    Add-PlayerValue "$classes\$progId\DefaultIcon" '' $icon
    Add-PlayerValue "$classes\$progId\shell\open\command" '' $command
    foreach ($extension in $extensions) {
        $seen.Add($extension, $true)
        $item = $policy.CreateElement('Association')
        $item.SetAttribute('Identifier', $extension)
        $item.SetAttribute('ProgId', $progId)
        $item.SetAttribute('ApplicationName', $name)
        [void]$policy.DocumentElement.AppendChild($item)
        Add-PlayerValue "$capabilities\FileAssociations" $extension $progId
        Add-PlayerValue "$classes\$extension\OpenWithProgids" $progId ''
        Add-PlayerValue "$application\SupportedTypes" $extension ''
    }
}
if ($categories.Count -ne 3) { throw 'Expected Audio, Video and Playlist groups.' }
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Destination))
$wix.Save($Destination)
if ($AdminTemplate) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($AdminTemplate))
    $policy.Save($AdminTemplate)
}
Write-Output "Generated Windows handlers for $($seen.Count) file types."

#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PublishDir,
    [Parameter(Mandatory)] [string] $OutputDir
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $PublishDir).Path
$info = (Get-Item -LiteralPath (Join-Path $source 'CloudCoreMediaPlayer.exe')).VersionInfo
if ($info.CompanyName -cne 'CloudCoreSoft' -or $info.ProductName -cne 'Cloud Core Media Player') {
    throw 'Check the player publisher and product metadata.'
}
foreach ($item in 'Profile','CCPlayer.portable') {
    if (Test-Path -LiteralPath (Join-Path $source $item)) { throw 'Use a clean publish directory.' }
}
$version = $info.FileVersionRaw.ToString(3)
$target = [IO.Directory]::CreateDirectory($OutputDir).FullName
if ($target.StartsWith($source + '\',[StringComparison]::OrdinalIgnoreCase) -or $target -eq $source) {
    throw 'Place the ZIP outside the publish directory.'
}
$zip = Join-Path $target "CCPlayer-$version-win-x64-portable.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($source,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
$archive = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Update)
try { [void]$archive.CreateEntry('CCPlayer.portable') }
finally { $archive.Dispose() }
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($item in 'CCPlayer.portable','CloudCoreMediaPlayer.exe','CloudCoreMediaPlayer.runtimeconfig.json',
                     'libvlc/win-x64/libvlc.dll','libvlc/win-x64/libvlccore.dll') {
        if (!$archive.GetEntry($item)) { throw "Missing portable component $item." }
    }
}
finally { $archive.Dispose() }
Write-Host "Verified $zip"

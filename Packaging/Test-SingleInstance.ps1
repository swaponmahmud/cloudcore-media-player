#Requires -Version 7.0
using namespace System.Windows.Automation
using namespace System.Diagnostics
using namespace System.IO

[CmdletBinding()]
param([Parameter(Mandatory)][string]$AppPath)

$ErrorActionPreference = 'Stop'
$app = Get-Item -LiteralPath $AppPath
if ($app.Name -ine 'CloudCoreMediaPlayer.exe' -or $app.VersionInfo.CompanyName -cne 'CloudCoreSoft' -or
    [version]$app.VersionInfo.FileVersion -lt [version]'1.2.4') {
    throw 'Use a CC Player build that supports isolated test sessions (1.2.4 or newer).'
}
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
if (-not ('CCPlayerTest.Windows' -as [type])) {
    # Offscreen windows with ShowInTaskbar=false do not always have a Process.MainWindowHandle.
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace CCPlayerTest {
    public static class Windows {
        private delegate bool Callback(IntPtr window, IntPtr state);
        [DllImport("user32.dll")] private static extern bool EnumWindows(Callback callback, IntPtr state);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        public static IntPtr[] ForProcess(int id) {
            var result = new List<IntPtr>();
            EnumWindows((window, state) => {
                uint pid;
                GetWindowThreadProcessId(window, out pid);
                if (pid == id && IsWindowVisible(window)) result.Add(window);
                return true;
            }, IntPtr.Zero);
            return result.ToArray();
        }
    }
}
'@
}

# The test session opts only these child processes into separate IPC, an in-memory
# history, default skin, offscreen window and silent LibVLC output.
$session = [Guid]::NewGuid().ToString('N')
$dir = Join-Path ([Path]::GetTempPath()) "CC Player $session"
$media = Join-Path $dir 'Test songs'
$paths = @('First track.wav', 'Second track গান.wav', 'Third track.wav', 'Fourth track.wav') |
    ForEach-Object { Join-Path $media $_ }
$children = [System.Collections.Generic.List[Process]]::new()

function Start-TestPlayer([string[]]$Files = @(), [string]$WorkingDirectory = $dir) {
    $start = [ProcessStartInfo]::new($app.FullName)
    $start.UseShellExecute = $false
    $start.WorkingDirectory = $WorkingDirectory
    $start.Environment['CC_PLAYER_TEST_SESSION'] = $session
    foreach ($file in $Files) { $start.ArgumentList.Add($file) }
    $child = [Process]::Start($start)
    $children.Add($child)
    return $child
}

function Wait-PlayerResult([string]$Description, [scriptblock]$Check) {
    $timer = [Stopwatch]::StartNew()
    do {
        $result = & $Check
        if ($result) { return $result }
        Start-Sleep -Milliseconds 80
    } while ($timer.Elapsed.TotalSeconds -lt 15)
    throw "Timed out waiting for $Description."
}

function Wait-PlayerWindow([Process]$Player) {
    Wait-PlayerResult 'one player window' {
        if ($Player.HasExited) { throw "Primary player exited with code $($Player.ExitCode)." }
        $handles = [CCPlayerTest.Windows]::ForProcess($Player.Id)
        if ($handles.Length -gt 1) { throw 'Found duplicate top-level player windows.' }
        if ($handles.Length -eq 1) {
            $view = [AutomationElement]::FromHandle($handles[0])
            if ($view.Current.Name -eq 'Cloud Core Media Player') { return $view }
        }
    }
}

function Read-PlayerLabel([AutomationElement]$Window, [string]$Id) {
    $condition = [PropertyCondition]::new([AutomationElement]::AutomationIdProperty, $Id)
    $element = $Window.FindFirst([TreeScope]::Descendants, $condition)
    if ($element) { return $element.Current.Name }
}

function Assert-Playback([Process]$Player, [AutomationElement]$Window, [string]$File, [int]$Count) {
    $expected = [Path]::GetFileNameWithoutExtension($File)
    $null = Wait-PlayerResult "playback of $expected with $Count queued" {
        if ($Player.HasExited) { throw 'Original player exited during playback.' }
        $handles = [CCPlayerTest.Windows]::ForProcess($Player.Id)
        if ($handles.Length -ne 1 -or $handles[0].ToInt64() -ne $Window.Current.NativeWindowHandle) {
            throw 'Playback did not stay in the original window.'
        }
        return (Read-PlayerLabel $Window 'AudioTitle') -ceq $expected -and
            (Read-PlayerLabel $Window 'AudioDetails') -like '*Playing*' -and
            (Read-PlayerLabel $Window 'ListLabel') -eq "Playlist ($Count)"
    }
}

function Assert-Forwarded([Process]$Client) {
    $timer = [Stopwatch]::StartNew()
    while (-not $Client.WaitForExit(50)) {
        if ([CCPlayerTest.Windows]::ForProcess($Client.Id).Length) { throw 'Secondary process opened a visible window.' }
        if ($timer.Elapsed.TotalSeconds -gt 15) { throw 'Secondary process did not exit.' }
    }
    if ($Client.ExitCode -ne 0) { throw "Forwarding failed with exit code $($Client.ExitCode)." }
}

function Close-TestPlayer([Process]$Player, [AutomationElement]$Window) {
    $Window.GetCurrentPattern([WindowPattern]::Pattern).Close()
    if (-not $Player.WaitForExit(10000) -or $Player.ExitCode -ne 0) { throw 'Player did not exit cleanly.' }
}

$null = New-Item -ItemType Directory -Path $dir
try {
    $null = New-Item -ItemType Directory -Path $media
    # 60 seconds of zero-valued 16-bit PCM, 8 kHz mono.
    $writer = [BinaryWriter]::new([File]::Open($paths[0], [FileMode]::CreateNew))
    try {
        $length = 60 * 8000 * 2
        $writer.Write([char[]]'RIFF')
        $writer.Write([int]($length + 36))
        $writer.Write([char[]]'WAVEfmt ')
        $writer.Write([int]16)
        $writer.Write([int16]1)
        $writer.Write([int16]1)
        $writer.Write([int]8000)
        $writer.Write([int]16000)
        $writer.Write([int16]2)
        $writer.Write([int16]16)
        $writer.Write([char[]]'data')
        $writer.Write([int]$length)
        $writer.Write([byte[]]::new($length))
    } finally { $writer.Dispose() }
    foreach ($path in $paths[1..3]) { [File]::Copy($paths[0], $path) }

    $first = Start-TestPlayer $paths[0]
    $window = Wait-PlayerWindow $first
    Assert-Playback $first $window $paths[0] 1
    $pattern = $window.GetCurrentPattern([WindowPattern]::Pattern)
    $pattern.SetWindowVisualState([WindowVisualState]::Minimized)
    $null = Wait-PlayerResult 'minimize' { $pattern.Current.WindowVisualState -eq [WindowVisualState]::Minimized }
    Assert-Forwarded (Start-TestPlayer $paths[1])
    $null = Wait-PlayerResult 'restore' { $pattern.Current.WindowVisualState -eq [WindowVisualState]::Normal }
    Assert-Playback $first $window $paths[1] 2
    Write-Output 'PASS the existing minimized window restores and plays a Unicode path with spaces'

    $relative = $paths[2..3] | ForEach-Object { [Path]::GetFileName($_) }
    Assert-Forwarded (Start-TestPlayer $relative $media)
    Assert-Playback $first $window $paths[2] 4
    Assert-Forwarded (Start-TestPlayer)
    Assert-Playback $first $window $paths[2] 4
    Write-Output 'PASS multiple relative paths from another folder append in order and an empty launch preserves playback'

    Assert-Forwarded (Start-TestPlayer @('--skins'))
    $picker = Wait-PlayerResult 'Settings owned by the first player' {
        foreach ($hwnd in [CCPlayerTest.Windows]::ForProcess($first.Id)) {
            $candidate = [AutomationElement]::FromHandle($hwnd)
            if ($candidate.Current.Name -eq 'CC Player Settings') { return $candidate }
        }
    }
    Assert-Forwarded (Start-TestPlayer @('--skins'))
    $picker.GetCurrentPattern([WindowPattern]::Pattern).Close()
    $null = Wait-PlayerResult 'only the original player after dismissing Settings' {
        [CCPlayerTest.Windows]::ForProcess($first.Id).Length -eq 1
    }
    Assert-Playback $first $window $paths[2] 4
    Write-Output 'PASS two skin shortcut launches use a single Settings dialog without replacing playback'
    $burst = @(foreach ($path in $paths) { Start-TestPlayer $path })
    foreach ($client in $burst) { Assert-Forwarded $client }
    $null = Wait-PlayerResult 'all four concurrent launches in the queue' {
        (Read-PlayerLabel $window 'ListLabel') -eq 'Playlist (8)'
    }
    Write-Output 'PASS four concurrent file launches all reach the existing player'
    Close-TestPlayer $first $window

    $pair = @((Start-TestPlayer $paths[0]), (Start-TestPlayer $paths[1]))
    $null = Wait-PlayerResult 'one process to forward after simultaneous launch' { $pair[0].HasExited -or $pair[1].HasExited }
    $client = if ($pair[0].HasExited) { 0 } else { 1 }
    Assert-Forwarded $pair[$client]
    $winner = $pair[1 - $client]
    $window = Wait-PlayerWindow $winner
    Assert-Playback $winner $window $paths[$client] 2
    Close-TestPlayer $winner $window
    Write-Output 'PASS after closing the player, two cold launches share one new window and both files arrive'
} finally {
    foreach ($child in $children) {
        if (-not $child.HasExited) {
            $child.Kill()
            $null = $child.WaitForExit(5000)
        }
        $child.Dispose()
    }
    foreach ($path in $paths) { [File]::Delete($path) }
    if ([Directory]::Exists($media)) { [Directory]::Delete($media) }
    [Directory]::Delete($dir)
}

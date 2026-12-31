# Cloud Core Media Player

**[Download Setup.exe for Windows x64](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/Setup.exe)** · [Pre-release notes](https://github.com/swaponmahmud/cloudcore-media-player/releases/tag/cloud-core-media-player-v5.0.0-preview.1) · [SHA-256](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/Setup.exe.sha256)

**CC Player 5.0.0** is a Windows x64 media player from [CloudCoreSoft](https://cloudcoresoft.com/). It uses .NET 10 WPF and ships with VideoLAN LibVLC 3.0.24. No separate VLC installation or codec pack is required.

[Portable ZIP](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/CCPlayer-5.0.0-win-x64-portable.zip) · [New features and settings](Features.md) · [Live TV guide](TvGuide.md)

[Media studio and AI](Studio.md) · [TV and network devices](Network.md) · [Appearance and Winamp skins](Look.md)

**New in CC Player 5.0.0**

- **[Advanced video](Features.md#advanced-video)** adds drag-to-seek, zoom and crop with black-bar detection, 4K and 8K playback priority, [clip export](Studio.md) and [a four-video grid](MultiVideo.md).
- **[Advanced audio](Features.md#advanced-audio)** adds virtual surround, 8D headphone orbit, karaoke vocal reduction, [automatic album covers](CoverArt.md) and shareable EQ presets.

**Also available**

Open **Media Center** to find AmaderFTP movies, search categories or load Live TV. Pair a phone with the QR under **Tools → Network & devices**. Availability depends on the provider network.

- **Playback controls** includes click to pause, optional edge seeking, per-notch volume steps and automatic folder queues. [See all gestures and shortcuts](Features.md).
- **Music tools** includes 31-band stereo processing, audio output selection and optional synchronized lyrics.
- **Settings → Skin designer** saves a photo, palette and layout. Try Modern Glass Pro, Black & Gold Premium, WMP 10 or Sony Walkman Classic.
- **[Component Manager](Components.md)** downloads and updates optional FFmpeg and AI components with progress, cancellation and removal.

**Timeline seeking.** Click on the timeline to jump forward or backward in a seekable video or song. Drag the playhead and release to choose a different position. Playback stays paused if it was paused before the seek.

**New in 3.0.0** — Resume from a thumbnail, import a classic Winamp skin, watch a multi-channel TV grid or use a phone as a remote. **Tools → System & privacy** offers a PIN-protected media index, private mode, decoder selection, recovery and update options. **Media studio** uses a separately configured FFmpeg executable and optional AI services. Normal playback uses the bundled engine.

Play local files, playlists and network streams in one window. Open **Tools** for video adjustments, bookmarks, a music library, lyrics, live TV and dual subtitles. Choose **Settings → Preferences** for Bengali controls, shortcut editing, session restore and optional update notifications.

**5.0.0 Preview 1.** GitHub signs the [build provenance](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/CCPlayer-5.0.0.sigstore.json). Setup.exe and the player have no Windows Authenticode signature. Testing on Windows 11 and clean PCs with and without the runtime is pending. See the [release notes](RELEASE-NOTES.md).

![CC Player desktop window with playback controls](docs/player.png)

## Verify this build

GitHub Actions signs the build provenance for Setup.exe, the portable ZIP and the checksum file. The Windows executables have no Authenticode signature. Verify the files against the CloudCoreSoft project with [GitHub CLI](https://cli.github.com/manual/gh_attestation_verify). The [Sigstore bundle](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/CCPlayer-5.0.0.sigstore.json) contains the signed attestation.

```powershell
gh attestation verify Setup.exe --repo swaponmahmud/cloudcore-media-player --signer-workflow swaponmahmud/cloudcore-media-player/.github/workflows/cc-player-500-preview.yml --source-ref refs/heads/main --deny-self-hosted-runners
gh attestation verify CCPlayer-5.0.0-win-x64-portable.zip --repo swaponmahmud/cloudcore-media-player --bundle CCPlayer-5.0.0.sigstore.json --deny-self-hosted-runners
```

## Get updates from GitHub

If you have 1.2.5 or earlier, run the 5.0.0 installer once to get the updater. In 1.2.6 and later, open **About CC Player** and select **Check for updates**. This preview includes pre-releases by default. Clear the checkbox before checking to see only stable releases for this session.

If 1.2.6 or 2.0.0 reports a timeout, download **Setup.exe** from the release page in your browser and install it once. The improved download retries introduced in 2.0.1 are included.

When a newer version appears, choose **Download update**. You can cancel while the player is checking or downloading. CC Player checks the size and SHA-256 digest published by GitHub and checks the product, publisher metadata and version in the installer. Save your playlist, then select **Install update**. The player closes once Setup starts. Follow the Windows prompts and open CC Player when setup finishes. Daily startup checks and background downloads are optional. Installation always requires confirmation. Use a new ZIP for portable updates.

A transfer has a 45-second network inactivity limit. There is no fixed 15-minute download cutoff. CC Player makes up to three attempts within one download and requests the remaining bytes when a partial transfer can be resumed. It starts over if the server returns the whole file. Cancelling clears the incomplete installer. A manual retry starts a new transfer. If the connection keeps failing, choose **Download in browser** for the selected release and compare the download against its published checksum before running it.

![The About window with the Check for updates button](docs/about.png)

## Install or update

Save any playlists or other work you want to keep, close all CC Player windows and run **Setup.exe**. Review the file association checkbox before clicking **Install**. Approve the installation if Windows asks. Setup checks the x64 .NET Desktop and Core runtimes against the application's requirements. If a compatible pair is present, setup skips the runtime download. Otherwise it downloads Microsoft .NET Desktop Runtime 10.0.15 over HTTPS, verifies its SHA-512 checksum and installs it first. If this step fails, check the setup log, restore connectivity if necessary and retry **Setup.exe**.

Setup installs the app under `%ProgramFiles%\CloudCoreSoft\Cloud Core Media Player` and creates a Start menu shortcut. To upgrade, close any older preview copies and run the 5.0.0 preview installer under your usual account. Keep the existing skin preferences. If an older profile has a custom audio skin, opening the updated player without a file will show that audio skin until you choose otherwise.

### Open files in the same window

CC Player uses one player window per signed-in user and Windows session. Double-click a file associated with CC Player in File Explorer, or choose **Open with → Cloud Core Media Player**. If the player is open, it restores the window if minimized, adds the new file to the end of the playlist and starts playing it. Earlier entries stay in the playlist. For several files passed in one launch, playback starts with the first new playable item.

Opening the Start menu shortcut again brings the existing window forward and keeps the current track playing. Running `CloudCoreMediaPlayer.exe --skins` opens Settings for that player.

### Choose which files open in CC Player

**Associate audio and video files with CC Player** is checked by default. Leave it checked to set CC Player as the fallback for 32 audio and 39 video extensions in your Windows account. Clear it to keep your current file mappings. On the final screen, **Launch CC Player** opens the player. Setup never opens Windows Settings.

With the option enabled, setup sets standard per-user Win32 file classes under `HKCU\Software\Classes` for these 71 extensions. Existing Windows-protected app choices take priority. Windows may still ask which app to use. The two playlist extensions, `.m3u` and `.m3u8`, keep their current associations. If you use `.ts` for TypeScript, check its default editor after installation.

Setup changes fallback mappings only when it runs under the same account as the signed-in interactive user. It skips those changes under SYSTEM or when a different administrator account supplies credentials. For a quiet install that explicitly skips fallback changes, run `Setup.exe /quiet /norestart CCASSOCIATE=0`.

Either installation choice registers all 73 extensions from [MediaFormats.txt](Library/MediaFormats.txt) for **Open with** and **Default apps**. To check which formats Windows actually opens with CC Player, see **Settings → File associations** in the player. Choose **Open Windows Default apps** to change a protected default or select an individual extension under **Set defaults by app → Cloud Core Media Player → Manage**. Return to the player to refresh the check marks. Playback still depends on the actual codecs, media and hardware.

### Optional defaults for managed Windows 10 devices

Setup includes a template at `%ProgramFiles%\CloudCoreSoft\Cloud Core Media Player\Deployment\CCPlayer-DefaultAssociations.xml`. Setup never applies the template or changes Group Policy.

On managed PCs, an administrator can review the template and merge the desired associations into a copy of the organization's existing XML. Preserve unrelated defaults, particularly formats shared by other applications. Deploy the reviewed file through **Computer Configuration → Administrative Templates → Windows Components → File Explorer → Set a default associations configuration file**. Windows applies those mappings at sign-in when the policy is enabled. Test in a pilot group first. Remove the CC Player mappings from the policy before uninstalling the player.

## Choose a skin

![Video and audio skin choices in CC Player Settings](docs/skins.png)

1. Press `Ctrl+,` to open **Settings → Skins**. Choose an audio skin and a video skin in either order.
2. Under **When empty**, select **Audio player** or **Video player** to choose the layout you see when you open CC Player without a file or stop playback. Selecting an audio skin defaults the empty window to **Audio player**. Picking a video skin afterward in the same dialog keeps that choice. You can override it explicitly, including when either skin is **CC Modern**.
3. Click **Save skins**. CC Player verifies the selections before closing the dialog. If saving fails, correct the reported problem and retry in the same dialog. **Cancel** discards the preview.

For example, select **PowerMP3** for audio and **WMP 9 Classic** for video. Save with **When empty → Audio player**. The empty window shows PowerMP3. Open a video to see WMP 9 Classic, then press `S` to return to PowerMP3. During playback, the media type always determines which skin appears. The window resizes to fit its controls. **Modern Glass Pro** is the default for both modes on a fresh profile.

| Mode | Skin | Layout and controls |
| --- | --- | --- |
| Both | Modern Glass Pro, Black & Gold Premium | Welcome screen with Media Center and a full transport bar |
| Video | WMP 10 | Blue tabs, illuminated playback controls and a full-width seek bar |
| Audio | Sony Walkman Classic | Horizontal cassette, moving reels and cover art |
| Video | WMP 9 Classic | Blue title bar, compact menu and playback controls below the picture |
| Video | PowerDVD 11 | Dark frame with colored tabs, a wide video area and a centered play button |
| Video | DivX Classic | Slim light frame, black screen and a separate time display |
| Video | WMP 11, WMP 12, KMPlayer Classic, GOM Classic, RealPlayer | Distinct title bars, idle screens, seeking and playback controls |
| Audio | JetAudio, AIMP, N-Series, Walkman | Wide desktop decks and portrait music players with local artwork |
| Either | Custom | Editable accent, controls, background and glow colors with JSON import and export |
| Audio | Winamp Classic | Three stacked panels for playback, a 10-band equalizer with preamp and a clickable playlist |
| Audio | PowerMP3 | Portrait layout with a track card, star ratings, seek and volume sliders, **PL** and **EQ** keys |
| Audio | LCG Jukebox | Compact phone layout with a track display, round transport buttons and bottom menu keys |

Click **PL** where available or press `Ctrl+L` to open the regular playlist. Right-click the player to reach **Settings** and **About CC Player** in any skin. Enlarge the window for easier use of the smaller controls. Changing skins preserves the current media.

PowerMP3 replaces the earlier Ultra MP3 design. The saved ID stays `ultra`, so existing selections carry over. PowerMP3 keeps star ratings in memory for the current session. Files in the audio-only formats keep the music layout even if an attached cover is reported as a video stream. Mixed Ogg containers still use video detection. Sample rate and bitrate appear when available. The animated spectrum bars are decorative.

CloudCoreSoft created these WPF layouts using classic media players as visual references. The names identify their design inspirations. The skins imply no vendor endorsement and add no disc or codec support. LibVLC handles playback in every skin.

CC Player stores both choices and the idle mode in `%LOCALAPPDATA%\CloudCoreSoft\CC Player\skins.json`. A missing or invalid preferences file restores CC Modern at startup. CC Player checks this profile once a second and when activated. If Settings is open, the player waits until the dialog closes before loading any external changes.

## Portable package

Extract the full portable ZIP in a writable folder and start **CloudCoreMediaPlayer.exe**. Keep the marker file and the bundled libraries together. This edition requires .NET 10 Desktop Runtime x64 on the PC and stores preferences next to the executable. See [portable use](Features.md#portable-use). To package a clean release build run `.\Packaging\Build-Portable.ps1 -PublishDir <build-folder>\app -OutputDir <build-folder>`.

## Run the development build

For local evaluation with the x64 Microsoft .NET Desktop Runtime 10.0.x installed, keep the published app folder intact and run `CloudCoreMediaPlayer.exe`. Running the executable directly skips installer registration. You can also pass one or more quoted media paths on the command line.

Select **Open files** or drop media on the player. Choose **Open stream** to enter a complete HTTP, HTTPS, RTSP or UDP media address. Use **Playlist** to add a folder, save an M3U8, or remove entries from the queue. Double-click a queue item to play it. Dropping onto the queue appends files without interrupting playback. Removing or clearing items leaves the source files untouched.

Local UTF-8 M3U/M3U8 lists support relative paths, drive paths, stream URLs and EXTINF labels. Local HLS manifests are passed intact to LibVLC. Individual imports are limited to 10,000 items and playlists up to 8 MiB. Folder import includes the selected folder's media files only. Use a mapped drive for network files. Use trusted playlists, as they can contain remote sources. Saved playlists preserve full stream addresses, including credentials or access tokens. Keep them private.

Local resume positions are stored in SQLite in `%LOCALAPPDATA%\CloudCoreSoft\CC Player\history.db`. Only local media of at least 20 seconds is resumed. Finishing a file or stopping in its last five seconds clears its saved position. Right-click the player and choose **Clear resume history** to remove saved positions. The local queue, volume and equalizer are remembered by default. Change session and history preferences in Settings.

## Controls

| Input | Action |
| --- | --- |
| Space / S | Play or pause / stop |
| Left / Right | Seek ten seconds |
| Up / Down / M | Volume / mute |
| Mouse wheel over playback area | Unmute and change volume by the configured step (default 5%). Scrolling a playlist leaves volume unchanged. |
| Page Up / Page Down | Previous / next |
| Enter | Toggle full screen during playing or paused video. In a focused playlist, play the selected item. |
| F or F11 / Esc | Toggle full screen / restore the previous window |
| Click video | Play / pause |
| Drag across video | Seek backward or forward on release |
| Ctrl + wheel / Shift + wheel | Video zoom / brightness |
| Ctrl + G | Go to a time |
| Double-click video / Full screen button | Toggle full screen on the current monitor. With edge seeking on, double-click the center. |
| Title-bar Maximize | Enter full screen during video playback. When idle, use normal Windows maximize. |
| Ctrl+O / Ctrl+U | Files / network stream |
| Ctrl+T / Ctrl+S | Load subtitles / save a frame |
| Ctrl+L | Toggle playlist |
| Ctrl+, | Open Settings |
| Music notes / CC | Audio tracks, equalizer / subtitle tracks |
| About | Publisher, website and shortcuts |

### Watch video in full screen

While a video plays, press `Enter`, `F` or `F11`, double-click the picture, or click **Full screen** in the playback controls. The title-bar **Maximize** button also enters full screen during video playback. The player fills the current monitor, including the taskbar area. The video keeps its aspect ratio, so some files may have black bars.

Press `Esc` or toggle full screen again to return to the previous window size and state. When the player is idle, **Maximize** uses the standard Windows desktop work area.

## Uninstall

Close the player, then use **Windows Settings → Apps → Apps & features → Cloud Core Media Player → Uninstall**. Use the same Windows account that installed the player. Uninstall restores each previous fallback only when that account's saved mapping is accessible and the current file class still points to CC Player. It preserves changes made to another app in the meantime. Select another player in **Default apps** if needed.

Uninstall leaves the shared Microsoft runtime and personal media in place. To reset local settings and resume history, close the player and back up its profile at `%LOCALAPPDATA%\CloudCoreSoft\CC Player` before renaming the profile directory. Portable mode uses the `Profile` subdirectory of the extracted ZIP.

## Build and verification

Run PowerShell 7 on an interactive Windows desktop with the .NET 10 SDK. The project also supports the repository's local .sdk toolchain. NuGet supplies the x64 engine, SQLite and WiX 6.0.2 build tools.

```powershell
.\Build.ps1 -PreviewOnly
.\Build.ps1
```

The first command builds the player, runs smoke tests and renders the home and About views. The second also builds the installer and checks the staged files, shortcuts and metadata. Add `-Samples` with an array of additional audio/video fixture paths for optional decoding tests. For cached dependencies, use `-OfflineFeed` with a local NuGet package directory. Build outputs go under the repository's artifacts folder. Use `-SkipIceValidation` only for local installer development when Windows Installer is unavailable. A release must pass the default validation path.

Set `CC_PLAYER_PREVIEWS` to a writable output directory before the build to save the smoke test renders of the skins and Settings pages. Verify that **About** shows **Publisher: CloudCoreSoft** and links to [cloudcoresoft.com](https://cloudcoresoft.com/). Confirm the application, MSI and setup company metadata match.

Both builds run the single-window test against the published executable. To repeat it, run `.\Packaging\Test-SingleInstance.ps1 -AppPath .\CloudCoreMediaPlayer.exe` with the path to that build. The test uses silent files and its own session, leaving the user's playlist and settings alone.

### Optional Windows signing

Set `CC_PLAYER_SIGNING_THUMBPRINT` to the thumbprint of a trusted CloudCoreSoft code-signing certificate in the current user’s Personal store. Make the Windows SDK `signtool.exe` available on PATH before running Build.ps1. The build signs the executable, MSI, detached Burn engine and final bundle with SHA-256 and checks each signature. Use `./Build.ps1 -RequireAuthenticode` for a build that must have a Windows signature. Without that flag and variable, the artifacts are unsigned on Windows. The signing path needs verification with a real certificate.

### Windows 10 and 11 x64 release checks

Run each command on separate, fresh Windows 10 and Windows 11 x64 guests or restore the corresponding snapshot first. Use a guest without the runtime for the first command and a compatible runtime for the other two. Use x64 PowerShell, a fresh results directory per run and the actual path to the same candidate installer. Check the runtime download, verification and installation order in the first log and the skipped download in the second.

```powershell
.\Packaging\Test-Setup.ps1 -SetupPath .\Setup.exe -RuntimeScenario Missing -ResultsDirectory .\results-missing -DisposableGuest
.\Packaging\Test-Setup.ps1 -SetupPath .\Setup.exe -RuntimeScenario Installed -ResultsDirectory .\results-installed -DisposableGuest
.\Packaging\Test-Setup.ps1 -SetupPath .\Setup.exe -RuntimeScenario Installed -ResultsDirectory .\results-opt-out -DisposableGuest -SkipAssociations
```

The script checks per-user mappings, registered handlers and protected choices, captures the installed About view and uninstalls the app to check cleanup. Compare the effective Explorer handlers in `shell-handlers.csv` before and after installation. The number of registered formats can exceed the number Windows actually opens with CC Player. It uses `..\Library\MediaFormats.txt` relative to the script. If you copy the script to a guest without the source tree, copy the same format manifest and pass its path with `-ManifestPath`. Save the logs, About image and verdict from each run.

Use separate disposable snapshots for these checks.

1. Record protected Windows choices and per-user file classes, including some extensions with no prior mapping. Install as the signed-in user with the default checkbox checked. Verify the 71 audio and video fallback mappings, unchanged playlist classes and intact protected choices. Confirm **Launch CC Player** opens the player and leaves Windows Settings closed.
2. In the 64-bit registry view, the value **Cloud Core Media Player** under `HKLM\SOFTWARE\RegisteredApplications` must point to `SOFTWARE\CloudCoreSoft\Cloud Core Media Player\Capabilities`. Check the 73 extension mappings under `HKLM\SOFTWARE\CloudCoreSoft\Cloud Core Media Player\Capabilities\FileAssociations` against the manifest. The handlers are `CloudCoreMediaPlayer.Audio`, `CloudCoreMediaPlayer.Video` and `CloudCoreMediaPlayer.Playlist`.
3. Choose a test audio file, video and playlist in Windows Default apps. Double-click each in Explorer, including files with spaces and Unicode names. Confirm the correct content plays. Launch from the Start menu too.
4. Play audio and then open a video in the same window. Check the active mode in **Settings → Skins**, preview every skin and test **Cancel**. Choose different skins for the two modes and click **Save skins**. Verify that playback continues and each file type uses the expected skin. Close and reopen the player and check the empty window and both saved choices.
5. On a disposable profile, simulate a write failure for the preferences file. Confirm the dialog explains the failure and retains the selections. Restore write access and retry **Save skins** in the same dialog. Restart and confirm the choices persist.
6. Switch tracks and check resizing, progress and full screen. Try the Winamp Classic preamp, 10 equalizer sliders and playlist rows. Test PowerMP3 seeking, volume, ratings and soft keys. Check LCG Jukebox playback and playlist controls. Switch between MP3 tracks with and without cover art and check that both use the audio skin. Verify `Ctrl+,` and the right-click **About** menu in each layout.
7. Scroll over the playback area in both directions and check five-point volume changes. Verify playlist scrolling leaves volume alone. Press Enter twice on playing and paused video to enter full screen and restore the original window. In a focused playlist, confirm Enter plays the selected entry.
8. Check that setup installs the deployment XML without applying it. For a managed pilot, validate the reviewed policy at sign-in and confirm unrelated defaults are intact. Remove the pilot policy changes before the uninstall test.
9. Change one fallback to a different app, then uninstall as the original user. Verify the later change survives, the other accessible mappings return to their prior values or absence, and protected choices stay intact. Check removal of the Start menu shortcut, application files, registered application value, capabilities, app-specific file handlers and Open With entries. Confirm unrelated registrations, the shared runtime and test media remain intact.
10. Repeat installation with the checkbox cleared and separately with `/quiet /norestart CCASSOCIATE=0`. Verify all 73 registrations remain available and no per-user fallback mappings change. Verify that installation under SYSTEM or alternate administrator credentials skips the per-user changes.

### Full-screen checks

1. With the taskbar visible and auto-hide disabled, play a video and test `Enter`, `F`, `F11`, a double-click on the picture, the **Full screen** playback button and the title-bar **Maximize** button where available. Confirm the active player covers the entire monitor, including the taskbar area. Repeat with auto-hide enabled.
2. Start from a resized window, then from an already maximized window. Exit with `Esc` and repeat with a second toggle. Check the previous size, position, window state and playlist visibility. Stop playback and confirm that idle **Maximize** respects the desktop work area.
3. Use `Alt+Tab` to switch to another application and back. Check that the other app is usable, CC Player regains full coverage when active, and the taskbar behaves normally after exit.
4. Move the player between monitors with different resolutions and scaling, for example 100% and 150%. Enter and exit full screen on each display. Include a secondary display to the left of the primary display. Check all four edges for gaps or spillover, verify that the other monitor remains usable and check that the restored window and controls retain their expected size.

### Single-window checks

1. Start a song in CC Player, minimize it and double-click an associated video in Explorer. Verify the same window returns, the song stops and the video plays. Press `Ctrl+L` and check that both entries remain in order.
2. Pass two quoted file paths to `CloudCoreMediaPlayer.exe` in one command. Include spaces and Unicode characters. Confirm both entries are appended once and playback starts with the first new file.
3. Launch the Start menu shortcut during playback. Verify the player comes forward without restarting playback or adding a queue entry. Launch with `--skins` and confirm Settings belongs to that player.
4. Close the player, then launch two files in quick succession during startup. Verify only one player window appears and both files reach it. Close the window and open another file to check that a fresh player starts.
5. Repeat under a separate Windows account or session. Verify that each session controls its own player and playlist.

### Empty window and upgrade checks

1. In 1.2.2, save a custom audio skin followed by a video skin so the older profile starts on video. Close all windows, upgrade with the 5.0.0 installer and launch without a file. Confirm the custom audio skin appears and both saved skins remain selected.
2. On a fresh profile, select PowerMP3 followed by WMP 9 Classic. Verify **When empty** defaults to **Audio player**. Save and restart without a file. Repeat on another fresh profile in reverse order. Confirm both start with PowerMP3.
3. Explicitly choose **When empty → Video player**, save and restart. Confirm the empty window uses the video skin. Play music, open a video and stop playback. Check the audio skin, video skin and saved empty layout in sequence.
4. Preview a different empty layout and choose **Cancel**. Restart and check that the previous layout remains. Repeat the explicit choice and restart checks with **CC Modern** in one row and a distinct skin in the other.

### Publishing updates

Use a new three-part numeric version for every installer, including previews. Both Windows Installer and the updater compare the major, minor and patch numbers. A different tag suffix alone cannot upgrade an installed build. Update `Directory.Build.props` and `app.manifest` together and set `IncludePreviewUpdates` to `false` for stable builds.

Publish to [GitHub Releases](https://github.com/swaponmahmud/cloudcore-media-player/releases) using tags such as `cloud-core-media-player-v5.0.0-preview.1` or `cloud-core-media-player-v5.0.0`. Attach the verified **Setup.exe** and its **Setup.exe.sha256** checksum. The updater checks up to 100 recent releases and requires the GitHub asset's own SHA-256 digest. It does not rely on the text in the release notes.

After a Release build, the following optional checks exercise the About dialog against a local bundle and download the newest public release for verification. Neither starts Setup. Replace the paths and expected version to match the release being tested.

```powershell
$smoke = ".\Smoke\bin\Release\net10.0-windows\win-x64\Smoke.dll"
dotnet $smoke --verify-update-file "C:\path\to\Setup.exe"
dotnet $smoke --verify-update-feed 5.0.0
```

Review the third-party notices and complete all Windows installation checks before a stable release.

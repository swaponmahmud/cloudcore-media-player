# Cloud Core Media Player 5.0.0 Preview 1

**Windows x64 · Pre-release · Publisher: CloudCoreSoft**

[Download Setup.exe](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/Setup.exe) · [Portable ZIP](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/CCPlayer-5.0.0-win-x64-portable.zip) · [Setup checksum](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/Setup.exe.sha256)

### Advanced video

- Drag left or right on a video to seek. Release to jump without changing the paused state.
- Zoom with Ctrl + wheel. Choose a crop ratio, fill the player, trim individual edges or detect black bars in a local video.
- Prioritize 4K and 8K playback by suspending extra timeline thumbnail decoding until you pause.
- Mark clip boundaries while watching a local file and export the selected interval using FFmpeg.
- Play up to four local videos together. Press 1–4 to choose which one you hear.

### Advanced audio

- Adjust virtual stereo surround, try 8D headphone orbit and reduce centered vocals for karaoke under **Tools → Music tools → Pro audio**. Check **Enable processing** and select **Save & apply**.
- Use local artwork or opt into automatic album covers. Online lookup sends artist and title to MusicBrainz and uses Cover Art Archive for images. Private mode blocks online lookup.
- Share custom 10-band and 31-band EQ presets as `.cceq` files. Import them in the editor with the matching band count.

### Install or update

Save your playlist, close the player and run **Setup.exe**. Setup checks for the x64 .NET 10 Desktop Runtime and installs it from Microsoft if missing. For an in-app upgrade from 4.0.0, open **About CC Player**, select **Include pre-releases**, then **Check for updates → Download update → Install update**. Use Component Manager for optional FFmpeg clip export.

For portable use, install the runtime separately and extract the ZIP to a writable folder. Keep the marker file beside the executable and preserve the **Profile** folder when upgrading.

### Verify this build

GitHub Actions signs the build provenance for Setup.exe, the portable ZIP and the checksum file. The Windows executables have no Authenticode signature. Verify the files against the CloudCoreSoft project with [GitHub CLI](https://cli.github.com/manual/gh_attestation_verify). The [Sigstore bundle](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v5.0.0-preview.1/CCPlayer-5.0.0.sigstore.json) contains the signed attestation.

```powershell
gh attestation verify Setup.exe --repo swaponmahmud/cloudcore-media-player --signer-workflow swaponmahmud/cloudcore-media-player/.github/workflows/cc-player-500-preview.yml --source-ref refs/heads/main --deny-self-hosted-runners
gh attestation verify CCPlayer-5.0.0-win-x64-portable.zip --repo swaponmahmud/cloudcore-media-player --bundle CCPlayer-5.0.0.sigstore.json --deny-self-hosted-runners
```

### Preview limitations

Windows 11 and clean-machine installation checks with and without the runtime are pending. Short 4K and 8K test files do not establish performance for every bitrate or device. The four videos have independent clocks. Clip export requires a seekable local video. Virtual surround is a stereo effect without Dolby certification. Vocal reduction can affect instruments. Album-cover matches depend on provider availability and may show a different edition.

See [Features](Features.md) for playback controls and setup details.

# Cloud Core Media Player 4.0.0 Preview 1

**Windows x64 · Pre-release · Publisher: CloudCoreSoft**

[Download Setup.exe](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v4.0.0-preview.1/Setup.exe) · [Portable ZIP](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v4.0.0-preview.1/CCPlayer-4.0.0-win-x64-portable.zip) · [Setup checksum](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v4.0.0-preview.1/Setup.exe.sha256)

### New in 4.0.0

- **Playback controls** — Click to pause or resume a video. Double-click for fullscreen. Enable ten-second skips at the edges, set the volume step or add neighboring videos in folder order. Use Ctrl + wheel for zoom, Shift + wheel for brightness and Ctrl + G to jump to a time.
- **Pro audio** — Adjust 31 independent bands, bass, treble, preamp, stereo balance, night compression and dialogue clarity. Select an audio device connected to Windows, including Bluetooth. Optional LRCLIB lookup downloads synchronized lyrics using song metadata.
- **Appearance** — Modern Glass Pro, Black & Gold Premium, WMP 10 and Sony Walkman Classic. The designer saves a custom photo, opacity, colors, title size and layout.
- **Components** — Install, update or remove FFmpeg, Whisper CLI, the multilingual Tiny model, RNNoise and Real-ESRGAN. Check progress or cancel. Component updates are opt-in.
- **Media Center** — Browse AmaderFTP covers and categories, search movies, open Live TV and detect configured services. Scan a local QR code to pair the phone remote.

### Install or update

Close CC Player and run Setup.exe. Setup checks Microsoft .NET Desktop Runtime 10 x64 and downloads the verified prerequisite when needed. From 3.0.1 or another recent version, open **About → Include pre-releases → Check for updates → Download update → Install update**. For portable use, extract the ZIP to a writable folder, preserve the Profile folder and install the runtime separately.

### Verify this build

GitHub Actions signs the build provenance for Setup.exe, the portable ZIP and the checksum file. The Windows executables have no Authenticode signature. Verify the files against the CloudCoreSoft project with [GitHub CLI](https://cli.github.com/manual/gh_attestation_verify). The [Sigstore bundle](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v4.0.0-preview.1/CCPlayer-4.0.0.sigstore.json) contains the signed attestation.

```powershell
gh attestation verify Setup.exe --repo swaponmahmud/cloudcore-media-player --signer-workflow swaponmahmud/cloudcore-media-player/.github/workflows/cc-player-400-preview.yml --source-ref refs/heads/main --deny-self-hosted-runners
gh attestation verify CCPlayer-4.0.0-win-x64-portable.zip --repo swaponmahmud/cloudcore-media-player --bundle CCPlayer-4.0.0.sigstore.json --deny-self-hosted-runners
```

### Preview limitations

Windows 11 and clean Windows installations with and without the runtime still need testing. Live AmaderFTP access depends on the ISP. Tests used simulated server replies and a QR reference matrix. A live ISP session, physical phone pairing, Bluetooth listening and GPU upscaling still need device checks. Optional downloads require internet access. Real-ESRGAN requires Vulkan.

See [Features](Features.md), [Appearance](Look.md), [Network](Network.md) and [Component Manager](Components.md).

# Cloud Core Media Player 3.0.1 Preview 1

**Windows x64 · Pre-release · Publisher: CloudCoreSoft**

[Download Setup.exe](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v3.0.1-preview.1/Setup.exe) · [Portable ZIP](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v3.0.1-preview.1/CCPlayer-3.0.1-win-x64-portable.zip) · [Setup checksum](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v3.0.1-preview.1/Setup.exe.sha256)

## Mouse seeking fix

Click anywhere on the playback timeline in Modern Glass or a custom color theme to jump forward or backward. Drag to choose a position and release to seek. If playback is paused, it stays paused. The fix covers seekable audio and video. Live streams without a seekable buffer still cannot jump to an arbitrary time.

The previous WPF slider could move visually while the player missed the click and continued from the old position. The player now receives the track press even when the slider has already handled it. An interrupted drag or a file change cancels the pending seek. Rapid preview cancellation during mouse capture now keeps thumbnail updates on the UI thread to prevent a crash.

## Install or update

From CC Player 3.0.0, open **About → Include pre-releases → Check for updates → Download update → Install update**. Or close the player and run **Setup.exe**. The installer checks for Microsoft .NET Desktop Runtime 10 x64 and downloads the verified prerequisite if needed. For portable use, extract the ZIP to a writable folder and keep your Profile folder. Portable mode requires the runtime to be installed.

Setup is unsigned. Windows 11, clean installation with and without the runtime, and a complete installed upgrade still need manual verification.

---

# Cloud Core Media Player 3.0.0 Preview 1

**Windows x64 · Pre-release · Publisher: CloudCoreSoft**

[Download Setup.exe](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v3.0.0-preview.1/Setup.exe) · [Portable ZIP](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v3.0.0-preview.1/CCPlayer-3.0.0-win-x64-portable.zip) · [Setup checksum](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v3.0.0-preview.1/Setup.exe.sha256)

## What's new in 3.0.0

- **Video** — Continue watching with thumbnails, per-folder intro and outro skips, gallery, 360° viewpoint controls and Ctrl+Shift+H to pause and minimize.
- **Music** — Live sound effects and normalization, smarter mixes, cover art search, duplicate detection and ID3 tag editing on a new copy.
- **[Media studio](https://github.com/swaponmahmud/cloudcore-media-player/blob/cloud-core-media-player-v3.0.0-preview.1/Studio.md)** — Trim and convert audio or video, extract MP3, attempt damaged video recovery and preview effects. Optional AI tools support 2× upscaling, noise reduction, voice enhancement, subtitle alignment, transcript summaries and song identification.
- **[TV and devices](https://github.com/swaponmahmud/cloudcore-media-player/blob/cloud-core-media-player-v3.0.0-preview.1/Network.md)** — Xtream live TV, 4/9/16 tiles, replay buffer, session recording schedules, backup streams, quality statistics, network file access, phone remote, single-file UPnP sharing and Chromecast.
- **[Appearance](https://github.com/swaponmahmud/cloudcore-media-player/blob/cloud-core-media-player-v3.0.0-preview.1/Look.md)** — Modern Glass, light and dark themes, wallpaper, transparency, music visualizer, GitHub palettes, classic Winamp .wsz imports and on-screen volume and seek controls.
- **[System and privacy](https://github.com/swaponmahmud/cloudcore-media-player/blob/cloud-core-media-player-v3.0.0-preview.1/Features.md)** — GPU decoder preferences, reduced memory mode, crash recovery, optional Explorer thumbnail mappings, private playback, a PIN-protected media index, background update downloads and guided rollback.

## Install or update

Back up your profile and close CC Player before running **Setup.exe**. From 1.2.6 and newer, open **About → Include pre-releases → Check for updates → Download update → Install update**. If the earlier updater times out, use the direct setup link above. Setup can download and verify Microsoft .NET 10 Desktop Runtime x64. The portable ZIP requires an existing runtime and a writable folder.

## Preview limits

- This build is unsigned. Testing on Windows 11, clean PCs with and without the runtime, and a full installed upgrade remains pending.
- Studio needs a separately configured FFmpeg executable. Some AI functions also need local models, a compatible GPU, a local service or an AudD account. Album searches and song recognition send data to external services on request.
- Live providers, physical receivers and all external AI integrations have not been verified end to end. Use network sharing only on a trusted LAN. Keep the player open for scheduled recordings. A protected library encrypts its index only. The original media stays accessible through Windows.

---

# Cloud Core Media Player 2.0.1 Preview 1

**Windows x64 · Pre-release · Publisher: CloudCoreSoft**

[Download Setup.exe](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v2.0.1-preview.1/Setup.exe) · [Portable ZIP](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v2.0.1-preview.1/CCPlayer-2.0.1-win-x64-portable.zip) · [Setup checksum](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v2.0.1-preview.1/Setup.exe.sha256)

## Changes in 2.0.1

- About shows the player name, publisher and version. The playback engine, bundled libraries and third-party notices are unchanged.
- Slow downloads can continue while data arrives. The updater retries interrupted transfers up to twice, requests the remaining bytes when possible and starts over if the server returns a complete file.
- A new **Download in browser** link appears when an update is found. Automatic installer downloads still require a matching SHA-256 checksum, size, product, version and publisher metadata. Setup only launches when you choose **Install update**.

## Install or update

If an older player times out, download **Setup.exe** directly from this release. Save your playlist, close CC Player and run the installer once. Otherwise open **About → Include pre-releases → Check for updates → Download update → Install update**. The improved downloader is part of 2.0.1 and takes effect after upgrading. Setup checks for .NET 10 Desktop Runtime x64 and can download and verify the Microsoft installer if needed.

For portable use, extract the complete ZIP into a writable directory and keep your existing Profile folder. Portable use requires .NET 10 Desktop Runtime x64 already installed.

Setup is unsigned. Windows 11, clean machines with and without the runtime, and the full installed upgrade still need manual testing. An unavailable GitHub service or a network block may prevent downloads.

# Cloud Core Media Player 2.0.0 Preview 1

**Windows x64 · Pre-release · Publisher: CloudCoreSoft**

[Download Setup.exe](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v2.0.0-preview.1/Setup.exe) · [Portable ZIP](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v2.0.0-preview.1/CCPlayer-2.0.0-win-x64-portable.zip) · [Setup checksum](https://github.com/swaponmahmud/cloudcore-media-player/releases/download/cloud-core-media-player-v2.0.0-preview.1/Setup.exe.sha256)

## Install or upgrade

In 1.2.6, open **About**, enable **Include pre-releases** and click **Check for updates**. Choose **Download update** and then **Install update**. For a new installation or an older player, close CC Player and run **Setup.exe**. Review the association option and follow the prompts. Setup checks the x64 .NET 10 Desktop Runtime and can download and verify the Microsoft installer when needed. Existing protected Windows default choices can still require your confirmation.

For portable use, extract the entire ZIP to a writable folder and run **CloudCoreMediaPlayer.exe**. This build needs the .NET 10 Desktop Runtime x64 already installed. Close any other CC Player first. Replace the portable files with future ZIPs and keep your Profile folder.

## Changes in 2.0.0

- Video adds natural next-file order, seek thumbnails, picture in picture, zoom, rotation, picture controls, A–B loops, frame stepping, bookmarks, always on top and media properties.
- Music adds a local library, equalizer presets, bass and volume boost, synchronized LRC lyrics, spectrum, preloading, crossfade, sleep timer and mini player.
- Live TV includes M3U and JSON channel lists, guide data from XMLTV, favourites, reconnect and recording. Bring your own authorized feeds.
- Load two timed subtitle tracks, set font and language, search online, transcribe locally and translate to Bengali. Optional services require configuration.
- Choose five more video and four more audio layouts or edit and share a custom color theme. Preferences include Bengali controls, shortcuts, tray mode, local history, queue restore and optional daily update alerts.

## Preview limits

Setup is unsigned. Windows 11, clean installations with and without the runtime and installed-version upgrades still need manual testing. Service availability and gapless timing vary. Local transcription requires external FFmpeg, whisper.cpp and a multilingual model. Translation needs a Bengali-capable LibreTranslate endpoint. Search needs an OpenSubtitles API key or a configured subtitle index. Some dialogs and skin labels remain in English. See the [feature guide](https://github.com/swaponmahmud/cloudcore-media-player/blob/cloud-core-media-player-v2.0.0-preview.1/Features.md) for steps and limitations.

# Cloud Core Media Player 1.2.6 Preview 1

**Windows x64** · Publisher: CloudCoreSoft

CC Player now checks GitHub for updates from **About CC Player**. Choose whether to include pre-releases, check for a newer version and download the installer with progress and cancellation. CC Player checks the GitHub SHA-256 digest, file size, product, publisher metadata and installer version before offering **Install update**.

For 1.2.5 and older, save your playlist, close the player and run the new **Setup.exe** manually once. From 1.2.6 onward, use **Check for updates** in About. Installing closes the player and opens the normal Windows setup flow. The installer is unsigned. Windows 11 and clean installs with and without .NET Desktop Runtime 10 still need verification.

# Cloud Core Media Player 1.2.5

**Windows 10 x64 development build** · Publisher: CloudCoreSoft

## Full-screen video on the current monitor

The 1.2.5 setup successfully upgraded a Windows 10 Pro 22H2 x64 installation with .NET Desktop Runtime 10.0.15 already present. The installed player launched. Clean installations with and without the runtime, Windows 11 checks and Windows Installer ICE validation are outstanding. This development build is intended for testing.

Full-screen playback now covers the current monitor, including the Windows taskbar area. Press `Enter`, `F` or `F11`, double-click the picture, or click **Full screen** in the playback controls. The title-bar **Maximize** button also enters full screen during video playback. When the player is idle, **Maximize** uses the normal desktop work area.

Press `Esc` or toggle full screen again to restore the previous window size and state.

To upgrade, save your playlists, close all CC Player windows including preview copies, and run the 1.2.5 development **Setup.exe**. The [full-screen checklist](README.md#full-screen-checks) covers taskbar visibility, switching apps with `Alt+Tab`, multiple monitors and mixed display scaling.

## Single-window playback introduced in 1.2.4

Double-clicking another file associated with CC Player in Explorer now starts it in the same player window. CC Player restores a minimized window and keeps your earlier playlist entries. When one launch passes several files, the player appends them and starts the first new playable item.

Launching CC Player without a file brings the existing window forward and preserves playback. The `--skins` shortcut opens Settings in the same player. Each signed-in user and Windows session has its own player.

Versions before 1.2.4 cannot receive these file requests. See the [single-window checks](README.md#single-window-checks).

## Empty window behavior introduced in 1.2.3

In **Settings → Skins**, selecting an audio skin now sets **When empty** to **Audio player** by default. Choosing a video skin afterward in the same dialog keeps the empty window on audio. Select the two skins in either order. To override the default, choose **Audio player** or **Video player** under **When empty**, then click **Save skins**. This also works with **CC Modern**.

The setting controls the window shown at startup without a file and after playback stops. Active music and video still use their respective skins. **Cancel** discards the preview. Saved choices survive a restart.

Older profiles with a custom audio skin use it for the empty window until you choose otherwise. See the [upgrade and restart checks](README.md#empty-window-and-upgrade-checks).

## Installation and file associations introduced in 1.2.2

Setup shows **Associate audio and video files with CC Player** before installation. The box starts checked. Leave it checked to set standard per-user Win32 fallback mappings for 32 audio and 39 video extensions. Clear it or pass `CCASSOCIATE=0` with `/quiet` to skip those changes. **Launch CC Player** opens the player directly. Setup leaves Windows Settings closed.

The fallback applies only to the matching signed-in interactive account. Setup skips these changes under SYSTEM or alternate administrator credentials. Windows-protected choices still take precedence, and Windows may ask which app to use. The two playlist types retain their existing associations.

Uninstall restores the original user's previous mapping only when it can read the saved value and the current class still points to CC Player. Later changes to other apps stay in place.

## Playback controls

- Turn the mouse wheel over the playback area to adjust volume by five percentage points per notch and unmute. The playlist retains its own scrolling.
- Press **Enter** while a video is playing or paused to switch between full screen and the previous window. With the playlist focused, **Enter** plays the selected item.

## Skin preferences introduced in 1.2.1

Open **Settings → Skins** with `Ctrl+,`. The dialog identifies the active mode. Choose a video skin and an audio skin, then click **Save skins**. CC Player saves and verifies the choices before the dialog closes. A failed save leaves your selections visible so you can correct the issue and retry immediately. **Cancel** discards the preview.

The player checks the shared user profile once a second. Both selections and the idle screen persist after restart.

Audio-only files keep the selected audio skin when a cover image would otherwise trigger the video layout.

## Six layouts introduced in 1.2.0

CC Player follows the media type during playback and sizes the window for the active layout. Drag the window edges to enlarge small controls.

- **WMP 9 Classic**, **PowerDVD 11** and **DivX Classic** each have their own title bar, video frame and playback controls.
- **Winamp Classic** stacks the player, a working 10-band equalizer with preamp and an interactive playlist.
- **PowerMP3** uses a portrait screen with seek and volume controls, playlist and equalizer keys, and session-only star ratings. It replaces Ultra MP3 and keeps the saved ID `ultra`.
- **LCG Jukebox** brings back the compact phone layout with track information, round buttons and menu keys.

Use **PL** where available or `Ctrl+L` to open the regular playlist. Right-click the player for **Settings** and **About**. Audio displays show sample rate and bitrate when available. Spectrum bars are decorative.

CC Modern remains available for either mode. Skin choices persist in `%LOCALAPPDATA%\CloudCoreSoft\CC Player\skins.json`. CloudCoreSoft created the six retro layouts in WPF. Their names refer to design inspirations and imply no vendor endorsement. Switching skins leaves LibVLC playback capabilities unchanged.

## Windows registration and managed deployment

CC Player remains available in Windows **Default apps** and **Open with** for 32 audio, 39 video and 2 playlist extensions. Open **Settings → File associations** in the player to see the current count and check marks or to return to Windows Settings.

Managed deployments can use the optional `Deployment\CCPlayer-DefaultAssociations.xml` template in the installation folder. Setup leaves it inactive. Administrators can merge selected entries into their existing associations configuration to preserve unrelated defaults. Windows applies the reviewed mappings at sign-in only when the administrator deploys the Group Policy.

Close the player before upgrading. See the [installation and verification guide](README.md) for runtime requirements, association checks and uninstall steps.

## Verification status

This local build is for testing. Public release is pending full Windows Installer ICE validation and clean Windows 10 x64 installation checks with the runtime present and missing. Check both states of the association checkbox, unattended installation, protected defaults, account boundaries, Explorer file opening and restoration on uninstall. Test repeated and simultaneous launches, minimized window restoration, volume and full-screen controls, retrying skin saves, persistence after restart and audio skin selection for files containing cover art.

## 1.0.0 development build

The first Windows x64 build of Cloud Core Media Player includes video and music playback, hardware decoding, track switching, external subtitles, timing offsets, playback speed, a 10-band equalizer, bass boost, snapshots and full screen. It can import folders and local M3U/M3U8 files, open stream URLs, shuffle and repeat a queue, and resume local media.

Windows 10 Pro 22H2 development checks covered generated AVI and WAV samples, H.264 and HEVC MP4s, MP3, FLAC, local HLS with AAC audio, SRT loading, playback position, pause, seeking, snapshots, equalization and automatic queue advance. The tests use silent samples. Physical audio output, external live streams, DRM-protected material, high-resolution and surround audio combinations have not been certified. Actual decoding depends on the media, drivers and hardware.

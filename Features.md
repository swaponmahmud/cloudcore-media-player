# CC Player 5.0.0 feature guide

Use **Tools** in Modern Glass Pro or right-click in any player layout. Video-specific options appear after a file opens. Press **Ctrl+,** to reach Settings from a classic skin.

## Advanced video

- **Drag to seek.** Drag left or right across the video and release at the displayed time. A paused video stays paused. Turn this off under **Tools → Playback controls**. With 360° mouse pan active, dragging moves the view instead.
- **Zoom and crop.** Use **Ctrl + wheel** for zoom. Under **Tools → Video tools → Crop & remove black bars**, choose **Fill player**, a ratio or **Manual** to trim each edge. **Detect bars** samples an unrotated, seekable local video. Dark scenes and changing borders can affect detection. Use **Original** to restore the full picture. Cropping resets zoom and aspect ratio and leaves the file untouched.
- **4K and 8K.** With **Prioritize 4K / 8K playback** on, the timeline shows times during UHD playback and reserves thumbnail decoding for pauses. Decoder settings remain under **Tools → System & privacy**. Performance depends on your GPU, CPU, codec, bitrate and frame rate.
- **[Cut a clip](Studio.md).** Mark the start and end during local playback, adjust both times in **Cut & export clip**, then export to a new file. Install FFmpeg through Component Manager or select your own copy.
- **[Four local videos](MultiVideo.md).** Choose **Four local videos** to open up to four files. Control playback separately or as a group. Press **1–4** to choose a single audio source. The main window stays paused when you close the grid.

![Video framing with automatic and manual crop controls](docs/crop.png)

## Advanced audio

Under **Tools → Music tools → Pro audio · EQ, surround & 8D**, check **Enable processing**, choose the effect, then **Save & apply**.

- **Surround** widens the stereo image with delayed reflections. This is a virtual stereo effect. It does not implement Dolby decoding or discrete multi-speaker output.
- **8D headphone orbit** moves sound around the listener. Adjust the time for one orbit from 4 to 30 seconds. Try headphones first at a low volume.
- **Vocal cut** reduces centered voices for karaoke. The effect can also reduce centered instruments and leave off-center vocals audible.
- **Share an EQ preset.** Export a `.cceq` file and import it in the matching 10-band or 31-band editor. Review imported values before saving. The file excludes output device identifiers and media paths.
- **[Automatic album covers](CoverArt.md).** Local images and supported embedded artwork work offline. Enable missing-cover lookup under **Music tools → Automatic album covers** to use MusicBrainz and Cover Art Archive. Online matching is off by default and unavailable in private mode.

![Pro audio controls for equalization, surrounding sound, headphone orbit and vocal reduction](docs/sound.png)

## Playback controls

### Mouse and keyboard

Open **Tools → Playback controls**. A single click on the video pauses or resumes after Windows' double-click interval. Disable it if you prefer the space bar. Double-click anywhere for fullscreen. With edge seeking enabled, the left and right thirds move by ten seconds in seekable video and the middle third toggles fullscreen. In 360° pan mode, drag to look around.

The wheel changes volume by 1–25 percentage points per notch (default 5). Use **Ctrl + wheel** to zoom and **Shift + wheel** to adjust brightness. Volume, position and brightness appear over video. Choose **Tools → Go to time** or **Ctrl+G** and enter seconds, minutes and seconds or hours, minutes and seconds. For example, **1:23:45** jumps to one hour, 23 minutes and 45 seconds. Paused playback stays paused.

Turn on **Queue videos from the same folder** to add up to 10,000 videos on a single-file open. Existing entries stay in place. New videos use natural filename order, and the clicked file starts playing. This option skips subfolders, playlist imports, multiple selections and private sessions. The older **Next video** setting still controls the end of a single-file queue when automatic folder import is off.

### Music and sound

Under **Tools → Music tools → Pro audio · EQ, surround & 8D**, adjust the 20 Hz–20 kHz bands, bass, treble, preamp and left/right balance. Select night compression for loud peaks or dialogue enhancement for speech. Choose **Save & apply**. The ten-band controls on legacy skins remain available. Lower the preamp if boosted bands cause distortion.

Stereo processing and device selection use 48 kHz stereo PCM. Pair Bluetooth headphones or speakers in Windows before opening this panel. Switching devices or enabling processing reloads the current item. Live streams return to the live edge. Use **Reset**, then **Save & apply**, to return to Windows default playback.

Choose **Music tools → Automatic lyrics** to look up one song or enable automatic searches. CC Player prefers a same-name .lrc file beside a local song. If needed, it sends artist, title and duration to LRCLIB and caches timed matches in the local profile. An untagged file can use **Artist - Title** as its name. No audio is uploaded. Private mode prevents online lookup. Open **Lyrics & spectrum** to follow the cues.

### Media Center and components

Open **Media Center** on the welcome screen or in Tools. See [Network & devices](Network.md) for movies, TV, automatic detection and phone pairing. Use [Component Manager](Components.md) for optional downloads and [Skin designer](Look.md) to personalize layouts and photos.

### Timeline and viewing history

In Modern Glass Pro and custom color themes, click the timeline to jump to a time or drag and release to seek. This works during playback and while paused. A live stream needs a seekable buffer for this control to work.

**Continue watching** lists recent local videos with saved positions. History must be on. CC Player saves progress for videos at least 20 seconds long after two seconds of playback and clears the position near the end. Selecting a card resumes the video. **Ctrl+S** saves a PNG during playback. **Video tools → Screenshot gallery** opens the most recent 200 saved screenshots.

**Skip intro & outro** stores first and last seconds for videos in the current folder. Zero disables a skip. Short videos and active A–B loops are protected from automatic outro skipping. **360° mouse pan** lets you drag the picture in videos tagged for spherical projection. **Ctrl+Shift+H** pauses and minimizes the focused player.

See [Appearance](Look.md) for glass themes and Winamp imports, [Media studio](Studio.md) for local conversion, recovery and opt-in AI, and [Network & devices](Network.md) for TV, phone remote and receiver setup.

## System & privacy

- **GPU decoder** requests automatic selection, Direct3D 11, DXVA 2 or software decoding on the next play. Hardware support depends on the video format, driver and device. Rotation can require software decoding.
- **Low memory mode** disables hover previews, gallery frame extraction, the home visualizer and transition preloading. The queue restores without checking each file at startup. Moved files may still appear.
- **Recover interrupted playback** stores the current local file and a checkpoint about every ten seconds while history is on. After an unexpected exit, launch CC Player without a file to resume. Clean shutdown, stop and private playback remove the checkpoint.
- **Private mode** suspends app queue saving, recent items, listening counts, bookmarks, library indexing to disk and resume tracking. Turn it off to clear the private queue and restore the previous list. Private mode cannot clear Windows logs, remote service history or files you explicitly save.
- **Protected library** uses a 6–16 digit PIN. Choose a long, unique code. There is no PIN reset. Only the list of paths in `library.ccl` is encrypted. Original files, existing history and unprotected indexes remain accessible. Selecting **Play privately** opens a private queue. Exit private mode after playback to remove its entries.
- **Explorer video thumbnails** offers missing extensions to the installed Windows video thumbnail provider for the current account. Codec support varies. Existing handlers are left alone. Toggle the command again to remove the added mappings.
- **Download updates in background** opts into a daily startup check and a verified temporary download in the installed edition. Choose **Install update** to start the installer. Unused downloads are removed on close.
- **Roll back to previous version** checks the chosen GitHub channel and saves a verified older installer. Back up the profile, uninstall the newer version in Windows Apps, then run that installer. New profile fields may be lost on downgrade. This is a user-confirmed process.

## Music collection

Use **Music tools → Live sound effects** for 3D surround, stereo widening, karaoke or automatic level normalization. Changing a filter reloads playback. Live streams restart at the live edge. For a permanent processed copy use Media studio. For bass boost use **Equalizer & presets**.

With history on, favorite the current local song and choose a smart mix for frequent or less-played tracks. Up to 40 available tracks are queued. **Find duplicate songs** compares size and SHA-256 hashes in a chosen folder and its subfolders. It never deletes files. **Edit MP3 tags** writes a new copy with updated title, artist, album and genre. Unusual or damaged ID3 layouts are rejected.

**Find album art** sends the search text you enter to Apple’s album search. Select a result to download its artwork for preview, then save a JPEG as `cover.jpg` alongside the album.

## Video

- Open a single local video. With **Play the next video in the same folder** enabled, Episode 2 follows Episode 1 before Episode 10. A queued next item, shuffle or repeat can take precedence.
- Hover on the seek bar of a local video to request a preview. Thumbnails use a separate decoder and can take a moment. Network streams and playlist files skip thumbnail extraction.
- **Video tools** includes always on top, picture in picture, zoom, color controls and rotation in 90-degree steps. Rotation restarts the decoder and tries to restore the playhead. Select **Restore full player** to leave picture in picture.
- Choose **Set loop start A**, let playback advance, then choose **Set loop end B**. Clear the loop to continue normally. Looping and local bookmarks require a seekable source. Frame stepping pauses playback.
- **Media properties** shows available audio and video stream details. A stream might omit bitrate or other metadata.

## Music

Add local music in **Music tools → Music library**. The index holds up to 10,000 tracks with absolute paths. Browse by artist, album or genre. Re-scan if a drive letter or folder changes. The new music layouts look for cover or folder artwork next to the song.

Open **Equalizer & presets** to tune the bands and bass. **Allow volume up to 200%** raises the player limit. Start at a low level to avoid distortion. EQ, boost and song transitions are remembered on exit.

With a local track playing, choose **Lyrics & spectrum**. A matching file such as `Song.lrc` next to `Song.mp3` loads automatically. Use **Open LRC** to choose another one. The spectrum reads a second, muted decode of the local song. **Mini player** offers compact playback controls. **Sleep timer** stops playback after the selected interval.

**Song transitions** supports normal playback, gapless preloading and crossfades of 2, 4 or 6 seconds between consecutive local songs at normal speed. Playback can fall back to a regular transition. Buffering and decoder timing can leave small gaps.

## Subtitles

1. During playback, open **Subtitle tools → Styled subtitles** or use **Ctrl+T** with SRT or WebVTT. Select **Second subtitles** for an additional language. Replacing the primary file clears the second file. Use the subtitle menu to adjust timing.
2. Choose **Subtitle style and language** for font, color, size, vertical position and encoding. Nirmala UI and UTF-8 work for Unicode Bengali. Reopen the text file after changing encoding. Embedded and other native formats use LibVLC's renderer. Preferred track languages depend on metadata. Restart the player if track selection has not changed.
3. Export either styled track as a UTF-8 SRT including its current delay. Save generated tracks before opening another file.
4. **Find subtitles online** uses your OpenSubtitles API key and sends the search query to that service. Provider download quotas may apply. Alternatively configure a trusted JSON index under **Preferences → AI and services**. It should return an array of objects with string fields `title` and `url`. The latter must point directly to UTF-8 SRT or VTT on the same host. Search results are limited to 100 and each response to 5 MiB.
5. **Transcribe locally** requires paths to a trusted FFmpeg executable, a whisper.cpp CLI and a compatible multilingual model file. Select them under **AI and services**. This processes a local file on your computer. The tools and model are separate downloads. Performance depends on hardware and model size.
6. **Translate to Bangla** uses a configured LibreTranslate-compatible endpoint supporting Bengali as a target. An example for a local service is `http://127.0.0.1:5000/translate`. Remote services require HTTPS. Confirm before sending the primary text to the server. Translated lines appear as a second track. API keys entered for these operations are kept out of the saved preferences.

## Live TV

See the [Live TV guide](TvGuide.md) for M3U, HLS, JSON, favourites, logos, XMLTV, reconnection and recording. No channel list is included. Recording opens a second stream, which may be restricted by the provider.

## Settings and skins

**Settings → Preferences → General** controls interface language, next video, local queue, history, volume memory, tray minimization and startup checks. Choose **বাংলা** for the main controls, menus and preferences. Some messages, skin labels and specialist dialogs remain in English. In **Shortcuts**, select an action and press the new key combination. **Restore default shortcuts** resets the mappings. Double-click the tray icon to restore a minimized player.

**Settings → Skin designer** provides color, layout, typography and photo controls. Save a theme, then choose **Custom** for audio, video or both and click **Save skins**. Theme JSON includes colors and layout preferences. The photo stays local. Import and export apply to CC Player themes. The classic references are original built-in layouts. Classic Winamp archives have a separate importer under **Appearance**.

**Recent files** holds up to 100 local items. Restoring the queue selects a local item without starting playback. Stream URLs are excluded from automatic queue and recent-file storage. Manually exported playlists can still contain full URLs. Turning off history clears recent items and resume points. Bookmarks and music indexes are separate.

## Portable use

Extract **CCPlayer-5.0.0-win-x64-portable.zip** into a writable directory. Keep **CCPlayer.portable** beside **CloudCoreMediaPlayer.exe**. Close the installed player first because both editions use the same single-instance mechanism. Portable mode places the profile under **Profile** beside the executable and skips installer registration. Keep that directory private. An existing x64 .NET 10 Desktop Runtime is required.

For a portable update, close the app, extract a new portable ZIP into a fresh directory and copy your Profile directory over. About downloads the regular installer, which installs the desktop edition. GitHub startup alerts are optional and never launch setup automatically.

# Appearance in CC Player 4

Open **Tools → Appearance** on any player skin. Modern Glass Pro also has a palette button in its title bar.

## Player skins

* **Dark** and **Light** select Modern Glass Pro for both audio and video. Existing Modern Glass selections use the refreshed design. The welcome screen has shortcuts to files, streams and Media Center.
* **Black & Gold Premium** uses warm gold transport controls, a dark stage and a matching emblem. Choose it for either player in **Settings** or both in **Appearance**.
* **WMP 10** has a blue title bar, curved navigation tabs, an illuminated playback control and a full-width seek bar. **Sony Walkman Classic** is a horizontal cassette deck with moving reels, local cover art and separate physical-style controls. The previous portrait Walkman skin remains available.
* Choose **All player skins** to select different audio and video designs.
* **Choose wallpaper** copies a PNG, JPEG or BMP to your player profile. Images must be at most 40 MB and 48 megapixels. The saved PNG is resized to a maximum long side of 2,560 pixels. It appears behind the welcome screen and music view. **Remove wallpaper** deletes the profile copy and leaves the original image intact.
* **Transparent window** reduces opacity to about 84%. The Windows compositor and graphics driver determine whether native video surfaces use that opacity.
* **Audio visualizer** draws a mirrored spectrum from local music samples. It follows speed, seeking and pause. Disable it to reduce CPU load. The separate lyrics and spectrum window takes over visualization while open.
* The volume and seek indicators appear briefly over the active video, including full screen. A separate transparent overlay keeps the controls visible above native playback.

## Skin store

Select **Skin store → Included** for offline palettes or **Online • GitHub** to fetch [the public catalog](https://raw.githubusercontent.com/swaponmahmud/cloudcore-media-player/main/themes/catalog.json). An unavailable catalog leaves the bundled choices usable. Selecting a palette saves its four colors as **Custom** for audio and video. Your custom layout and local photo are preserved. Export a favorite palette through **Skin designer** before replacing it.

The store makes a request only when you choose Online. The catalog is a JSON array with at most 48 entries and 64 KiB in total. Each entry contains a display name and four RGB values. The player accepts no remote scripts, markup or image paths.

~~~json
[
  {"Name":"Lagoon","Accent":"#75EEDF","Chrome":"#122B34","Backdrop":"#072334","Glow":"#168E89"}
]
~~~

## Skin designer

1. Open **Settings → Skin designer** or **Appearance → Skin designer**. Pick a palette, select individual color swatches or enter six-digit RGB values.
2. Choose a bottom, top or compact control bar. Select left, center or right alignment and adjust the welcome title size between 24 and 48 pixels.
3. Choose a PNG, JPEG or BMP from your PC. Adjust the photo opacity or choose **Fit entire photo** to avoid cropping. The designer photo takes precedence over a general wallpaper while Custom is selected.
4. Select **Save theme**. From Settings, also select **Save skins** to keep the Custom selection. Cancelling the editor restores the last saved design.

Photos use the same input limits as wallpapers. The player saves a resized copy in its local profile. **Remove photo** and **Save theme** remove the designer copy. The original file stays untouched. JSON export includes colors, layout and display settings. It excludes the photo, its filename and the profile identifier. Older four-color JSON themes still open.

## Classic Winamp archives

Choose **Import Winamp skin (.wsz)** and select a local classic skin. The player remembers the most recent archive. If video is playing, the imported design appears the next time you play audio. **Use imported Winamp skin** reactivates it after you change skins.

The compact audio window supports previous, play, pause, stop, next, open, volume, mute, seeking, shuffle, repeat, equalizer and playlist. Use the top-left menu to reach other tools and settings. The main skin can supply classic transport and title sprites through cbuttons.bmp, posbar.bmp, volume.bmp, titlebar.bmp and shufrep.bmp. Missing optional sprites use built-in controls. The equalizer and playlist use CC Player's own windows.

Supported archives are at most 8 MiB and 256 entries. They need an uncompressed classic main.bmp of at least 275 × 116 pixels. The player reads recognized BMP sprites directly from the archive. It does not extract files or load Winamp programs, plug-ins or modern XML skins.

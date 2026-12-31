# Appearance in CC Player 3

Open **Tools → Appearance** on any player skin. Modern Glass also has a palette button in its title bar.

## Modern Glass

* **Dark** and **Light** select Modern Glass for both audio and video. The player remembers the choice. Use **All player skins** to select different audio and video designs.
* **Choose wallpaper** copies a PNG, JPEG or BMP to your player profile. Images must be at most 40 MB and 48 megapixels. The saved PNG is resized to a maximum long side of 2,560 pixels. It appears behind the welcome screen and music view. **Remove wallpaper** deletes the profile copy and leaves the original image intact.
* **Transparent window** reduces opacity to about 84%. The Windows compositor and graphics driver determine whether native video surfaces use that opacity.
* **Audio visualizer** draws a mirrored spectrum from local music samples. It follows speed, seeking and pause. Disable it to reduce CPU load. The separate lyrics and spectrum window takes over visualization while open.
* The volume and seek indicators appear briefly over the active video, including full screen. A separate transparent overlay keeps the controls visible above native playback.

## Skin store

Select **Skin store → Included** for offline palettes or **Online • GitHub** to fetch [the public catalog](https://raw.githubusercontent.com/swaponmahmud/cloudcore-media-player/main/themes/catalog.json). An unavailable catalog leaves the bundled choices usable. Selecting a palette saves its four colors as **Custom** for audio and video. Export a favorite palette through **Edit colors** before replacing it.

The store makes a request only when you choose Online. The catalog is a JSON array with at most 48 entries and 64 KiB in total. Each entry contains a display name and four RGB values. The player accepts no remote scripts, markup or image paths.

~~~json
[
  {"Name":"Lagoon","Accent":"#75EEDF","Chrome":"#122B34","Backdrop":"#072334","Glow":"#168E89"}
]
~~~

## Classic Winamp archives

Choose **Import Winamp skin (.wsz)** and select a local classic skin. The player remembers the most recent archive. If video is playing, the imported design appears the next time you play audio. **Use imported Winamp skin** reactivates it after you change skins.

The compact audio window supports previous, play, pause, stop, next, open, volume, mute, seeking, shuffle, repeat, equalizer and playlist. Use the top-left menu to reach other tools and settings. The main skin can supply classic transport and title sprites through cbuttons.bmp, posbar.bmp, volume.bmp, titlebar.bmp and shufrep.bmp. Missing optional sprites use built-in controls. The equalizer and playlist use CC Player's own windows.

Supported archives are at most 8 MiB and 256 entries. They need an uncompressed classic main.bmp of at least 275 × 116 pixels. The player reads recognized BMP sprites directly from the archive. It does not extract files or load Winamp programs, plug-ins or modern XML skins.

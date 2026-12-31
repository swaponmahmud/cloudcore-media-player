# Album covers

Open **Tools → Music tools → Automatic album covers** while playing a local song. The artwork panel shows the current cover, including on skins without a dedicated album-art area.

- Choose **Find or retry now** for one lookup. This leaves automatic lookup off if it was off previously.
- Check **Look up missing album covers automatically** and select **Save** to look up missing covers during playback. Clear the checkbox and save to stop future automatic requests.
- Automatic lookup is initially off. Local pictures work without an internet connection.

## How CC Player chooses a picture

1. A JPEG or PNG beside the song takes priority. Use the same filename stem as the song or name the picture **cover**, **folder** or **front**. For example, **Morning.jpg** applies to **Morning.flac**. A folder-wide **cover.jpg** applies to the other songs.
2. CC Player checks common embedded front-cover fields in MP3 ID3v2.3/2.4, FLAC and M4A. Unusual tag layouts or oversized pictures may be skipped.
3. A matching downloaded image is loaded from the **covers** folder in the player profile. Private mode skips this cache and disables online cover lookup.
4. With permission, the player looks up the artist and track title through [MusicBrainz](https://musicbrainz.org/). Untagged music can use **Artist - Title** as its filename. A recording must match both the artist and title. The player requests an album thumbnail from the [Cover Art Archive](https://coverartarchive.org/) by release ID. A song on multiple releases may show a different edition.

The player sends search text and release IDs. It never uploads audio files. A lookup has an 18-second deadline and is canceled when playback stops, songs change or private mode starts. Downloaded covers stay in the profile. The original recording and its tags remain intact. A local picture can replace an incorrect match.

Modern Glass Pro, Black & Gold Premium, Custom, PowerMP3, LCG Jukebox, JetAudio, AIMP, N-Series and both Walkman layouts display the current picture. Skins with a dedicated equalizer or playlist keep their original controls. Open **Automatic album covers** to see the image from any skin.

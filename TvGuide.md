# Live TV in CC Player

Right-click the player and open **Live TV → Channels and TV guide**. Use a trusted provider and only record channels you have permission to save.

1. Paste a direct HTTP or HTTPS channel list address into the top field, then choose **Load channels**. A UTF-8 M3U, M3U8 or JSON list also works through **Open file**. A remote HLS master or media playlist opens as one channel. Use **Open files** in the main player for an HLS presentation stored on disk.
2. To load programme times, replace the address with the provider's XMLTV URL and choose **Load guide**. You can also open an XML, XMLTV or gzip-compressed guide file. CC Player matches the programme channel ID to the playlist's TV guide ID, then tries the XMLTV display name. Programme times are shown in the PC's local time zone.
3. Find a channel by name or category. Choose **Favourite** to star it. **Load logos** fetches PNG or JPEG images from the channel feed's own server when their rows are displayed. This is off by default.
4. Double-click a channel, or select one and press **Enter**. During playback, use **Left / Right** or **Page Up / Page Down** to switch within the last played selection of channels. This also works in full screen. Each tuned channel joins the regular player queue.

## Live status and recording

The player title and Live TV menu show the playback state, measured input rate when available, and the configured stream buffer in milliseconds. This buffer setting applies to the next stream. **Auto reconnect** retries a failed channel up to five times with waits of 2, 4, 8, 16 and 32 seconds. Stopping playback cancels pending retries.

Choose **Record channel** from Live TV, pick a local folder and leave the channel playing. Choose **Stop recording** to finish the file. Switching channels, stopping playback or closing the player ends the recording. The folder receives a uniquely named MPEG transport stream with the original tracks. The bundled LibVLC engine opens a second connection for recording. A provider that restricts simultaneous streams, unsupported codecs, or insufficient disk space may prevent recording. Check the saved file before relying on a long capture. No separate FFmpeg installation is needed for this feature.

## Web TV API

Use a direct GET endpoint returning an array of channels or an object with a top-level **channels** or **data** array. This sample shows the accepted fields using illustrative relative paths.

~~~json
{
  "channels": [
    {
      "name": "Local News",
      "tvg_id": "news.local",
      "category": "News",
      "logo": "/logos/news.png",
      "url": "/live/news/index.m3u8"
    }
  ]
}
~~~

Each channel needs a stream address. Accepted alternatives are **stream_url** or **hls_url** for **url**, **title** for **name**, **id** for **tvg_id**, **group** for **category**, and **logo_url** for **logo**. Remote feed entries may use relative addresses. Entries in local files need absolute stream URLs. Supported stream schemes are HTTP, HTTPS, RTSP and UDP.

An equivalent extended M3U entry looks like this.

~~~text
#EXTM3U
#EXTINF:-1 tvg-id="news.local" tvg-logo="/logos/news.png" group-title="News",Local News
/live/news/index.m3u8
~~~

## Limits and privacy

The browser accepts up to 10,000 channels in an 8 MiB list and 150,000 programmes in a 24 MiB guide. It accepts direct feed URLs without redirects, username/password fields or custom headers. Use HTTPS where available. Logos are limited to the first 300 distinct requested images per feed and 512 KiB each.

Channel lists, addresses and guide data are session-only. Load the list again after a restart. The profile stores hashes of the channel ID or name and category in **tv-favourites.txt**, so favourites are recognised when you reload the list. Exporting a playlist manually from the main player **does include the complete stream addresses**, which can contain private access tokens. Keep exported playlists private.

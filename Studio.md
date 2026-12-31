# CC Player 5.0.0 media studio

Open [Component Manager](Components.md) for FFmpeg, Whisper CLI, a multilingual model, neural denoising and optional GPU upscaling. Existing executable paths can still be selected manually.

Open **Tools → Media studio** or right-click the player and choose **Media studio**. Studio works with local media files. The editor can also browse for a damaged file that the player cannot open.

## First setup

1. Obtain a trusted Windows build of [FFmpeg](https://ffmpeg.org/download.html) with the encoders and [audio filters](https://ffmpeg.org/ffmpeg-filters.html) needed for the selected task. A full FFmpeg 7.1 build supports the tested conversion profiles. Keep its supporting files together.
2. Open **Media studio → FFmpeg and AI settings**. Select `ffmpeg.exe` and save. For local speech recognition, also select [whisper.cpp](https://github.com/ggml-org/whisper.cpp) `whisper-cli.exe` and a compatible multilingual model.
3. Add the optional models or services below only for the features you want. CC Player runs the programs you choose under your Windows account. Verify their sources before use. Setup does not download these tools or provide API tokens.

## Cut a clip while watching

1. Play a seekable local video. In **Tools → Video tools**, choose **Mark clip in** at the start and **Mark clip out** at the end. Marking an end without a start uses the beginning of the video.
2. Choose **Cut & export clip**. The editor stays open beside the player. You can also open it first, pause, seek or resume, then set both marks there. **Go to in** and **Go to out** seek to the boundaries. **Use video end** includes the remaining footage.
3. Fine-tune the two fields in seconds or `hh:mm:ss.fff`. For a two-second clip beginning at 1.2 seconds, enter `1.200` and `3.200`. The displayed clip length updates as you edit. Moving the start beyond the existing end clears that end mark.
4. Select MP4, MKV, MOV, WebM or AVI and choose **Export clip**. Use a new filename. If prompted, install FFmpeg through **Component Manager** or select an existing trusted executable.

Export uses the original video's first video stream and first audio track, if present. It re-encodes the range, so boundaries follow available frames and quality can change. Playback continues independently. The editor displays progress and offers **Cancel export** or **Play saved clip**. Cancelling discards partial output.

Stopping or switching videos clears the current marks. Switching before you confirm the filename cancels that selection. Once an export begins, it finishes from the original file even if playback moves on. Closing the player cancels a pending export. Live streams and non-seekable sources require a local recording first.

## Trim, convert and recover

Choose a format, then enter start and end in seconds or as `hh:mm:ss.fff`. For a 15-second clip beginning at 1 minute 30 seconds, enter `90` and `105`. **Start here** copies the current playback position. A blank end includes the rest of the track except in the upscaler, which requires a specific range.

| Command | Result |
| --- | --- |
| Trim or convert video | MP4, MKV or MOV with H.264 and AAC, WebM with VP9 and Opus, or AVI with MPEG-4 and MP3 |
| Trim or convert audio | MP3, WAV, M4A, FLAC, Opus or Ogg Vorbis |
| Extract MP3 | MP3 from the first audio track of a song or video |
| Recover damaged video | MKV remux of readable packets or MP4 re-encoding of surviving frames |

**Export** requires a new filename. CC Player checks the first decoded video frame or audio sample before saving and offers to play the result. It keeps the original file. Exports omit extra tracks, captions, chapters and cover art. Re-encoding can change quality. Recovery requires readable container data and can leave gaps or synchronization problems. A missing MP4 index or lost data may prevent recovery entirely.

## Audio effects

Select **Karaoke, surround and AI audio** or use **Audio effect** in a conversion dialog. **Preview audio** renders and plays up to 12 seconds from the selection at the player's current volume. **Stop** ends the preview. Export to hear the full processed track. These controls affect previews and exported media only.

- **Karaoke** reduces centered sound in a stereo mix. It can also reduce centered instruments. Mono recordings may become nearly silent.
- **Normalize loudness** uses single-pass EBU R128 processing with a target of −16 LUFS. A short preview can sound different from a full track.
- **3D surround** upmixes stereo into six discrete channels. Choose FLAC, WAV or a compatible surround video format and a 5.1 output device. MP3 and the AVI profile only support stereo.
- **Headphone virtualizer** uses stereo widening, short cross-channel delays and limiting.
- **AI noise reduction** needs FFmpeg's `arnndn` filter and a compatible [RNNoise model](https://github.com/richardpl/arnndn-models) such as `std.rnnn`. **AI voice enhancement** combines neural noise reduction with bass cleanup, a presence boost and loudness normalization. Select the model in the editor. Studio remembers its path for this session.

## AI upscale video

Select the [Real-ESRGAN NCNN Vulkan](https://github.com/xinntao/Real-ESRGAN-ncnn-vulkan) executable `realesrgan-ncnn-vulkan.exe`. Its adjacent `models` folder must contain `realesr-animevideov3-x2.bin` and `realesr-animevideov3-x2.param`. The animation model doubles both dimensions up to 4K. It may smooth faces or add inaccurate textures on live-action footage.

Use a Vulkan-capable GPU. Begin with the suggested ten-second segment and keep several gigabytes free on the Windows temporary drive. Studio processes frames locally in two-second batches and exports a constant 24 fps H.264 MP4 with the first audio track if available. The source can be up to 1920 × 1080 or 1080 × 1920. Frame-rate conversion can duplicate or drop frames.

## Align subtitles and summarize dialogue

**AI align subtitles** matches a local Whisper transcript against the current primary styled captions. With no styled captions, choose an SRT or WebVTT file. Use the same spoken language and the same edit of the recording. The matching step looks for unique groups of three words, estimates the common offset and corrects modest clock drift on long videos. Ambiguous matches are rejected. Review the proposed adjustment before applying it. Applying resets the subtitle delay and clears the second styled track. Use **Subtitle tools** to export a new SRT.

**AI summarize video** uses primary styled subtitle text or a local Whisper transcript. Run [Ollama](https://docs.ollama.com/api/generate) locally and install a text model such as `llama3.2`. Enter its name and select **Send text to Ollama**. CC Player sends transcript sections and intermediate summaries to `http://127.0.0.1:11434/api/generate` without proxies or redirects. Use a trusted local model and check your service configuration to avoid cloud forwarding. Copy the result from the dialog. This summarizes speech, skips visual analysis and may contain errors.

## Song identification and privacy

**Identify song with AudD** requires a personal [AudD API token](https://docs.audd.io/). Choose a point with a clear section of music. **Send clip to AudD** uploads up to 12 seconds of audio and the entered token to `https://api.audd.io/`. It uses a generic filename and omits source tags. The clip may contain speech. Only send media you have permission to share. Provider retention policies and charges can apply. CC Player clears the token field and saves no credentials. Cancelling cannot recall already sent data.

## Smoke checks

The standard smoke suite checks timing, bilingual alignment and local HTTP request formatting with mock responses. Set `CC_PLAYER_FFMPEG` to the absolute path of a trusted full FFmpeg build to exercise conversions, recovery, trimming, preview channels, cleanup and offline recognition using a synthesized test tone. Set `CC_PLAYER_ARNNDN` to an RNNoise model and `CC_PLAYER_ESRGAN` to the Real-ESRGAN executable to exercise the corresponding optional integrations. Smoke checks do not contact AudD or Ollama.

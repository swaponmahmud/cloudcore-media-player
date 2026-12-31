# Component Manager

Open **Tools → Media studio → Component Manager**. Select **Install essentials** to set up local conversion, transcription and neural audio cleanup. The initial download is about 188 MB. Keep at least 1 GB of free space available for extraction and updates. Normal playback uses the built-in player and does not require this download.

**Install essentials** installs missing components and refreshes older managed copies from the approved versions currently shown. It leaves existing custom selections alone. Choose **Use installed** to switch an existing selection to the managed copy. The selected FFmpeg, Whisper and transcription model paths appear in **Preferences → AI and services**. The audio cleanup model and optional upscaler become available in their [Media studio](Studio.md) dialogs.

To install just one component, select it from the list and choose **Install**. To add AI upscaling, install **Real-ESRGAN** separately. It adds approximately 45 MB and requires a Vulkan-capable GPU for inference. Conversion and upscaling both require FFmpeg. Whisper transcription needs FFmpeg, the CLI and the multilingual model.

| Component | Built-in version | Source and use |
| --- | --- | --- |
| FFmpeg and ffprobe | 8.0.1 Essentials x64 | [Gyan Windows builds](https://github.com/GyanD/codexffmpeg/releases/tag/8.0.1) for conversion, effects and speech preparation |
| Whisper CLI | 1.8.2 x64 CPU | [whisper.cpp](https://github.com/ggml-org/whisper.cpp/releases/tag/v1.8.2) for local speech recognition |
| Whisper Tiny | Multilingual | [ggml-tiny.bin](https://huggingface.co/ggerganov/whisper.cpp/blob/main/ggml-tiny.bin) for a smaller, faster local transcription model. Accuracy varies by language and recording quality |
| RNNoise | Standard model | [std.rnnn](https://github.com/richardpl/arnndn-models/blob/0fda24c46d78f0207d820bb970fbe85c1971b39c/std.rnnn) for the FFmpeg neural denoiser |
| Real-ESRGAN | 0.2.5.0 Windows archive | [Real-ESRGAN NCNN Vulkan](https://github.com/xinntao/Real-ESRGAN/releases/tag/v0.2.5.0) and the 2× animation model |

Components come directly from their publishers and remain subject to the terms at the linked projects. The manager does not install a language-model service, create online accounts or collect API tokens.

## Updates and recovery

- **Check & update** fetches the [CC Player catalog](Components/catalog.json) from the public project. It updates installed components only. New FFmpeg and Whisper releases require a matching stable upstream GitHub release, filename, size and SHA-256 digest. Changes to the model or upscaler pins arrive with a CC Player update.
- **Update installed components automatically on startup** is off by default. Enable it to check at startup outside private mode. Open Component Manager to follow progress or cancel. The updater sends requests for catalogs and software packages. It sends no media or credentials.
- **Cancel** stops a download or extraction. Completed components remain available. Transient connection failures retry automatically up to twice. **Retry** restarts the interrupted operation. A size or SHA-256 mismatch stops installation. Check for a newer catalog or player version.
- **Remove** checks file hashes, removes the managed copy and clears a matching player selection. It leaves custom programs, models and unrelated files alone. If files have changed or another process has locked them, close the tool and retry. If the manager still reports unexpected files, keep a backup and move that component folder out of the profile before reinstalling.

## Storage and verification

Files live under `%LOCALAPPDATA%\CloudCoreSoft\CC Player\Components` or the portable player's `Profile\Components`. Executables stay inside the profile. The manager does not edit the system PATH. Downloads and temporary extraction files share the destination volume. The old copy stays active until the complete new package has passed validation.

The manager checks the expected byte count and SHA-256 before opening an archive. It follows only allowlisted HTTPS download redirects, extracts known files and checks Windows binaries for x64 architecture. Hover over the selected component's details to see the source URL and expected hash. The [built-in catalog](Components/ComponentCatalog.cs) records the initial pins. The older Real-ESRGAN release omits an upstream digest. Its exact Windows archive pin is cross-checked against [two](https://github.com/didslima/PokeV-Recomp/blob/main/tools/za/hdtools.sha256) [independent checks](https://github.com/Dasote/MagicRestorer/blob/main/BUILD_STATUS.md).

The regular smoke suite tests the manager offline using isolated profiles. In a clean Windows x64 environment, run the Release smoke executable with `--verify-components` for the full download check. It downloads all five packages, verifies and installs them, exercises Whisper on generated silence, runs FFmpeg with the RNNoise model and removes the managed files. This check verifies the upscaler package layout and binaries. Use the separate [Studio GPU check](Studio.md#smoke-checks) to test actual Vulkan inference.

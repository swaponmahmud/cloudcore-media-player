# TV and network tools in CC Player 3.0.0

Open **Network & devices** in the player menu. To load an M3U, JSON channel list or XMLTV guide, open **Live TV → Channels and TV guide**. Use only content that you are authorized to play, record and share.

## Live channels

- **Import Xtream Codes** loads live channels from your provider's HTTPS base address, username and password. It reads the provider's live-stream API and uses MPEG transport stream URLs. The limit is 20,000 entries and a 24 MB response. Provider authentication happens over HTTPS, with redirects disabled for the login request. CC Player keeps the login and playback URLs in memory for this session. A playlist that contains private Xtream entries cannot be exported. Import your guide separately.
- **Multiview** uses the visible lineup, starting with the selected station. Choose 4, 9 or 16 tiles. If you have fewer channels, unused tiles remain blank. Click a channel label for audio and choose **Watch selected** to return to single-channel mode. Each tile opens an independent stream. Bandwidth, decoder capacity and account connection limits matter. Opening multiview ends main playback and manual TV recording.
- **Pause and rewind live TV** starts a fresh temporary recording of the current channel. After the initial buffer, use Pause, Resume, the seek buttons and Near live. The buffer stops growing at approximately 2 GB or 60 minutes. It uses the local temporary folder. Closing the replay window removes the file and reconnects to live TV. An interrupted shutdown may leave a temporary file. Replay depends on a recordable source with usable MPEG transport timestamps. The live offset is approximate. An existing manual recording stops when entering replay.
- **Scheduled recordings** queues up to eight jobs for this session. Pick the channel, local start time, duration and local folder. Times use the PC clock. CC Player must stay open and the PC awake. Each job needs another stream connection. Quit cancels jobs. Partial files stay on disk after interruption. Check the destination has enough free space.
- **Backup stream** applies to the channel currently playing. Saving an alternate HTTP, HTTPS, RTSP or UDP address enables automatic reconnection. On a failed or ended live connection the player alternates the primary and backup within the five retry attempts. Use HTTPS when possible. Backups are kept in memory. This setting does not switch active recordings or multiview tiles.
- **Live TV quality monitor** displays the video size, measured input bitrate, displayed frames per second, cumulative dropped frames and configured network cache. A source or decoder may report unavailable counters as zero.

## Network library

Choose a protocol and enter a host name, port where applicable, and remote folder. The SMB folder begins with the share name, for example `Media\Films`. Choose **List files**, select a track or video, and choose **Download and play**. The selected file is saved to your chosen local folder before it plays. Existing files are preserved. Browsing is limited to one folder and the first 5,000 entries. Playlists, unsafe Windows names and names containing wildcard characters are excluded.

| Protocol | Access |
| --- | --- |
| SMB | Uses the current Windows account and existing network permissions. Connect only to trusted hosts. |
| SFTP | Requires Windows OpenSSH Client with a trusted host key and working key-based sign-in. Default port 22. It uses batch mode and refuses unknown host keys. |
| FTPS | Explicit TLS on port 21 by default. The server needs a trusted certificate. |
| FTP | Anonymous, unencrypted access only. Use explicit FTPS to sign in. |

## Phone remote, DLNA and Chromecast

Open **Chromecast, DLNA and phone remote**. Choose the PC address on your trusted private IPv4 network. Each feature is opt-in. Closing this window, changing the adapter or quitting the player stops the sessions. The player does not modify the firewall, router or network settings.

- **Phone remote** starts a temporary HTTP listener on the chosen PC address. Open its URL on a phone on the same subnet and enter the eight-digit code. The page controls playback, queue selection, seeking, mute and volume. It cannot browse the library, choose arbitrary files or run commands. It receives no file names. Five wrong codes trigger a one-minute lockout. The session expires after two hours. Stop and restart to change the code. The connection and code travel over unencrypted local HTTP. Never use this on an untrusted network or forward the port to the internet.
- **Share one file** starts a basic DLNA-compatible UPnP media server. Devices on this subnet can discover CC Player using SSDP and browse the selected file without authentication. They can also open the displayed media URL. The server supports HTTP byte ranges and a single read-only item. It serves the original file. Device support for the format is required. The server handles discovery and browsing without push events, transcoding or remote library access. Some TVs require additional DLNA capabilities.
- **Cast file** sends a local audio or video file to a Chromecast receiver at the IPv4 address you enter. It starts at the beginning and pauses local playback. Use **Stop** to end casting. The bundled VLC Chromecast module handles the receiver connection and may serve content on other active network interfaces. Receiver firmware, trust, codec support and network permissions affect compatibility.

Network isolation, firewall rules and other SSDP services can block discovery or inbound connections. Offline smoke tests cover parsing, credential handling, scheduling rules, backup routing, remote access checks, UPnP responses, byte ranges and safe downloads. They do not establish compatibility with a particular provider, receiver or network.

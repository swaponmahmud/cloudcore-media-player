# Four local videos

Choose **Four local videos…** in the video tools. The grid pauses the main player. If a local video is already playing, the first pane starts at its current position. The main player stays paused when the grid closes.

- Choose **Open files…** to start up to four videos. Use **Open…** on a pane to replace just that file.
- Drop videos onto a pane to start there. More files fill the following panes in order, wrapping back to the first. Any occupied panes in that sequence are replaced. The grid skips unsupported files and ignores files beyond the first four accepted videos.
- Each pane has its own play, pause, replay and seek controls. Use **Play all**, **Pause all** or Space to control the group. The four videos have independent clocks, so these commands do not provide frame synchronization.
- Press **1–4** or click **Listen** to select the only pane you hear. Its border is highlighted. The grid has its own mute and volume controls. Clearing the selected pane moves audio to a remaining video.
- Use **×** to remove one video or **Clear all** to empty the grid. A failed file can be retried or replaced without stopping the others.

This view accepts supported local video files, including files on removable drives. Streams, mapped network drives, playlists and audio files are excluded. For live channels, use **Network & devices → Multiview**. Four high-resolution files can require considerable decoding capacity. Reduce the number of videos if playback stutters.

The grid does not add files to the main queue or save a separate playback history. Closing it releases all four players. The automated smoke test uses four instances of the same generated local video and checks concurrent rendering, independent seeking, group playback, audio selection, invalid-file isolation and cleanup.

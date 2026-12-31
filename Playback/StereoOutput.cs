using System.Runtime.InteropServices;

namespace CloudCoreMediaPlayer;

internal static partial class Native
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void AudioEvent(nint ctx, long time);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void AudioDrain(nint ctx);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl, EntryPoint="libvlc_audio_set_callbacks")]
    internal static extern void StereoCallbacks(nint player, AudioSamples play, AudioEvent pause,
        AudioEvent resume, AudioEvent flush, AudioDrain drain, nint context);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
    internal static extern long libvlc_clock();
}

public sealed partial class PlaybackEngine
{
    private StereoOutput? _output;
    private SoundProfile? _profile;
    internal bool StereoFailed => _output?.Failed == true;

    internal bool EnableSound(SoundProfile profile, IStereoSink? sink = null)
    {
        if (!profile.NeedsOutput) return true;
        if (_output != null) throw new InvalidOperationException("Stereo output already attached.");
        try { _output = new StereoOutput(Player, profile, sink ?? new WaveStereo(profile.Output)); }
        catch (InvalidOperationException) { return false; }
        _profile = profile;
        return true;
    }

    internal void RefreshSound(SoundProfile profile)
    {
        _output?.Change(profile);
        _profile = profile;
    }
}

internal sealed class StereoOutput : IDisposable
{
    private readonly IStereoSink _sink;
    private readonly short[] _chunk = new short[960];
    private readonly Native.AudioSamples _play;
    private readonly Native.AudioEvent _pause, _resume, _flush;
    private readonly Native.AudioDrain _drain;
    private readonly object _gate = new();
    private StereoProcessor _processor;
    internal volatile bool Aborting, Failed;
    internal volatile int Level = 75;

    internal StereoOutput(nint player, SoundProfile profile, IStereoSink sink)
    {
        _sink = sink;
        _processor = new StereoProcessor(profile);
        // Keep delegates alive through libvlc_media_player_release.
        _play = Play;
        _pause = (_,_) => Guard(() => _sink.Pause(true));
        _resume = (_,_) => Guard(() => _sink.Pause(false));
        _flush = (_,_) => Reset();
        _drain = _ => Guard(() => {
            long limit = Environment.TickCount64 + 180;
            while (!Aborting && _sink.Queued != 0 && Environment.TickCount64 < limit) Thread.Sleep(1);
        });
        try
        {
            Native.StereoCallbacks(player, _play, _pause, _resume, _flush, _drain, 0);
            Native.libvlc_audio_set_format(player, "S16N", StereoProcessor.Rate, 2);
        }
        catch { sink.Dispose(); throw; }
    }

    internal void Change(SoundProfile profile) => Volatile.Write(ref _processor, new StereoProcessor(profile));
    internal void Reset() => Guard(() => { _sink.Flush(); _processor.Clear(); });

    private void Guard(Action action)
    {
        try { lock (_gate) action(); }
        catch (Exception) { Failed = true; }
    }

    private void Play(nint context, nint pcm, uint count, long pts)
    {
        if (pcm == 0 || count is 0 or > 480000 || Aborting || Failed) return;
        try
        {
            lock (_gate)
            {
                // VLC's play time is in microseconds. Account for audio already in the device queue.
                long ahead = pts - Native.libvlc_clock() - _sink.Queued * 10000L;
                if (ahead > 2000 && ahead < 2000000)
                {
                    long until = Environment.TickCount64 + ahead/1000;
                    while (!Aborting && Environment.TickCount64 < until) Thread.Sleep(1);
                }
                for (int offset=0; offset<count && !Aborting; offset+=480)
                {
                    int n = 2 * Math.Min(480, (int)count-offset);
                    Marshal.Copy(pcm + offset*4, _chunk, 0, n);
                    Volatile.Read(ref _processor).Render(_chunk.AsSpan(0,n), Level);
                    long until = Environment.TickCount64 + 300;
                    while (!Aborting && !_sink.Write(_chunk,n))
                    {
                        if (Environment.TickCount64 > until) { Failed=true; return; }
                        Thread.Sleep(1);
                    }
                }
            }
        }
        catch (Exception) { Failed=true; }
    }

    public void Dispose() => _sink.Dispose();
}

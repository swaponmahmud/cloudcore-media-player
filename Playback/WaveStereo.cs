using System.Runtime.InteropServices;

namespace CloudCoreMediaPlayer;

internal interface IStereoSink : IDisposable
{
    bool Write(short[] data, int samples);
    void Pause(bool paused);
    void Flush();
    int Queued { get; }
}

// Keep at most four 10 ms buffers queued. No driver callbacks or UI dispatch on the audio thread.
internal sealed class WaveStereo : IStereoSink
{
    private const string Dll = "winmm.dll";
    private const int MaxBytes = 480 * 2 * sizeof(short);
    private static readonly uint HeaderSize = (uint)Marshal.SizeOf<Header>();
    private static readonly int FlagOffset = (int)Marshal.OffsetOf<Header>(nameof(Header.Flags));

    [StructLayout(LayoutKind.Sequential, Pack=2)]
    private struct Format
    {
        internal ushort Tag, Channels;
        internal uint Rate, BytesPerSecond;
        internal ushort Block, Bits, Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        internal nint Data;
        internal uint Size, Recorded;
        internal nuint User;
        internal uint Flags, Loops;
        internal nint Next;
        internal nuint Reserved;
    }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    private struct Caps
    {
        internal ushort Manufacturer, Product;
        internal uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] internal string Name;
        internal uint Formats;
        internal ushort Channels, Unused;
        internal uint Support;
    }

    [DllImport(Dll)] private static extern uint waveOutGetNumDevs();
    [DllImport(Dll, ExactSpelling=true)] private static extern uint waveOutGetDevCapsW(nuint id, out Caps info, uint size);
    [DllImport(Dll)] private static extern uint waveOutOpen(out nint output, uint id, ref Format format, nint callback, nint instance, uint flags);
    [DllImport(Dll)] private static extern uint waveOutPrepareHeader(nint output, nint header, uint size);
    [DllImport(Dll)] private static extern uint waveOutWrite(nint output, nint header, uint size);
    [DllImport(Dll)] private static extern uint waveOutUnprepareHeader(nint output, nint header, uint size);
    [DllImport(Dll)] private static extern uint waveOutReset(nint output);
    [DllImport(Dll)] private static extern uint waveOutClose(nint output);
    [DllImport(Dll)] private static extern uint waveOutPause(nint output);
    [DllImport(Dll)] private static extern uint waveOutRestart(nint output);

    internal static Dictionary<string,uint> Devices()
    {
        var names = new Dictionary<string,uint> { [""] = uint.MaxValue };
        uint count = waveOutGetNumDevs();
        for (uint i = 0; i < count; i++)
        {
            if (waveOutGetDevCapsW(i, out var caps, (uint)Marshal.SizeOf<Caps>()) != 0 ||
                string.IsNullOrWhiteSpace(caps.Name)) continue;
            string name = caps.Name;
            for (int n = 2; names.ContainsKey(name); n++) name = $"{caps.Name} ({n})";
            names[name] = i;
        }
        return names;
    }

    private nint _output;
    private readonly nint[] _buffers = new nint[4];
    private int _index;
    private static bool Busy(nint header) => (Marshal.ReadInt32(header, FlagOffset) & 16) != 0; // WHDR_INQUEUE
    public int Queued => _buffers.Count(Busy);

    internal WaveStereo(string name)
    {
        var format = new Format { Tag=1, Channels=2, Rate=StereoProcessor.Rate, BytesPerSecond=StereoProcessor.Rate*4, Block=4, Bits=16 };
        if (!Devices().TryGetValue(name, out var id) || waveOutOpen(out _output, id, ref format, 0, 0, 0) != 0)
            throw new InvalidOperationException("Audio device is unavailable.");
        try
        {
            for (int i = 0; i < _buffers.Length; i++)
            {
                nint p = Marshal.AllocHGlobal((int)HeaderSize + MaxBytes);
                Marshal.StructureToPtr(new Header { Data=p+(int)HeaderSize, Size=MaxBytes }, p, false);
                if (waveOutPrepareHeader(_output, p, HeaderSize) != 0)
                {
                    Marshal.FreeHGlobal(p);
                    throw new InvalidOperationException("Could not initialize stereo output.");
                }
                _buffers[i] = p;
            }
        }
        catch { Dispose(); throw; }
    }

    public bool Write(short[] data, int samples)
    {
        var p = _buffers[_index];
        if (Busy(p)) return false;
        Marshal.Copy(data, 0, p + (int)HeaderSize, samples);
        Marshal.WriteInt32(p, IntPtr.Size, samples * sizeof(short));
        if (waveOutWrite(_output, p, HeaderSize) != 0) throw new InvalidOperationException("Output was disconnected.");
        _index = (_index+1) % _buffers.Length;
        return true;
    }

    public void Pause(bool paused)
    {
        if (paused) waveOutPause(_output); else waveOutRestart(_output);
    }

    public void Flush() { waveOutReset(_output); _index=0; }

    public void Dispose()
    {
        if (_output == 0) return;
        Flush();
        foreach (var p in _buffers)
            if (p != 0 && waveOutUnprepareHeader(_output, p, HeaderSize) == 0) Marshal.FreeHGlobal(p);
        waveOutClose(_output);
        _output = 0;
    }
}

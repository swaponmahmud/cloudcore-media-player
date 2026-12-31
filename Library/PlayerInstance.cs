using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Windows.Threading;

namespace CloudCoreMediaPlayer;

// Only media and the skin picker can be passed to another player. Setup and
// verification commands are handled locally before entering this protocol.
internal sealed record PlayerLaunch(string[] Inputs, string WorkingDirectory, bool ChooseSkin);

internal sealed class PlayerInstance : IDisposable
{
    // Windows command lines and working directories are each limited to 32K
    // characters. Allow for UTF-8 JSON escapes without unbounded allocations.
    private const int MaxPayload = 512 * 1024;
    private const int Pid = 0, Length = 4, Sender = 8, Receipt = 12, Data = 16;
    private readonly string _name;
    private readonly Mutex _owner;
    private readonly MemoryMappedFile _mapping;
    private readonly MemoryMappedViewAccessor _slot;
    private readonly EventWaitHandle _incoming, _accepted;
    private RegisteredWaitHandle? _listener;
    private bool _primary, _closed;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    internal PlayerInstance(Guid? testSession)
    {
        using var identity = WindowsIdentity.GetCurrent();
        _name = @"Local\CloudCoreSoft.CCPlayer.v1." + identity.User!.Value;
        if (testSession.HasValue) _name += ".Test." + testSession.Value.ToString("N");
        _owner = new Mutex(false, _name + ".Owner");
        _mapping = MemoryMappedFile.CreateOrOpen(_name + ".Launch", Data + MaxPayload);
        _slot = _mapping.CreateViewAccessor(0, Data + MaxPayload);
        _incoming = new EventWaitHandle(false, EventResetMode.AutoReset, _name + ".Ready");
        _accepted = new EventWaitHandle(false, EventResetMode.AutoReset, _name + ".Accepted");
    }

    private static bool Enter(Mutex mutex, int milliseconds)
    {
        try { return mutex.WaitOne(milliseconds); }
        catch (AbandonedMutexException) { return true; }
    }

    // The UI thread holds Owner for the life of the main window. A separate
    // short-lived gate serializes simultaneous Explorer launches between processes.
    internal bool StartOrForward(PlayerLaunch request, bool allowFocus)
    {
        using var gate = new Mutex(false, _name + ".Send");
        if (!Enter(gate, 15000)) throw new TimeoutException();
        try
        {
            _primary = Enter(_owner, 0);
            if (!_primary)
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(request);
                if (bytes.Length > MaxPayload) throw new IOException("Too many file names.");
                int pid = _slot.ReadInt32(Pid);
                if (allowFocus && pid > 0) AllowSetForegroundWindow(pid);
                _accepted.Reset();
                _slot.Write(Receipt, 0);
                _slot.Write(Sender, Environment.ProcessId);
                _slot.WriteArray(Data, bytes, 0, bytes.Length);
                _slot.Write(Length, bytes.Length);
                _incoming.Set();

                // If the player closed mid-launch we may become the new owner.
                // Never open a competing window just because the UI is busy.
                int signalled;
                try { signalled = WaitHandle.WaitAny([_accepted, _owner], 10000); }
                catch (AbandonedMutexException) { signalled = 1; }
                if (signalled == 0 && _slot.ReadInt32(Receipt) == Environment.ProcessId) return false;
                if (signalled != 1) throw new TimeoutException();
                _primary = true;
            }
            _slot.Write(Pid, Environment.ProcessId);
            _slot.Write(Length, 0);
            _incoming.Reset();
            return true;
        }
        finally { gate.ReleaseMutex(); }
    }

    internal void Listen(Dispatcher dispatcher, Action<PlayerLaunch> open)
    {
        // Attach only after the initial file and playback engine are ready.
        // AutoReset retains a launch received during cold startup.
        _listener = ThreadPool.RegisterWaitForSingleObject(_incoming, (_, _) =>
        {
            dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                if (_closed || dispatcher.HasShutdownStarted) return;
                var length = _slot.ReadInt32(Length);
                if (length is <= 0 or > MaxPayload) return;
                var bytes = new byte[length];
                _slot.ReadArray(Data, bytes, 0, length);
                _slot.Write(Length, 0);
                PlayerLaunch? launch;
                try { launch = JsonSerializer.Deserialize<PlayerLaunch>(bytes); }
                catch (JsonException) { return; }
                finally
                {
                    Array.Clear(bytes);
                    _slot.WriteArray(Data, bytes, 0, length);
                }
                if (launch is not { Inputs: not null, WorkingDirectory: not null } ||
                    launch.Inputs.Any(s => s is null)) return;
                _slot.Write(Receipt, _slot.ReadInt32(Sender));
                _accepted.Set();
                open(launch);
            }));
        }, null, Timeout.Infinite, false);
    }

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _listener?.Unregister(null);
        if (_primary) _owner.ReleaseMutex();
        _slot.Dispose();
        _mapping.Dispose();
        _accepted.Dispose();
        _incoming.Dispose();
        _owner.Dispose();
    }
}

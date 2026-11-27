using System.Diagnostics;
using Avalonia.Threading;

namespace NekoMixer;

/// <summary>
/// Keeps one mixer running per Windows sign-in. Launching it again shows the existing window
/// (even if hidden) instead of starting a second copy that would fight over the hotkeys.
///
/// Exception for development: a Debug build started while a *different* exe is running (e.g. the
/// published copy from "Start with Windows") asks that copy to close and takes over, so F5 in
/// Visual Studio runs the new build instead of just surfacing the old one.
/// </summary>
internal static class SingleInstance
{
    // "Local\" = scoped to this sign-in session, so other users on the PC have their own.
    private const string Prefix = @"Local\NekoMixer-";
    private static readonly TimeSpan TakeOverTimeout = TimeSpan.FromSeconds(10);

    private static Mutex? _mutex;
    private static bool _owned;
    private static EventWaitHandle? _showSignal, _exitSignal;

    /// <summary>Call first thing in Main. Returns false if this process should exit.</summary>
    public static bool Acquire()
    {
        _mutex = new Mutex(initiallyOwned: true, Prefix + "Instance", out bool createdNew);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Prefix + "Show");
        _exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Prefix + "Exit");
        if (createdNew) return _owned = true;

#if DEBUG
        if (OtherInstanceIsDifferentExe())
        {
            _exitSignal.Set(); // running copy closes normally (saving its settings)...
            try { _owned = _mutex.WaitOne(TakeOverTimeout); } // ...and we wait for it to go
            catch (AbandonedMutexException) { _owned = true; } // it exited without releasing
            if (_owned) return true;
        }
#endif
        _showSignal.Set();
        return false;
    }

    /// <summary>Starts reacting to later launches. Callbacks run on the UI thread.</summary>
    public static void Listen(Action show, Action exit)
    {
        if (_showSignal is null || _exitSignal is null) return;
        var signals = new WaitHandle[] { _showSignal, _exitSignal };
        var thread = new Thread(() =>
        {
            while (true)
            {
                int which = WaitHandle.WaitAny(signals);
                Dispatcher.UIThread.Post(which == 0 ? show : exit);
            }
        })
        { IsBackground = true, Name = "SingleInstance listener" };
        thread.Start();
    }

    /// <summary>Call on the main thread when the app is shutting down.</summary>
    public static void Release()
    {
        if (_owned) _mutex?.ReleaseMutex();
        _owned = false;
    }

#if DEBUG
    private static bool OtherInstanceIsDifferentExe()
    {
        var me = Environment.ProcessPath;
        using var current = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(current.ProcessName))
        {
            using (p)
            {
                if (p.Id == current.Id) continue;
                try
                {
                    if (!string.Equals(p.MainModule?.FileName, me, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch
                {
                    // Can't inspect it: be conservative and just show it.
                }
            }
        }
        return false;
    }
#endif
}

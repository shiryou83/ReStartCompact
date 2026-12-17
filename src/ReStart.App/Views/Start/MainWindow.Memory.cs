using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace ReStart.App;

public partial class MainWindow
{
    // Start spends nearly all of its life hidden. After it has been hidden for a while, collect and compact the
    // managed heap and let Windows reclaim the pages the process no longer touches. The pages are only moved to
    // the standby list, so reopening costs soft page faults rather than disk reads.
    private static readonly TimeSpan MemoryTrimDelay = TimeSpan.FromSeconds(20);
    private DispatcherTimer? _memoryTrim;

    [DllImport("psapi.dll")] private static extern bool EmptyWorkingSet(nint process);

    private void ScheduleMemoryTrim()
    {
        if (_preview || _exit) return;
        _memoryTrim ??= CreateMemoryTrimTimer();
        _memoryTrim.Stop(); _memoryTrim.Start();
    }

    private void CancelMemoryTrim() => _memoryTrim?.Stop();

    private DispatcherTimer CreateMemoryTrimTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = MemoryTrimDelay };
        timer.Tick += (_, _) => { timer.Stop(); TrimMemory(); };
        return timer;
    }

    private void TrimMemory()
    {
        // Never compact while the user can see or is about to see the menu, or while the board is still being prepared.
        if (_exit || IsPresenting || _startupPreparing || _startupWanted || _startupBackground || _dialogDepth > 0) return;
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        EmptyWorkingSet(process.Handle);
        Controls.HtmlTileView.TrimBrowserMemory();
    }
}

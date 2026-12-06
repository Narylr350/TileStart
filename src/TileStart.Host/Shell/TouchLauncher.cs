using System.Runtime.InteropServices;
using System.Windows.Threading;
using TileStart.Host.Utilities;

namespace TileStart.Host.Shell;

// Win11 识别底边手势。只观察启动器是否已经显示，不接管全屏应用的触摸输入。
internal sealed class TouchLauncher : IDisposable
{
    private const uint ForegroundChanged = 3, SkipOwnProcess = 2;
    private readonly Func<bool> _tryOpen;
    private readonly WinEventProc _onForeground;
    private readonly DispatcherTimer _settled;
    private IAppVisibility? _visibility;
    private nint _hook;
    private nint _foreground;
    private uint? _sampledTouch;

    private TouchLauncher(Dispatcher dispatcher, Func<bool> tryOpen)
    {
        _tryOpen = tryOpen;
        _settled = new DispatcherTimer(DispatcherPriority.Input, dispatcher) { Interval = TimeSpan.FromMilliseconds(120) };
        _settled.Tick += CheckLauncher;
        _onForeground = (_, _, window, _, _, _, _) =>
        {
            _settled.Stop();
            if (_hook == 0 || dispatcher.HasShutdownStarted) return;
            _foreground = window;
            _sampledTouch = null;
            _settled.Start();
        };
    }

    internal static TouchLauncher? Subscribe(Dispatcher dispatcher, Func<bool> tryOpen)
    {
        var listener = new TouchLauncher(dispatcher, tryOpen);
        try
        {
            listener._visibility = (IAppVisibility)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("7E5FE3D9-985F-4908-91F9-EE19F9FD1514"), true)!)!;
            listener._hook = SetWinEventHook(ForegroundChanged, ForegroundChanged, 0, listener._onForeground,
                0, 0, SkipOwnProcess);
            if (listener._hook != 0) return listener;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            DiagnosticLog.Write($"Touch launcher unavailable: 0x{e.HResult:X8}.");
        }
        listener.Dispose();
        return null;
    }

    private void CheckLauncher(object? sender, EventArgs args)
    {
        _settled.Stop();
        var launcher = _foreground;
        if (_visibility is null || launcher == 0 || GetForegroundWindow() != launcher) return;
        var cursor = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        var input = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        if (!GetCursorInfo(ref cursor) || !GetLastInputInfo(ref input) ||
            !IsRecentTouch(cursor.Flags, input.Time, WinKeyHook.LastKeyboardTick, unchecked((uint)Environment.TickCount))) return;
        try
        {
            _visibility.IsLauncherVisible(out bool visible);
            // 没有可用的 Shell 旁路、用户指定了原生菜单或 Host 未就绪时，原生菜单继续工作。
            if (!visible) return;
            if (_sampledTouch != input.Time)
            {
                _sampledTouch = input.Time;
                _settled.Start();
                return;
            }
            if (!WinKeyHook.AllowsTouchRelay() || !_tryOpen()) return;
            uint lastTouch = input.Time;
            _visibility.IsLauncherVisible(out visible);
            bool sameForeground = GetForegroundWindow() == launcher;
            bool sameInput = GetLastInputInfo(ref input) && input.Time == lastTouch;
            DiagnosticLog.Write($"Touch launcher shown: native={visible}, sameForeground={sameForeground}, sameInput={sameInput}.");
            if (visible && sameForeground && sameInput)
            {
                // TileStart 已显示但系统启动器仍占前台。只请求一次正常的原生菜单切换；
                // 不对前台程序发 Escape，也不在后续用户操作时重试抢焦点。
                var requested = WinKeyHook.DismissNativeStartForTouch();
                DiagnosticLog.Write($"Touch launcher dismissal requested: {requested}.");
            }
        }
        catch (COMException) { /* Explorer 重启时保留原生行为。 */ }
    }

    internal static bool IsRecentTouch(int cursorFlags, uint input, uint keyboard, uint now) =>
        (cursorFlags & 2) != 0 && input != keyboard && unchecked(now - input) < 1500; // CURSOR_SUPPRESSED：触摸或笔。

    public void Dispose()
    {
        var hook = _hook;
        _hook = 0;
        if (hook != 0) UnhookWinEvent(hook);
        _settled.Stop();
        _settled.Tick -= CheckLauncher;
        if (_visibility is not null) Marshal.ReleaseComObject(_visibility);
        _visibility = null;
    }

    [ComImport, Guid("2246EA2D-CAEA-4444-A3C4-6DE827E44313"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAppVisibility
    {
        void GetAppVisibilityOnMonitor(nint monitor, out int mode);
        void IsLauncherVisible([MarshalAs(UnmanagedType.Bool)] out bool visible);
    }

    private delegate void WinEventProc(nint hook, uint eventId, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32")] private static extern nint SetWinEventHook(uint first, uint last, nint module,
        WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern bool GetCursorInfo(ref CursorInfo cursor);
    [DllImport("user32")] private static extern bool GetLastInputInfo(ref LastInput input);
    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo { public int Size, Flags; public nint Cursor; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Time; }
}

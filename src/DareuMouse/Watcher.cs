
using System.Runtime.InteropServices;
using System.Text;
using DareuMouse.Core;

namespace DareuMouse;

/// <summary>A change of DPI stage, from the mouse's button or a rule ("app" is the app whose rule did it).</summary>
internal sealed record StageChange(int Index, int Count, int Dpi, string App);

/// <summary>
/// What happens while the panel is closed, like mousewatch.py in corico.mouse:
/// a battery reading every 5 minutes for the history and the forecast, one
/// notice per discharge when it gets low, DPI per app, and a look at the
/// active stage every 3 seconds (one short request; nothing more while the
/// mouse sleeps) to show changes on screen.
/// </summary>
internal sealed class Watcher : IDisposable
{
    private const int TickMs = 3000;
    private const double BatteryEvery = 5 * 60;

    private readonly MouseService _service;
    private readonly ForegroundApp _foreground;
    private readonly SynchronizationContext _ui;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Lock _gate = new();
    private readonly DpiFollow _follow = new();
    private volatile bool _stop;

    private BatteryHistory _history;
    private DpiRules _rules;
    private string? _appliedApp;
    private int? _lastActive;
    private double _lastBattery;

    /// <summary>Raised on the UI thread.</summary>
    public event Action<StageChange>? StageChanged;

    /// <summary>Raised on the UI thread, once per discharge.</summary>
    public event Action<BatteryNotice>? LowBattery;

    /// <summary>Raised on the UI thread after a new battery reading.</summary>
    public event Action? HistoryChanged;

    /// <summary>Must be created on the UI thread (the foreground hook needs its message loop).</summary>
    public Watcher(MouseService service)
    {
        _service = service;
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _history = BatteryHistory.Parse(Store.Read(Store.HistoryFile));
        _rules = DpiRules.Parse(Store.Read(Store.RulesFile));
        _foreground = new ForegroundApp();
        _foreground.Changed += () => _wake.Set();
        _thread = new Thread(Run) { IsBackground = true, Name = "Dareu watcher", Priority = ThreadPriority.BelowNormal };
    }

    public void Start() => _thread.Start();

    /// <summary>The app you were last in (not this panel or the taskbar), as rules name it; "" for none.</summary>
    public string CurrentApp => _foreground.Current;

    public BatteryHistory History
    {
        get { lock (_gate) return BatteryHistory.Parse(_history.ToJson()); }
    }

    public IReadOnlyList<KeyValuePair<string, int>> Rules
    {
        get { lock (_gate) return _rules.All.ToList(); }
    }

    /// <summary>Sets an app's stage, or removes its rule with null, and saves.</summary>
    public void SetRule(string app, int? stage)
    {
        lock (_gate)
        {
            _rules.Set(app, stage);
            Store.Write(Store.RulesFile, _rules.ToJson());
            // Look at it again on the next tick, so a rule for the app you are in applies when you go back.
            if (app == _appliedApp && stage is null) _appliedApp = null;
        }
    }

    private void Run()
    {
        while (!_stop)
        {
            try { Tick(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0); }
            catch (Exception e) { Log.Write("watcher: " + e.Message); }
            _wake.WaitOne(TickMs);
        }
    }

    private void Tick(double now)
    {
        var wantBattery = now - _lastBattery >= BatteryEvery;
        var quick = _service.ReadQuick(wantBattery);
        if (quick is null)
        {
            _lastActive = null;   // asleep or unplugged: start fresh after
            return;
        }

        var active = quick.ActiveStage;
        int? want = null;
        var ruledApp = "";
        var app = _foreground.Current;
        // Only on a change of app: a stage picked by hand inside a ruled app stays until you leave it.
        if (app != _appliedApp)
        {
            lock (_gate)
            {
                want = _follow.Target(_rules, app, active);
                ruledApp = _rules.Contains(app) ? app : "";
                _appliedApp = app;
            }
        }
        if (want is int target && target != active && target < quick.Stages.Count && _service.TrySetActiveStage(target))
            active = target;
        if (_lastActive is not null && active != _lastActive)
        {
            var change = new StageChange(active, quick.Stages.Count, quick.Stages[active], want is not null ? ruledApp : "");
            _ui.Post(_ => StageChanged?.Invoke(change), null);
        }
        _lastActive = active;

        if (quick.Battery is int percent)
        {
            _lastBattery = now;
            BatteryNotice? notice;
            lock (_gate)
            {
                _history.Record(now, percent, quick.Charging);
                notice = _history.ShouldWarn();
                if (notice is not null) _history.Warned = true;
                Store.Write(Store.HistoryFile, _history.ToJson());
            }
            _ui.Post(_ =>
            {
                HistoryChanged?.Invoke();
                if (notice is not null) LowBattery?.Invoke(notice);
            }, null);
        }
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        _foreground.Dispose();
    }
}

/// <summary>Files in %LOCALAPPDATA%\DareuMouse, written whole so a crash never leaves half a file.</summary>
internal static class Store
{
    public const string HistoryFile = "battery.json";
    public const string RulesFile = "dpi-rules.json";

    public static string Folder { get; private set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DareuMouse");

    /// <summary>--demo keeps its simulated readings apart from the real ones.</summary>
    public static void UseDemoFolder() => Folder = Path.Combine(Folder, "demo");

    public static string? Read(string name)
    {
        try { return File.ReadAllText(Path.Combine(Folder, name)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static void Write(string name, string text)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, name);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"store {name}: {e.Message}");
        }
    }
}

/// <summary>A small log next to the data files, for what the watcher can't show.</summary>
internal static class Log
{
    public static void Write(string line)
    {
        try
        {
            Directory.CreateDirectory(Store.Folder);
            var path = Path.Combine(Store.Folder, "dareumouse.log");
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
        }
        catch { /* logging must never break the app */ }
    }
}

/// <summary>
/// Follows the foreground window and keeps the process name of the last real app.
/// The taskbar, the Start menu, this app's own panel and Windows Bar don't count,
/// so opening the panel from the tray doesn't look like leaving the app.
/// </summary>
internal sealed class ForegroundApp : IDisposable
{
    private const uint EventSystemForeground = 0x0003;
    private const uint WinEventOutOfContext = 0x0000;

    private static readonly HashSet<string> ShellClasses =
    [
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "XamlExplorerHostIslandWindow", "Progman", "WorkerW", "ForegroundStaging", "MultitaskingViewFrame", "TaskSwitcherWnd",
    ];

    private static readonly HashSet<string> ShellProcesses =
    [
        "shellexperiencehost", "startmenuexperiencehost", "searchhost", "searchapp", "lockapp", "textinputhost", "dareumouse",
    ];

    private readonly WinEventDelegate _callback;   // kept alive while the hook exists
    private readonly IntPtr _hook;
    private readonly int _ownPid = Environment.ProcessId;
    private readonly string _windowsBarFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Windows Bar");
    private volatile string _current = "";

    public event Action? Changed;

    public string Current => _current;

    public ForegroundApp()
    {
        _callback = OnEvent;
        _hook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, _callback, 0, 0, WinEventOutOfContext);
        Look(GetForegroundWindow());
    }

    private void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time) => Look(hwnd);

    private void Look(IntPtr hwnd)
    {
        var app = AppOf(hwnd);
        if (app is null || app == _current) return;
        _current = app;
        Changed?.Invoke();
    }

    /// <summary>The window's app as rules name it, or null when the window doesn't count.</summary>
    private string? AppOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        var cls = new StringBuilder(128);
        if (GetClassName(hwnd, cls, cls.Capacity) > 0 && ShellClasses.Contains(cls.ToString())) return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == _ownPid) return null;
        var path = ProcessPath(pid);
        if (path is null) return null;
        if (path.StartsWith(_windowsBarFolder, StringComparison.OrdinalIgnoreCase)) return null;
        var app = DpiRules.Normalize(Path.GetFileNameWithoutExtension(path));
        return app.Length == 0 || ShellProcesses.Contains(app) ? null : app;
    }

    private static string? ProcessPath(int pid)
    {
        var handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
    }

    private delegate void WinEventDelegate(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventDelegate callback, uint pid, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}

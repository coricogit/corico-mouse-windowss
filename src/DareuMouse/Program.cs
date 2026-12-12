using DareuMouse.Core;

namespace DareuMouse;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\DareuMouse.SingleInstance", out var first);
        if (!first)
        {
            MessageBox.Show(T.AlreadyRunning, "Dareu Mouse", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        // The watcher posts to the UI thread and its foreground hook needs this thread's message loop.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        if (args.Contains("--demo")) Store.UseDemoFolder();
        var service = args.Contains("--demo")
            ? DemoService()
            : new MouseService(WinHid.OpenDareuChannels);
        Application.Run(new TrayContext(service, startHidden: args.Contains("--tray")));
    }

    /// <summary>A simulated A950 for trying the panel without the hardware.</summary>
    private static MouseService DemoService()
    {
        var mouse = new SimulatedMouse(polling: 2000, stages: [400, 800, 1600, 3200, 6400], active: 1)
        {
            Battery = 40,
        };
        return new MouseService(() => [mouse]);
    }
}

/// <summary>Lives in the notification area. Left-click opens the panel; right-click shows the menu.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly PanelForm _panel;
    private readonly Watcher _watcher;
    private readonly StageOsd _osd = new();
    private readonly NotifyIcon _tray = new();
    private Icon? _icon;
    private readonly ToolStripMenuItem _themeMenu;

    public TrayContext(MouseService service, bool startHidden)
    {
        _watcher = new Watcher(service);
        _panel = new PanelForm(service, _watcher);
        var menu = new ContextMenuStrip();
        menu.Items.Add(T.Open, null, (_, _) => _panel.ShowPanel());
        menu.Items.Add(T.Refresh, null, async (_, _) => await _panel.RefreshAsync());
        _themeMenu = new ToolStripMenuItem(T.Theme);
        menu.Items.Add(_themeMenu);
        menu.Opening += (_, _) =>
        {
            // Rebuilt each time so the check mark follows a change made from the panel.
            _themeMenu.DropDownItems.Clear();
            PanelForm.FillThemeMenu(_themeMenu.DropDownItems, _panel.SetTheme);
        };
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T.Exit, null, (_, _) => ExitThread());
        _tray.ContextMenuStrip = menu;
        _tray.Text = "Dareu A950";
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _panel.Toggle(); };
        SetIcon(MouseState.Of(MouseStatus.Loading));
        _tray.Visible = true;

        _panel.StateChanged += OnState;
        _panel.ExitRequested += ExitThread;
        _panel.ThemeChanged += () => SetIcon(_panel.State);
        _ = _panel.Handle; // create the window so timers and callbacks have a thread to run on
        _watcher.StageChanged += OnStageChanged;
        _watcher.LowBattery += OnLowBattery;
        _watcher.HistoryChanged += _panel.OnHistoryChanged;
        _watcher.Start();
        if (startHidden) _ = _panel.RefreshAsync();
        else _panel.ShowPanel();
    }

    /// <summary>The stage changed from the mouse's button or a rule: show it on screen, like the OSD on Omarchy.</summary>
    private void OnStageChanged(StageChange change)
    {
        // With the panel open the change is already in front of you.
        if (!_panel.Visible)
        {
            var text = change.App.Length > 0 ? T.OsdApp(change.App, change.Dpi) : T.OsdStage(change.Dpi, change.Index + 1, change.Count);
            _osd.ShowChange(text, change.Index, change.Count);
        }
        _ = _panel.RefreshAsync();
    }

    /// <summary>Once per discharge: at 15 %, or earlier when the forecast says under 12 hours.</summary>
    private void OnLowBattery(BatteryNotice notice)
    {
        var body = notice.HoursLeft is double h && h > 0
            ? T.LowBatteryForecast(notice.Percent, Math.Max(1, (int)Math.Round(h)))
            : T.LowBattery(notice.Percent);
        _tray.ShowBalloonTip(8000, T.LowBatteryTitle, body, ToolTipIcon.Warning);
    }

    private void OnState(MouseState state)
    {
        SetIcon(state);
        var text = state.Status switch
        {
            MouseStatus.Ok => $"Dareu A950 · {state.Battery} %{(state.Charging ? " ⚡" : "")} · "
                + $"{state.Stages[state.ActiveStage]:N0} DPI · {state.Polling:N0} Hz",
            MouseStatus.Asleep => "Dareu A950 · " + T.Asleep,
            MouseStatus.NoDevice => "Dareu A950 · " + T.NoDevice,
            _ => "Dareu A950",
        };
        _tray.Text = text.Length > 127 ? text[..127] : text;
    }

    private void SetIcon(MouseState state)
    {
        var size = SystemInformation.SmallIconSize.Width;
        var icon = TrayIcon.Draw(Theme.Kind, state.Battery, state.Status == MouseStatus.Ok, state.Charging, Math.Max(16, size));
        _tray.Icon = icon;
        _icon?.Dispose();
        _icon = icon;
    }

    protected override void ExitThreadCore()
    {
        _watcher.Dispose();
        _osd.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _icon?.Dispose();
        _panel.Dispose();
        base.ExitThreadCore();
    }
}

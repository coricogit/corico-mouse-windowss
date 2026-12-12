using DareuMouse.Core;

namespace DareuMouse.Tests;

/// <summary>The same cases as tests/test_mousewatch.py in corico.mouse, so both versions agree.</summary>
public class WatchTests
{
    private const double H = 3600;
    private const double Now = 1_000_000;

    private static List<BatterySample> Discharge(int startPct, int hours, double perHour, bool chargingBefore = true)
    {
        var samples = new List<BatterySample>();
        if (chargingBefore) samples.Add(new(Now - (hours + 1) * H, 100, true));
        for (var h = hours; h >= 0; h--)
            samples.Add(new(Now - h * H, (int)(startPct - (hours - h) * perHour), false));
        return samples;
    }

    private static BatteryHistory HistoryOf(IEnumerable<BatterySample> samples)
    {
        var history = new BatteryHistory();
        foreach (var s in samples) history.Record(s.Time, s.Percent, s.Charging);
        history.Warned = false;
        return history;
    }

    [Fact]
    public void Forecast_goes_by_the_pace_since_the_last_charge()
    {
        Assert.Equal(new BatteryForecast(90.0, 24.0), BatteryHistory.Forecast(Discharge(100, 10, 1)));
    }

    [Fact]
    public void Forecast_waits_for_enough_readings()
    {
        Assert.Null(BatteryHistory.Forecast(Discharge(100, 2, 1)));     // under 3 hours
        Assert.Null(BatteryHistory.Forecast(Discharge(100, 10, 0.2)));  // under 3 points
        Assert.Null(BatteryHistory.Forecast([]));
    }

    [Fact]
    public void No_forecast_while_charging()
    {
        Assert.Null(BatteryHistory.Forecast([.. Discharge(100, 10, 1), new(Now + 60, 92, true)]));
    }

    [Fact]
    public void A_charge_without_the_flag_starts_over()
    {
        Assert.Null(BatteryHistory.Forecast([.. Discharge(50, 10, 1, chargingBefore: false), new(Now + H, 95, false)]));
    }

    [Fact]
    public void Warns_once_per_discharge()
    {
        var h = new BatteryHistory();
        h.Record(Now, 14, false);
        Assert.Equal(14, h.ShouldWarn()!.Percent);
        h.Warned = true;
        h.Record(Now + 60, 13, false);
        Assert.Null(h.ShouldWarn());
        h.Record(Now + 120, 20, true);   // charging clears it
        Assert.False(h.Warned);
    }

    [Fact]
    public void Warns_early_when_the_forecast_is_short()
    {
        var notice = HistoryOf(Discharge(40, 10, 3)).ShouldWarn();
        Assert.Equal(10, notice!.Percent);
        Assert.NotNull(notice.HoursLeft);
        Assert.Null(HistoryOf(Discharge(100, 10, 1)).ShouldWarn());
    }

    [Fact]
    public void History_is_checked_and_trimmed()
    {
        var h = BatteryHistory.Parse("""{"samples": [[1, 50, false], ["x", 1, false], [2, 101, false]], "warned": "yes"}""");
        Assert.Equal([new BatterySample(1, 50, false)], h.Samples);
        Assert.False(h.Warned);
        var later = 15 * 86400.0;   // past the 14 days the history keeps
        h.Record(later, 40, false);
        Assert.Equal([new BatterySample(later, 40, false)], h.Samples);
    }

    [Fact]
    public void History_survives_a_round_trip_and_bad_files()
    {
        var h = HistoryOf(Discharge(80, 5, 2));
        h.Warned = true;
        var back = BatteryHistory.Parse(h.ToJson());
        Assert.Equal(h.Samples, back.Samples);
        Assert.True(back.Warned);
        Assert.Empty(BatteryHistory.Parse("not json").Samples);
        Assert.Empty(BatteryHistory.Parse(null).Samples);
    }

    [Fact]
    public void Hourly_keeps_one_point_an_hour()
    {
        var h = HistoryOf([new(Now - 8 * 86400, 90, false), new(Now - 100, 50, false), new(Now - 50, 49, false)]);
        var hourly = h.Hourly(Now);
        Assert.Single(hourly);
        Assert.Equal(49, hourly[0].Percent);
    }

    [Fact]
    public void Follow_returns_to_the_stage_you_had()
    {
        var rules = DpiRules.Parse("""{"rules": {"krita": 0, "game": 4}}""");
        var f = new DpiFollow();
        Assert.Null(f.Target(rules, "kitty", 2));
        Assert.Equal(0, f.Target(rules, "krita", 2));
        Assert.Equal(4, f.Target(rules, "game", 0));     // straight to another ruled app
        Assert.Equal(2, f.Target(rules, "kitty", 4));    // back to before the first
        Assert.Null(f.Target(rules, "firefox", 2));
    }

    [Fact]
    public void Rules_are_checked()
    {
        var rules = DpiRules.Parse("""{"rules": {"ok": 1, "no way": 1, "x": 9, "y": "1"}}""");
        Assert.Equal([new KeyValuePair<string, int>("ok", 1)], rules.All);
        rules.Set("krita", 2);
        rules.Set("ok", null);
        Assert.Equal("""{"rules":{"krita":2}}""", rules.ToJson());
        Assert.Throws<ArgumentException>(() => rules.Set("no way", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => rules.Set("krita", 5));
        for (var i = 0; rules.Count < DpiRules.MaxRules; i++) rules.Set($"app{i}", 0);
        Assert.Throws<InvalidOperationException>(() => rules.Set("one-more", 0));
    }

    [Theory]
    [InlineData("Krita.exe", "krita")]
    [InlineData("chrome", "chrome")]
    [InlineData("My App.exe", "")]
    [InlineData(null, "")]
    public void Process_names_become_rule_names(string? process, string expected)
    {
        Assert.Equal(expected, DpiRules.Normalize(process));
    }

    [Fact]
    public void Dpi_slider_is_logarithmic()
    {
        Assert.Equal(0, DpiScale.ToSlider(Protocol.DpiMin));
        Assert.Equal(DpiScale.Positions, DpiScale.ToSlider(Protocol.DpiMax));
        Assert.Equal(Protocol.DpiMax, DpiScale.FromSlider(DpiScale.Positions));
        // 400 to 3200 DPI take more of the travel than the rest put together.
        Assert.True(DpiScale.ToSlider(3200) - DpiScale.ToSlider(400) > 350);
        foreach (var dpi in new[] { 100, 400, 800, 1600, 3200, 26000 })
            Assert.Equal(dpi, DpiScale.FromSlider(DpiScale.ToSlider(dpi)));
    }

    [Fact]
    public void Polling_impact_matches_the_omarchy_panel()
    {
        Assert.Equal(PollingImpact.Eco, Polling.Impact(250));
        Assert.Equal(PollingImpact.Extended, Polling.Impact(500));
        Assert.Equal(PollingImpact.Balanced, Polling.Impact(1000));
        Assert.Equal(PollingImpact.High, Polling.Impact(4000));
    }

    [Fact]
    public void Quick_read_gives_stages_and_battery()
    {
        var mouse = new SimulatedMouse { Battery = 70 };
        var service = new MouseService(() => [mouse]);
        var quick = service.ReadQuick(withBattery: true)!;
        Assert.Equal(1, quick.ActiveStage);
        Assert.Equal(70, quick.Battery);
        Assert.Null(service.ReadQuick(withBattery: false)!.Battery);
        Assert.True(service.TrySetActiveStage(3));
        Assert.Equal(3, service.ReadQuick(withBattery: false)!.ActiveStage);
        mouse.Online = false;
        Assert.Null(service.ReadQuick(withBattery: false));
        Assert.False(service.TrySetActiveStage(0));
    }
}

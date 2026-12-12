using System.Text.Json.Nodes;

namespace DareuMouse.Core;

/// <summary>One battery reading: Unix time in seconds, percent and whether it was charging.</summary>
public readonly record struct BatterySample(double Time, int Percent, bool Charging);

/// <summary>How long the battery lasts at the pace since it was last charged.</summary>
public sealed record BatteryForecast(double HoursLeft, double PerDay);

/// <summary>The low-battery notice to give: the percent, and the hours left when the forecast knows them.</summary>
public sealed record BatteryNotice(int Percent, double? HoursLeft);

/// <summary>
/// Battery readings over the last two weeks and the forecast drawn from them.
/// Same rules as mousewatch.py in corico.mouse (Omarchy), so both versions
/// predict the same.
/// </summary>
public sealed class BatteryHistory
{
    public const double HistorySeconds = 14 * 86400;
    public const int MaxSamples = 5000;
    public const int LowPercent = 15;
    public const double LowHours = 12;
    public const double MinForecastSeconds = 3 * 3600;
    public const int MinForecastDrop = 3;

    public IReadOnlyList<BatterySample> Samples { get; private set; } = [];

    /// <summary>The low-battery notice was already given during this discharge.</summary>
    public bool Warned { get; set; }

    /// <summary>Adds a reading, drops the old ones, and lets a charge clear the notice for the next discharge.</summary>
    public void Record(double now, int percent, bool charging)
    {
        var samples = Samples.Where(s => now - s.Time <= HistorySeconds).ToList();
        samples.Add(new BatterySample(now, percent, charging));
        Samples = samples.TakeLast(MaxSamples).ToList();
        Warned = Warned && !charging;
    }

    /// <summary>The forecast at the pace since the last charge, or null while there is too little to go on.</summary>
    public static BatteryForecast? Forecast(IReadOnlyList<BatterySample> samples)
    {
        if (samples.Count == 0 || samples[^1].Charging) return null;
        var run = new List<BatterySample>();
        for (var i = samples.Count - 1; i >= 0; i--)
        {
            var s = samples[i];
            // Charging, or a lower reading before a higher one: that was before the last charge.
            if (s.Charging || (run.Count > 0 && s.Percent < run[^1].Percent)) break;
            run.Add(s);
        }
        run.Reverse();
        var first = run[0];
        var last = run[^1];
        var span = last.Time - first.Time;
        var drop = first.Percent - last.Percent;
        if (span < MinForecastSeconds || drop < MinForecastDrop) return null;
        var perHour = drop / (span / 3600);
        return new BatteryForecast(Math.Round(last.Percent / perHour, 1), Math.Round(perHour * 24, 1));
    }

    public BatteryForecast? Forecast() => Forecast(Samples);

    /// <summary>The notice to give now, once per discharge: at 15 % or when the forecast is under 12 hours.</summary>
    public BatteryNotice? ShouldWarn()
    {
        if (Warned || Samples.Count == 0) return null;
        var last = Samples[^1];
        if (last.Charging) return null;
        var ahead = Forecast();
        if (last.Percent <= LowPercent || (ahead is not null && ahead.HoursLeft <= LowHours))
            return new BatteryNotice(last.Percent, ahead?.HoursLeft);
        return null;
    }

    /// <summary>One reading an hour over the last days, for the chart.</summary>
    public IReadOnlyList<BatterySample> Hourly(double now, int days = 7)
    {
        var byHour = new SortedDictionary<long, BatterySample>();
        foreach (var s in Samples)
            if (now - s.Time <= days * 86400)
            {
                var hour = (long)Math.Floor(s.Time / 3600);
                byHour[hour] = s with { Time = hour * 3600 };
            }
        return byHour.Values.ToList();
    }

    // ---------- File format: {"samples": [[time, percent, charging], ...], "warned": bool} ----------

    public static BatteryHistory Parse(string? json)
    {
        var history = new BatteryHistory();
        try
        {
            if (JsonNode.Parse(json ?? "") is not JsonObject root) return history;
            var samples = new List<BatterySample>();
            if (root["samples"] is JsonArray array)
                foreach (var item in array)
                {
                    if (item is not JsonArray { Count: 3 } s) continue;
                    try
                    {
                        var t = s[0]!.GetValue<double>();
                        var p = s[1]!.GetValue<int>();
                        var c = s[2]!.GetValue<bool>();
                        if (p is >= 0 and <= 100) samples.Add(new BatterySample(t, p, c));
                    }
                    catch (Exception e) when (e is InvalidOperationException or FormatException or NullReferenceException) { }
                }
            history.Samples = samples.TakeLast(MaxSamples).ToList();
            history.Warned = root["warned"] is JsonValue w && w.TryGetValue<bool>(out var warned) && warned;
        }
        catch (System.Text.Json.JsonException) { }
        return history;
    }

    public string ToJson()
    {
        var samples = new JsonArray();
        foreach (var s in Samples) samples.Add(new JsonArray(Math.Round(s.Time, 3), s.Percent, s.Charging));
        return new JsonObject { ["samples"] = samples, ["warned"] = Warned }.ToJsonString();
    }
}

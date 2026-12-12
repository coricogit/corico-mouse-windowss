using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DareuMouse.Core;

/// <summary>
/// DPI stage per app: going into an app with a rule switches the mouse to its
/// stage. On Windows an app is its process name, lower case and without
/// ".exe" ("krita", "chrome").
/// </summary>
public sealed partial class DpiRules
{
    public const int MaxRules = 40;

    [GeneratedRegex(@"^[A-Za-z0-9._\-]{1,80}$")]
    private static partial Regex AppPattern();

    private readonly List<KeyValuePair<string, int>> _rules = [];

    public IReadOnlyList<KeyValuePair<string, int>> All => _rules;

    public int Count => _rules.Count;

    public static bool IsValidApp(string? app) => app is not null && AppPattern().IsMatch(app);

    /// <summary>A process name as rules use it: lower case, no ".exe", or "" when it can't be one.</summary>
    public static string Normalize(string? processName)
    {
        var name = (processName ?? "").Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        name = name.ToLowerInvariant();
        return IsValidApp(name) ? name : "";
    }

    public bool TryGet(string app, out int stage)
    {
        foreach (var (k, v) in _rules)
            if (k == app) { stage = v; return true; }
        stage = -1;
        return false;
    }

    public bool Contains(string app) => TryGet(app, out _);

    /// <summary>Sets the stage for an app, or removes its rule with a null stage.</summary>
    public void Set(string app, int? stage)
    {
        if (!IsValidApp(app)) throw new ArgumentException("Bad app name.", nameof(app));
        var index = _rules.FindIndex(r => r.Key == app);
        if (stage is null)
        {
            if (index >= 0) _rules.RemoveAt(index);
            return;
        }
        if (stage < 0 || stage >= Protocol.MaxStages) throw new ArgumentOutOfRangeException(nameof(stage), "No such DPI stage.");
        if (index >= 0) _rules[index] = new(app, stage.Value);
        else if (_rules.Count >= MaxRules) throw new InvalidOperationException($"At most {MaxRules} rules.");
        else _rules.Add(new(app, stage.Value));
    }

    // ---------- File format: {"rules": {"krita": 0, "cs2": 3}} ----------

    public static DpiRules Parse(string? json)
    {
        var rules = new DpiRules();
        try
        {
            if (JsonNode.Parse(json ?? "") is JsonObject root && root["rules"] is JsonObject map)
                foreach (var (app, node) in map)
                {
                    if (rules.Count >= MaxRules) break;
                    if (IsValidApp(app) && node is JsonValue v && v.TryGetValue<int>(out var stage)
                        && stage >= 0 && stage < Protocol.MaxStages)
                        rules._rules.Add(new(app, stage));
                }
        }
        catch (System.Text.Json.JsonException) { }
        return rules;
    }

    public string ToJson()
    {
        var map = new JsonObject();
        foreach (var (app, stage) in _rules) map[app] = stage;
        return new JsonObject { ["rules"] = map }.ToJsonString();
    }
}

/// <summary>
/// Which stage the mouse should be on as the active app changes. Leaving the
/// apps with rules goes back to the stage you had before the first of them;
/// a stage picked by hand inside one stays until you leave.
/// </summary>
public sealed class DpiFollow
{
    /// <summary>The stage to return to; null outside apps with rules.</summary>
    public int? Base { get; private set; }

    /// <summary>The stage to switch to for this change of app, or null to leave the mouse alone.</summary>
    public int? Target(DpiRules rules, string app, int active)
    {
        if (rules.TryGet(app, out var stage))
        {
            Base ??= active;
            return stage;
        }
        if (Base is int back)
        {
            Base = null;
            return back;
        }
        return null;
    }
}

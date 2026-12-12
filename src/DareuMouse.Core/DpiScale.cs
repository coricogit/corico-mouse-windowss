namespace DareuMouse.Core;

/// <summary>
/// The DPI slider on a logarithmic scale (positions 0 to 1000), so the usual
/// 400 to 3200 DPI get most of its travel and it still reaches 26 000.
/// </summary>
public static class DpiScale
{
    public const int Positions = 1000;

    private static double Lo => Math.Max(50, Protocol.DpiMin);
    private static double Hi => Math.Max(Lo * 2, Protocol.DpiMax);

    public static int ToSlider(int dpi)
    {
        var clamped = Math.Clamp(dpi, Lo, Hi);
        return (int)Math.Round(Positions * Math.Log(clamped / Lo) / Math.Log(Hi / Lo));
    }

    public static int FromSlider(int position)
    {
        var fraction = Math.Clamp(position / (double)Positions, 0, 1);
        var raw = Lo * Math.Pow(Hi / Lo, fraction);
        return Protocol.ClampDpi((int)Math.Round(raw / Protocol.DpiStep) * Protocol.DpiStep);
    }
}

/// <summary>What a polling rate costs in battery, as the Omarchy panel says it.</summary>
public enum PollingImpact { Eco, Extended, Balanced, High }

public static class Polling
{
    public static PollingImpact Impact(int hz) => hz switch
    {
        >= 2000 => PollingImpact.High,
        >= 1000 => PollingImpact.Balanced,
        >= 500 => PollingImpact.Extended,
        _ => PollingImpact.Eco,
    };
}

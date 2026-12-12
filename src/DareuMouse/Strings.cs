using System.Globalization;

namespace DareuMouse;

/// <summary>Interface text in Spanish or English, following the Windows display language.</summary>
internal static class T
{
    private static readonly bool Es = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es";

    private static string S(string es, string en) => Es ? es : en;

    public static string Title => "Dareu A950";
    public static string Wireless => S("2.4G", "2.4G");
    public static string Wired => S("Cable", "Wired");
    public static string Charging => S("cargando", "charging");
    public static string Loading => S("Buscando el mouse…", "Looking for the mouse…");
    public static string Asleep => S("El mouse está dormido. Muévelo para despertarlo.", "The mouse is asleep. Move it to wake it up.");
    public static string NoDevice => S("No se encontró el receptor Dareu. Conéctalo o conecta el mouse por cable.", "Dareu receiver not found. Plug it in, or connect the mouse with its cable.");
    public static string ErrorPrefix => S("Error: ", "Error: ");
    public static string Dpi => "DPI";
    public static string DpiHint => S("Clic: usar · Clic derecho: editar", "Click: use · Right-click: edit");
    public static string EditingStage(int stage) => S($"Editando el nivel {stage}", $"Editing stage {stage}");
    public static string Polling => S("Polling · Hz", "Polling rate · Hz");
    public static string PollingWarning => S("Por encima de 1000 Hz la batería dura varias veces menos.", "Above 1000 Hz the battery drains several times faster.");
    public static string WiredPollingNote => S("Por cable el máximo es 1000 Hz.", "Over the cable the maximum is 1000 Hz.");
    public static string Pointer => S("Puntero de Windows", "Windows pointer");
    public static string Speed => S("Velocidad", "Speed");
    public static string SpeedNeutral => S("1:1, sin escalar", "1:1, no scaling");
    public static string SpeedHint => S("Clic derecho: volver a 10", "Right-click: back to 10");
    public static string NoAccel => S("Sin aceleración", "No acceleration");
    public static string PointerNote => S("Desactiva «Mejorar precisión del puntero». Aplica a todos los mouse.", "Turns off \"Enhance pointer precision\". Applies to every mouse.");
    public static string StartWithWindows => S("Iniciar con Windows", "Start with Windows");
    public static string Open => S("Abrir", "Open");
    public static string Refresh => S("Actualizar", "Refresh");
    public static string CopyDiagnostics => S("Copiar diagnóstico", "Copy diagnostics");
    public static string Copied => S("Diagnóstico copiado al portapapeles.", "Diagnostics copied to the clipboard.");
    public static string Exit => S("Salir", "Exit");
    public static string AlreadyRunning => S("Dareu Mouse ya está abierto en la bandeja del sistema.", "Dareu Mouse is already running in the system tray.");
    public static string Theme => S("Tema", "Theme");
    public static string ThemeName(ThemeKind kind) => kind switch
    {
        ThemeKind.Fluent => "Windows 11",
        ThemeKind.Cards => S("Tarjetas", "Cards"),
        ThemeKind.Compact => S("Compacto", "Compact"),
        _ => "Pixel art",
    };
    public static string More => S("Más ajustes", "More settings");
    public static string Less => S("Menos ajustes", "Fewer settings");
    public static string StageOf(int stage, int count) => S($"Nivel {stage} de {count}", $"Stage {stage} of {count}");
    public static string PreviousStage => S("Nivel de DPI anterior", "Previous DPI stage");
    public static string NextStage => S("Siguiente nivel de DPI", "Next DPI stage");
    public static string PointerSpeed => S("Velocidad del puntero", "Pointer speed");
    public static string PointerSummary(int speed, bool noAccel) =>
        S($"Velocidad {speed} · {(noAccel ? "sin aceleración" : "con aceleración")}", $"Speed {speed} · {(noAccel ? "no acceleration" : "acceleration on")}");
    public static string ExactDpi => S("DPI exacto", "Exact DPI");
    public static string TileAccel => S("Sin acel.", "No accel");
    public static string TileAccelCaption => S("Aceleración", "Acceleration");
    public static string TileStartup => S("Inicio", "Startup");
    public static string TileStartupCaption => S("Con Windows", "With Windows");
    public static string TileCopy => S("Copiar", "Copy");
    public static string TileCopyCaption => S("Diagnóstico", "Diagnostics");
    public static string LowBatteryTitle => S("Batería baja", "Low battery");
    public static string LowBattery(int percent) => S($"Al mouse le queda {percent} %. Conéctalo para cargarlo.", $"The mouse has {percent}% left. Plug it in to charge.");
    public static string LowBatteryForecast(int percent, int hours) => S(
        $"Queda {percent} %, unas {hours} h al ritmo de esta carga. Conéctalo para cargarlo.",
        $"{percent}% left, about {hours} h at this charge's pace. Plug it in to charge.");

    // Battery forecast, as the Omarchy panel says it.
    public static string BatteryLeft(double hoursLeft)
    {
        var h = Math.Max(1, (int)Math.Round(hoursLeft));
        if (h >= 48)
        {
            var d = (int)Math.Round(h / 24.0);
            return S($"Unos {d} días más", $"About {d} days more");
        }
        return S($"Unas {h} h más", $"About {h} h more");
    }
    public static string BatteryPerDay(double perDay) => S(
        $"al ritmo de esta carga · unos {Math.Round(perDay):0} % al día",
        $"at this charge's pace · about {Math.Round(perDay):0}% a day");
    public static string BatteryLearning => S(
        "Aprendiendo cuánto dura: hacen falta unas horas sin cargarlo.",
        "Learning how long it lasts: it needs a few hours off the charger.");

    // DPI per app.
    public static string Rules => S("DPI por app", "DPI per app");
    public static string RuleItem(string app, int dpi) => $"{app} · {dpi:N0} DPI";
    public static string RuleAdd(string app, int dpi) => S($"+  {dpi:N0} DPI en {app}", $"+  {dpi:N0} DPI in {app}");
    public static string RulesHint => S("Clic cambia el nivel DPI de esa app · clic derecho la quita.", "Click a rule to cycle its DPI stage · right-click to remove.");
    public static string RulesEmpty => S(
        "Elige un nivel y añádelo para la app en la que estás: el mouse cambiará a él ahí y volverá al salir.",
        "Pick a stage and add it for the app you're in: the mouse switches to it there and back when you leave.");

    // On-screen notice when the stage changes.
    public static string OsdStage(int dpi, int stage, int count) => $"{dpi:N0} DPI · {stage}/{count}";
    public static string OsdApp(string app, int dpi) => $"{(app.Length > 14 ? app[..14] : app)} · {dpi:N0} DPI";

    // Advanced: what is set once and left alone.
    public static string Advanced => S("Avanzado", "Advanced");
    public static string AdvancedSummary(int hz, int speed, bool noAccel) =>
        (hz > 0 ? $"{hz:N0} Hz · " : "") + S($"velocidad {speed} · {(noAccel ? "sin aceleración" : "con aceleración")}",
                                             $"speed {speed} · {(noAccel ? "no acceleration" : "acceleration")}");
    public static string Impact(DareuMouse.Core.PollingImpact impact) => impact switch
    {
        DareuMouse.Core.PollingImpact.High => S("Alto consumo de batería", "High battery drain"),
        DareuMouse.Core.PollingImpact.Balanced => S("Equilibrado", "Balanced"),
        DareuMouse.Core.PollingImpact.Extended => S("Batería extendida", "Extended battery"),
        _ => S("Batería máxima (eco)", "Maximum battery (eco)"),
    };
}

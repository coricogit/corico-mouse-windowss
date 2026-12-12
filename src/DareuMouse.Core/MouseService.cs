namespace DareuMouse.Core;

public enum MouseStatus { Loading, Ok, Asleep, NoDevice, Error }

public sealed record MouseState(
    MouseStatus Status,
    bool Wired,
    int Battery,
    bool Charging,
    int Polling,
    IReadOnlyList<int> PollingOptions,
    IReadOnlyList<int> Stages,
    int ActiveStage,
    string? Error)
{
    public static MouseState Of(MouseStatus status, string? error = null) =>
        new(status, false, 0, false, 0, [], [], -1, error);
}

/// <summary>Stages, the active stage and, when read, the battery.</summary>
public sealed record QuickState(IReadOnlyList<int> Stages, int ActiveStage, int? Battery, bool Charging);

/// <summary>
/// Opens the Dareu command channel for each operation and closes it afterwards,
/// so unplugging the receiver or switching to the cable never leaves a stale
/// handle behind. Operations run one at a time.
/// </summary>
public sealed class MouseService(Func<IReadOnlyList<IHidChannel>> openChannels)
{
    private readonly Lock _gate = new();

    public MouseState ReadState() => Run(client => client.ReadState());

    public MouseState SetPolling(int hz) => Run(client => { client.SetPolling(hz); return client.ReadState(); });

    public MouseState SetActiveStage(int stage) => Run(client => { client.SetActiveStage(stage); return client.ReadState(); });

    public MouseState SetStageDpi(int stage, int dpi) => Run(client => { client.SetStageDpi(stage, dpi); return client.ReadState(); });

    /// <summary>
    /// The short look the background watcher takes every few seconds: the stages and the active one,
    /// and the battery when asked. Null while the mouse is asleep, missing or not answering.
    /// </summary>
    public QuickState? ReadQuick(bool withBattery) => Run<QuickState?>(client =>
    {
        client.EnsureOnline();
        var dpi = client.ReadDpi();
        if (!withBattery) return new QuickState(dpi.Stages, dpi.ActiveStage, null, false);
        var (battery, charging) = client.ReadBattery();
        return new QuickState(dpi.Stages, dpi.ActiveStage, battery, charging);
    }, (_, _) => null, (_, _) => null);

    /// <summary>Switches the active stage without reading the rest of the state.</summary>
    public bool TrySetActiveStage(int stage) =>
        Run(client => { client.SetActiveStage(stage); return true; }, (_, _) => false, (_, _) => false);

    private MouseState Run(Func<MouseClient, MouseState> operation) =>
        Run(operation, (status, error) => MouseState.Of(status, error), (client, e) => client.ReadState() with { Error = e.Message });

    private T Run<T>(Func<MouseClient, T> operation, Func<MouseStatus, string?, T> fail, Func<MouseClient, MouseException, T> rejected)
    {
        lock (_gate)
        {
            IReadOnlyList<IHidChannel> channels;
            try
            {
                channels = openChannels();
            }
            catch (Exception e)
            {
                return fail(MouseStatus.Error, e.Message);
            }

            var clients = channels
                // With the cable plugged in, talk to the mouse directly first.
                .OrderBy(c => c.ProductId == Protocol.WiredProductId ? 0 : 1)
                .Select(c => new MouseClient(c))
                .ToList();
            try
            {
                if (clients.Count == 0) return fail(MouseStatus.NoDevice, null);
                var sawAsleep = false;
                string? lastError = null;
                foreach (var client in clients)
                {
                    try
                    {
                        if (!client.IsOnline()) { sawAsleep = true; continue; }
                        return operation(client);
                    }
                    catch (MouseException e) when (e.Code == "asleep")
                    {
                        sawAsleep = true;
                    }
                    catch (MouseException e) when (e.Code == "rejected")
                    {
                        // The mouse answered but refused the change: report its current state with the reason.
                        try { return rejected(client, e); }
                        catch (Exception inner) { lastError = inner.Message; }
                    }
                    catch (Exception e)
                    {
                        lastError = e.Message;
                    }
                }
                if (lastError is not null) return fail(MouseStatus.Error, lastError);
                return fail(sawAsleep ? MouseStatus.Asleep : MouseStatus.NoDevice, null);
            }
            finally
            {
                foreach (var client in clients) client.Dispose();
            }
        }
    }
}

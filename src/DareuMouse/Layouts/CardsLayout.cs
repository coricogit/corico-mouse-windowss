using DareuMouse.Core;

namespace DareuMouse;

/// <summary>Cards: battery ring, the DPI on a dial with − and +, and what is set once folded under Advanced.</summary>
internal sealed partial class PanelForm
{
    private Control BuildCards()
    {
        var w = Width340;
        var column = Column(w);
        var pad = Px(16);
        var gap = Px(10);
        var inner = w - pad * 2;

        // Header: battery ring, name and connection; how long the battery lasts under them.
        var ring = new BatteryRing { Size = new Size(Px(64), Px(64)), Margin = new Padding(0, 0, Px(14), 0) };
        var title = NewLabel(Theme.Title, Theme.Text);
        title.Text = T.Title;
        _subtitle.Margin = new Padding(0, Px(4), 0, 0);
        var names = Column();
        names.Controls.Add(title);
        names.Controls.Add(_subtitle);
        var header = Line(w, ring, names);
        header.Margin = new Padding(Px(4), 0, 0, 0);
        column.Controls.Add(header);
        var batteryBlock = BatteryBlock(w - Px(8));
        batteryBlock.Margin = new Padding(Px(4), Px(8), 0, Px(4));
        column.Controls.Add(batteryBlock);
        column.Controls.Add(_status);

        // DPI card: the dial between − and +, stage pills, exact value.
        var dpi = new Card(w, pad) { Margin = new Padding(0, Px(8), 0, 0) };
        var dpiTitle = NewLabel(Theme.Section, Theme.Muted);
        dpiTitle.Text = T.Dpi;
        var stageInfo = NewLabel(Theme.Small, Theme.Muted);
        stageInfo.Anchor = AnchorStyles.Right;
        dpi.Controls.Add(Line(inner, dpiTitle, Spacer(), stageInfo));

        var minus = RoundButton("−", T.PreviousStage, () => StepStageAsync(-1));
        var plus = RoundButton("+", T.NextStage, () => StepStageAsync(1));
        var dial = Dial(inner - Px(44) * 2, height: 92, background: Theme.Surface);
        dial.Anchor = AnchorStyles.None;
        dial.Margin = Padding.Empty;
        var bigRow = new TableLayoutPanel { ColumnCount = 3, MinimumSize = new Size(inner, 0), MaximumSize = new Size(inner, 0), AutoSize = true, Margin = new Padding(0, Px(4), 0, Px(8)), BackColor = Color.Transparent };
        bigRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bigRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bigRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        minus.Anchor = plus.Anchor = AnchorStyles.Bottom;
        bigRow.Controls.Add(minus, 0, 0);
        bigRow.Controls.Add(dial, 1, 0);
        bigRow.Controls.Add(plus, 2, 0);
        dpi.Controls.Add(bigRow);

        SizeRow(_stagePills, inner, Px(36));
        dpi.Controls.Add(_stagePills);
        dpi.Controls.Add(_editLabel);
        _dpiSlider.BackColor = Theme.Surface;
        _dpiSlider.Margin = new Padding(0, Px(8), Px(10), 0);
        _dpiBox.Margin = new Padding(0, Px(8), 0, 0);
        dpi.Controls.Add(Line(inner, _dpiSlider, _dpiBox));
        _mouseOnly.Add(dpi);
        column.Controls.Add(dpi);

        // DPI per app.
        var rules = new Card(w, pad) { Margin = new Padding(0, gap, 0, 0), Visible = _watcher is not null };
        _rules.BackColor = Theme.Surface;
        rules.Controls.Add(RulesBlock(inner, top: 0));
        if (_watcher is not null) _mouseOnly.Add(rules);
        column.Controls.Add(rules);

        // Advanced: polling rate and the Windows pointer, one line that opens.
        var advancedCard = new Card(w, pad) { Margin = new Padding(0, gap, 0, 0) };
        var body = Column(inner);
        _advancedSummary.BackColor = Theme.Surface;
        advancedCard.Controls.Add(AdvancedFold(inner, body, top: 0));
        advancedCard.Controls.Add(body);

        var polling = Column(inner);
        polling.Controls.Add(SectionHeader(T.Polling, null, inner, top: 12, hintControl: _pollingImpact));
        SizeRow(_pollingPills, inner, Px(36));
        _pollingPills.BackColor = Theme.Track;
        polling.Controls.Add(_pollingPills);
        _pollingNote.MaximumSize = new Size(inner, 0);
        polling.Controls.Add(_pollingNote);
        _mouseOnly.Add(polling);
        body.Controls.Add(polling);

        body.Controls.Add(SectionHeader(T.Pointer, T.SpeedHint, inner, top: 14));
        var speedLabel = NewLabel(Theme.Body, Theme.Text);
        speedLabel.Text = T.Speed;
        speedLabel.Margin = new Padding(0, 0, Px(10), 0);
        _speedSlider.BackColor = Theme.Surface;
        _speedValue.Margin = new Padding(Px(8), 0, 0, 0);
        body.Controls.Add(Line(inner, speedLabel, _speedSlider, _speedValue));
        _noAccel.BackColor = Theme.Surface;
        _noAccel.Width = inner;
        _noAccel.Margin = new Padding(0, Px(6), 0, 0);
        body.Controls.Add(_noAccel);
        var note = Note(T.PointerNote, inner - Px(24));
        note.Margin = new Padding(Px(24), 0, 0, 0);
        body.Controls.Add(note);
        column.Controls.Add(advancedCard);

        var footer = Footer(w - Px(8));
        footer.Margin = new Padding(Px(4), Px(12), 0, 0);
        column.Controls.Add(footer);

        _renderTheme = () =>
        {
            var s = _state;
            var ok = s.Status == MouseStatus.Ok;
            ring.Known = ok;
            ring.Battery = ok ? s.Battery : 0;
            ring.Charging = ok && s.Charging;
            ring.Invalidate();
            if (ok) stageInfo.Text = T.StageOf(ShownStage + 1, s.Stages.Count);
        };
        return column;
    }

    private Pill RoundButton(string text, string name, Func<Task> action)
    {
        var button = new Pill
        {
            Text = text, Outlined = true, Width = Px(44), Height = Px(44), Font = Theme.Title,
            BackColor = Theme.Surface, AccessibleName = name, Margin = Padding.Empty, Anchor = AnchorStyles.None,
        };
        button.MouseUp += async (_, e) => { if (e.Button == MouseButtons.Left) await action(); };
        return button;
    }
}

using System;
using System.Globalization;
using System.Text;
using Godot;

/// <summary>
/// Replay analysis: hit timing bar, miss markers on the seek bar and live frame/timing stats. Toggled with H.
/// </summary>
public partial class ReplayAnalysisOverlay : Control
{
    /// <summary>
    /// Hit window in ms used by the stored replay timings
    /// </summary>
    private const float hit_window = 55;

    /// <summary>
    /// How long a hit stays on the timing bar, in ms of replay time
    /// </summary>
    private const float hit_fade_time = 3000;

    public ReplayManager ReplayManager;

    private Label info;
    private HSlider seek;
    private bool enabled = true;
    private Attempt shownAttempt;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        seek = ReplayManager.ReplayViewer.GetNode<HSlider>("Seek");

        var panel = new PanelContainer
        {
            AnchorLeft = 1,
            AnchorRight = 1,
            OffsetLeft = -280,
            OffsetRight = -16,
            OffsetTop = 160,
            GrowHorizontal = GrowDirection.Begin,
            MouseFilter = MouseFilterEnum.Ignore,
        };

        panel.AddThemeStyleboxOverride(
            "panel",
            new StyleBoxFlat
            {
                BgColor = new(0, 0, 0, 0.6f),
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4,
                CornerRadiusBottomLeft = 4,
                CornerRadiusBottomRight = 4,
                ContentMarginLeft = 10,
                ContentMarginRight = 10,
                ContentMarginTop = 8,
                ContentMarginBottom = 8,
            }
        );

        info = new Label { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MouseFilter = MouseFilterEnum.Ignore };
        info.AddThemeFontSizeOverride("font_size", 13);
        panel.AddChild(info);
        AddChild(panel);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.H } && isReplay())
        {
            enabled = !enabled;
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        // Each replay starts as the settings say
        Attempt attempt = ReplayManager?.Runner?.Attempt;

        if (attempt != shownAttempt)
        {
            shownAttempt = attempt;
            enabled = SettingsManager.Instance.Settings.ReplayOverlay.Value;
        }

        Visible = enabled && isReplay();

        if (!Visible)
        {
            return;
        }

        updateInfo();
        QueueRedraw();
    }

    public override void _Draw()
    {
        // Godot draws once on entering the tree, before _Process has hidden the overlay outside replays
        if (!isReplay())
        {
            return;
        }

        Attempt attempt = ReplayManager.Runner.Attempt;
        Replay replay = attempt.Replays[0];
        Note[] notes = attempt.Map.Notes;
        (int first, int last) = playedRange(replay, notes.Length);

        // Miss markers along the seek bar

        if (seek.IsVisibleInTree() && attempt.MaxReplayLength > 0)
        {
            Rect2 rect = seek.GetGlobalRect();
            float y = rect.Position.Y + rect.Size.Y / 2;

            for (int i = first; i < last; i++)
            {
                if (replay.Notes[i] != -1)
                {
                    continue;
                }

                float x = rect.Position.X + rect.Size.X * Math.Clamp(notes[i].Millisecond / attempt.MaxReplayLength, 0, 1);
                DrawLine(new(x, y - 10), new(x, y - 4), new(1, 0.25f, 0.3f, 0.9f), 2);
            }
        }

        // Hit timing bar

        Vector2 size = GetViewportRect().Size;
        float barWidth = 320;
        Vector2 barStart = new(size.X / 2 - barWidth / 2, size.Y - (seek.IsVisibleInTree() ? 120 : 48));

        DrawRect(new(barStart - new Vector2(0, 6), new(barWidth, 12)), new(0, 0, 0, 0.5f));
        DrawRect(new(barStart - new Vector2(0, 1), new(barWidth * 0.33f, 2)), new(0.36f, 0.78f, 1f, 0.6f));
        DrawRect(new(barStart + new Vector2(barWidth * 0.33f, -1), new(barWidth * 0.34f, 2)), new(0.47f, 0.95f, 0.47f, 0.6f));
        DrawRect(new(barStart + new Vector2(barWidth * 0.67f, -1), new(barWidth * 0.33f, 2)), new(1f, 0.8f, 0.3f, 0.6f));

        for (int i = first; i < last; i++)
        {
            double age = attempt.Progress - notes[i].Millisecond;

            if (age < 0)
            {
                break;
            }

            if (age > hit_fade_time)
            {
                continue;
            }

            float alpha = (float)(1 - age / hit_fade_time);

            if (replay.Notes[i] == -1)
            {
                DrawRect(new(barStart + new Vector2(barWidth - 2, -10), new(4, 20)), new(1, 0.25f, 0.3f, alpha));
                continue;
            }

            float x = barStart.X + barWidth * Math.Clamp(replay.Notes[i] / hit_window, 0, 1);
            DrawLine(new(x, barStart.Y - 9), new(x, barStart.Y + 9), new(1, 1, 1, alpha), 2);
        }
    }

    private bool isReplay() => ReplayManager?.Runner?.Attempt?.IsReplay == true && ReplayManager.Runner.Attempt.Replays?.Length > 0;

    private static (int first, int last) playedRange(Replay replay, int noteCount)
    {
        int first = (int)Math.Min(replay.FirstNote, (ulong)noteCount);
        int last = (int)Math.Min(replay.FirstNote + replay.ReplayNoteCount, (ulong)Math.Min(noteCount, replay.Notes?.Length ?? 0));

        return (first, Math.Max(first, last));
    }

    private void updateInfo()
    {
        Attempt attempt = ReplayManager.Runner.Attempt;
        Replay replay = attempt.Replays[0];
        Note[] notes = attempt.Map.Notes;
        (int first, int last) = playedRange(replay, notes.Length);

        int hits = 0;
        int misses = 0;
        double sum = 0;
        double sumSquares = 0;

        for (int i = first; i < last && notes[i].Millisecond <= attempt.Progress; i++)
        {
            float timing = replay.Notes[i];

            if (timing == -1)
            {
                misses++;
                continue;
            }

            hits++;
            sum += timing;
            sumSquares += timing * timing;
        }

        double mean = hits > 0 ? sum / hits : 0;
        double deviation = hits > 1 ? Math.Sqrt(Math.Max(0, sumSquares / hits - mean * mean)) : 0;

        int frame = replay.FrameIndex;
        int frameCount = replay.Frames?.Length ?? 0;
        double frameInterval = frameCount > 1 && frame < frameCount - 1 ? replay.Frames[frame + 1].Progress - replay.Frames[frame].Progress : 0;
        Vector2 cursor = ReplayManager.CursorPosition;

        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();

        text.Append("Replay analysis (H to hide)\n");
        text.Append("Player: ").Append(replay.Player).Append('\n');
        text.Append("Time: ").Append(util.String.FormatTime(attempt.Progress / 1000)).Append('\n');
        text.Append("Hits / misses: ").Append(hits.ToString(culture)).Append(" / ").Append(misses.ToString(culture)).Append('\n');
        text.Append("Mean hit timing: ").Append(mean.ToString("0.0", culture)).Append(" ms\n");
        text.Append("Unstable rate: ").Append((deviation * 10).ToString("0.0", culture)).Append('\n');
        text.Append("Frame: ").Append(frame.ToString(culture)).Append(" / ").Append(frameCount.ToString(culture)).Append('\n');
        text.Append("Frame interval: ").Append(frameInterval.ToString("0.0", culture)).Append(" ms");

        if (frameInterval > 0)
        {
            text.Append(" (").Append((1000 / frameInterval).ToString("0", culture)).Append(" Hz)");
        }

        text.Append('\n');
        text.Append("Cursor: ").Append(cursor.X.ToString("0.00", culture)).Append(", ").Append(cursor.Y.ToString("0.00", culture));

        info.Text = text.ToString();
    }
}

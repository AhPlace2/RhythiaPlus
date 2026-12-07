using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using util;

/// <summary>
/// Replay analysis: hit timing bar, marks and difficulty along the seek bar, hitboxes, the cursor's path and live numbers.
/// Toggled with H; its parts are chosen in the View menu of the <see cref="ReplayControls"/>.
/// </summary>
public partial class ReplayAnalysisOverlay : Control
{
    public static readonly Color HIT_COLOR = new(0.48f, 0.89f, 0.48f);
    public static readonly Color MISS_COLOR = new(1, 0.25f, 0.3f);

    /// <summary>
    /// Everything of the replay the watched one is compared with
    /// </summary>
    public static readonly Color OTHER_COLOR = new(0.35f, 0.7f, 1);

    /// <summary>
    /// Hit window in ms used by the stored replay timings
    /// </summary>
    private const float hit_window = 55;

    /// <summary>
    /// How long a hit stays on the timing bar, in ms of replay time
    /// </summary>
    private const float hit_fade_time = 3000;

    private const int difficulty_parts = 120;
    private const float difficulty_height = 21;

    public ReplayManager ReplayManager;

    private Label info;
    private PanelContainer infoPanel;
    private PanelContainer comparisonPanel;
    private PanelContainer frameTimesPanel;
    private ReplayComparisonPanel comparison;
    private ReplayFrameTimesPanel frameTimesView;
    private ReplayFrameTimes frameTimes;
    private float[] difficulty;
    private HSlider seek;
    private bool enabled = true;
    private Attempt shownAttempt;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        seek = ReplayManager.ReplayViewer.GetNode<HSlider>("Seek");

        var panels = new VBoxContainer
        {
            AnchorLeft = 1,
            AnchorRight = 1,
            OffsetLeft = -280,
            OffsetRight = -16,
            OffsetTop = 160,
            GrowHorizontal = GrowDirection.Begin,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        panels.AddThemeConstantOverride("separation", 8);
        AddChild(panels);

        info = new Label { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MouseFilter = MouseFilterEnum.Ignore };
        info.AddThemeFontSizeOverride("font_size", 13);

        infoPanel = createPanel("Stats", info);
        comparisonPanel = createPanel("Comparison", comparison = new());
        frameTimesPanel = createPanel("FrameTimes", frameTimesView = new());

        panels.AddChild(infoPanel);
        panels.AddChild(comparisonPanel);
        panels.AddChild(frameTimesPanel);
    }

    private static PanelContainer createPanel(string name, Control content)
    {
        var panel = new PanelContainer { Name = name, MouseFilter = MouseFilterEnum.Ignore };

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

        panel.AddChild(content);

        return panel;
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
            frameTimes = null;
            difficulty = null;
            enabled = SettingsManager.Instance.Settings.ReplayOverlay.Value;
        }

        Visible = enabled && isReplay();

        if (!Visible)
        {
            return;
        }

        updatePanels();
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
        (int first, int last) = replay.PlayedRange(notes.Length);

        var settings = SettingsManager.Instance.Settings;

        drawPlayfield(attempt, replay);

        if (seek.IsVisibleInTree() && attempt.MaxReplayLength > 0)
        {
            Rect2 rect = seek.GetGlobalRect();

            if (settings.ReplayDifficulty)
            {
                drawDifficulty(attempt, rect);
            }

            if (settings.ReplayMissMarks)
            {
                drawMisses(attempt, replay, rect, 5, 11, MISS_COLOR);

                if (ReplayManager.Comparison is ReplayRun other)
                {
                    drawMisses(attempt, other.Replay, rect, 12, 18, OTHER_COLOR);
                }
            }
        }

        if (!settings.ReplayTimingBar)
        {
            return;
        }

        // Hit timing bar

        Vector2 size = GetViewportRect().Size;
        float barWidth = 320;
        Vector2 barStart = new(size.X / 2 - barWidth / 2, size.Y - (seek.IsVisibleInTree() ? 120 : 48));

        DrawRect(new(barStart - new Vector2(0, 6), new(barWidth, 12)), new(0, 0, 0, 0.5f));

        float from = 0;

        foreach (HitTiming timing in Enum.GetValues<HitTiming>())
        {
            float to = barWidth * Scoring.Limit(timing) / hit_window;
            DrawRect(new(barStart + new Vector2(from, -1), new(to - from, 2)), new(Scoring.TimingColor(timing), 0.6f));
            from = to;
        }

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
                DrawRect(new(barStart + new Vector2(barWidth - 2, -10), new(4, 20)), new(MISS_COLOR, alpha));
                continue;
            }

            float x = barStart.X + barWidth * Math.Clamp(replay.Notes[i] / hit_window, 0, 1);
            DrawLine(new(x, barStart.Y - 9), new(x, barStart.Y + 9), new(1, 1, 1, alpha), 2);
        }
    }

    private void drawMisses(Attempt attempt, Replay replay, Rect2 rect, float top, float bottom, Color color)
    {
        Note[] notes = attempt.Map.Notes;
        (int first, int last) = replay.PlayedRange(notes.Length);
        float y = rect.Position.Y + rect.Size.Y / 2;

        for (int i = first; i < last && notes[i].Millisecond <= attempt.MaxReplayLength; i++)
        {
            if (replay.Notes[i] != -1)
            {
                continue;
            }

            float x = rect.Position.X + rect.Size.X * Math.Max(0, notes[i].Millisecond / attempt.MaxReplayLength);
            DrawLine(new(x, y + top), new(x, y + bottom), new(color, 0.9f), 2);
        }
    }

    private void drawDifficulty(Attempt attempt, Rect2 rect)
    {
        difficulty ??= Difficulty(attempt.Map.Notes, attempt.MaxReplayLength);

        float width = rect.Size.X / difficulty.Length;
        float bottom = rect.Position.Y + rect.Size.Y / 2 - 3;

        for (int i = 0; i < difficulty.Length; i++)
        {
            float height = difficulty[i] * difficulty_height;

            if (height >= 0.5f)
            {
                // From green over yellow to red
                Color color = Color.FromHsv((1 - difficulty[i]) * 0.33f, 0.75f, 0.95f, 0.55f);
                DrawRect(new(rect.Position.X + i * width, bottom - height, width - 1, height), color);
            }
        }
    }

    /// <summary>
    /// How hard each part of the map is up to <paramref name="length"/> milliseconds, from 0 to 1 for its hardest part. Many
    /// notes and long ways between them are hard.
    /// </summary>
    public static float[] Difficulty(Note[] notes, double length)
    {
        float[] parts = new float[difficulty_parts];

        for (int i = 0; i < notes.Length && notes[i].Millisecond < length; i++)
        {
            float way = i == 0 ? 0 : new Vector2(notes[i].X, notes[i].Y).DistanceTo(new(notes[i - 1].X, notes[i - 1].Y));
            parts[Math.Max(0, (int)(notes[i].Millisecond / length * difficulty_parts))] += 0.5f + way;
        }

        // Single parts jump up and down with where the beat falls
        float[] smooth = [.. parts.Select((part, i) => (parts[Math.Max(0, i - 1)] + 2 * part + parts[Math.Min(difficulty_parts - 1, i + 1)]) / 4)];
        float highest = smooth.Max();

        return highest > 0 ? [.. smooth.Select(part => part / highest)] : smooth;
    }

    private bool isReplay() => ReplayManager?.Runner?.Attempt?.IsReplay == true && ReplayManager.Runner.Attempt.Replays?.Length > 0;

    private void updatePanels()
    {
        var settings = SettingsManager.Instance.Settings;
        ReplayRun other = ReplayManager.Comparison;

        infoPanel.Visible = settings.ReplayStats;
        comparisonPanel.Visible = other != null;
        frameTimesPanel.Visible = settings.ReplayFrameTimes;

        if (infoPanel.Visible)
        {
            updateInfo();
        }

        if (other != null)
        {
            ReplayManager.Watched.Update(shownAttempt.Progress);
            other.Update(shownAttempt.Progress);
            comparison.Show(ReplayManager.Watched, other);
        }

        if (frameTimesPanel.Visible)
        {
            frameTimes ??= new(shownAttempt.Replays[0]);
            frameTimesView.Show(frameTimes);
        }
    }

    private void updateInfo()
    {
        Attempt attempt = ReplayManager.Runner.Attempt;
        Replay replay = attempt.Replays[0];
        Note[] notes = attempt.Map.Notes;
        (int first, int last) = replay.PlayedRange(notes.Length);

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
        Vector2 cursor = replay.PositionAt(attempt.Progress);

        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();

        text.Append("Replay analysis (H to hide)\n");
        text.Append("Player: ").Append(ReplayLibrary.IsImported(replay.ID) ? I18n.Tr("Imported") : replay.Player).Append('\n');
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

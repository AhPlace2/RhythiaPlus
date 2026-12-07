using System;
using System.Globalization;
using System.Linq;
using Godot;

/// <summary>
/// The score of the watched replay next to the one it is compared with
/// </summary>
public partial class ReplayComparisonPanel : GridContainer
{
    private static readonly CultureInfo culture = CultureInfo.InvariantCulture;

    private Label[] score;
    private Label[] accuracy;
    private Label[] misses;
    private Label[] combo;
    private Label[] timing;

    public override void _Ready()
    {
        Columns = 4;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("h_separation", 10);
        AddThemeConstantOverride("v_separation", 2);

        Label[] header = row("");
        header[0].Text = "This";
        header[1].Text = "Other";
        header[2].Text = "+/-";

        score = row("Score");
        accuracy = row("Accuracy");
        misses = row("Misses");
        combo = row("Combo");
        timing = row("Timing");
    }

    public void Show(ReplayRun watched, ReplayRun other)
    {
        (ScoreCounter mine, ScoreCounter theirs) = (watched.Counter, other.Counter);

        set(score, mine.Score, theirs.Score, "#,0", true);
        set(accuracy, mine.Accuracy, theirs.Accuracy, "0.00", true);
        set(misses, mine.Misses, theirs.Misses, "0", false);
        set(combo, mine.Combo, theirs.Combo, "0", true);
        set(timing, watched.AverageTiming, other.AverageTiming, "0.0", false);
    }

    private static void set(Label[] labels, double mine, double theirs, string format, bool moreIsBetter)
    {
        double difference = mine - theirs;
        string text = Math.Abs(difference).ToString(format, culture);

        // Nothing to see once rounded
        bool same = text == 0.0.ToString(format, culture);

        labels[0].Text = mine.ToString(format, culture);
        labels[1].Text = theirs.ToString(format, culture);
        labels[2].Text =
            same ? "="
            : difference > 0 ? $"+{text}"
            : $"-{text}";
        labels[2].Modulate =
            same ? new(1, 1, 1, 0.5f)
            : difference > 0 == moreIsBetter ? ReplayAnalysisOverlay.HIT_COLOR
            : ReplayAnalysisOverlay.MISS_COLOR;
    }

    private Label[] row(string title)
    {
        Label name = cell(title);
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.Modulate = new(1, 1, 1, 0.7f);

        Label[] labels = [.. Enumerable.Range(0, 3).Select(_ => cell(""))];

        foreach (Label label in labels)
        {
            label.HorizontalAlignment = HorizontalAlignment.Right;
        }

        labels[1].Modulate = ReplayAnalysisOverlay.OTHER_COLOR;

        return labels;
    }

    private Label cell(string text)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", 13);
        AddChild(label);

        return label;
    }
}

/// <summary>
/// How evenly the watched replay was recorded, as numbers and a chart
/// </summary>
public partial class ReplayFrameTimesPanel : VBoxContainer
{
    private const int chart_height = 44;

    private Label text;
    private Control chart;
    private ReplayFrameTimes times;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;

        text = new Label { AutoTranslateMode = AutoTranslateModeEnum.Disabled, MouseFilter = MouseFilterEnum.Ignore };
        text.AddThemeFontSizeOverride("font_size", 13);
        AddChild(text);

        chart = new Control { CustomMinimumSize = new(0, chart_height + 16), MouseFilter = MouseFilterEnum.Ignore };
        chart.Draw += drawChart;
        AddChild(chart);
    }

    public void Show(ReplayFrameTimes times)
    {
        if (this.times == times)
        {
            return;
        }

        this.times = times;

        CultureInfo culture = CultureInfo.InvariantCulture;
        string number(double value) => value.ToString("0.0", culture);
        string rate = times.Average > 0 ? $" ({(1000 / times.Average).ToString("0", culture)} Hz)" : "";

        text.Text =
            $"Recorded frames\nAverage: {number(times.Average)} ms{rate}\nLongest: {number(times.Longest)} ms\n"
            + $"Under {number(ReplayFrameTimes.SHORTEST)} ms: {number(times.ShortShare * 100)}%\n"
            + $"Over {number(ReplayFrameTimes.LONG)} ms: {number(times.LongShare * 100)}%";
        chart.QueueRedraw();
    }

    private void drawChart()
    {
        if (times == null)
        {
            return;
        }

        float width = chart.Size.X / ReplayFrameTimes.BAR_COUNT;
        int highest = Math.Max(1, times.Bars.Max());

        for (int i = 0; i < times.Bars.Length; i++)
        {
            if (times.Bars[i] == 0)
            {
                continue;
            }

            // Single frames would be too low to see otherwise
            float height = Math.Max(2, chart_height * (float)Math.Sqrt(times.Bars[i] / (double)highest));
            chart.DrawRect(new(i * width, chart_height - height, width - 1, height), new(1, 1, 1, 0.75f));
        }

        chart.DrawLine(new(0, chart_height), new(chart.Size.X, chart_height), new(1, 1, 1, 0.3f));

        Font font = chart.GetThemeDefaultFont();

        foreach (int time in new[] { 0, 20, 40 })
        {
            float x = time / ReplayFrameTimes.BAR_TIME * width;
            chart.DrawString(font, new(x, chart_height + 13), time == 0 ? "0 ms" : $"{time}", fontSize: 10, modulate: new(1, 1, 1, 0.6f));
        }
    }
}

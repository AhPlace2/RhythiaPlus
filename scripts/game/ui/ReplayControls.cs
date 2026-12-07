using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using util;

/// <summary>
/// The buttons next to a replay's seek bar that jump between misses, change how fast it plays, and choose what is shown
/// </summary>
public partial class ReplayControls : HBoxContainer
{
    public const int LEFT = 176;
    public const int WIDTH = 428;

    public ReplayManager ReplayManager;

    /// <summary>
    /// The most replays the Compare menu lists besides the best one
    /// </summary>
    private const int max_compared = 15;

    private Button speed;
    private Button view;
    private Button compare;
    private PopupMenu viewMenu;
    private PopupMenu compareMenu;
    private (string Name, SettingsItem<bool> Setting)[] parts;
    private List<ReplayLibrary.Entry> compared = [];

    public string SpeedText => $"{ReplayManager.Runner.PlaybackSpeed.ToString("0.##", CultureInfo.InvariantCulture)}x";

    public override void _Ready()
    {
        Name = "Controls";
        AnchorBottom = 1;
        OffsetLeft = LEFT;
        OffsetRight = LEFT + WIDTH;
        AddThemeConstantOverride("separation", 4);

        var settings = SettingsManager.Instance.Settings;

        add(
            "PreviousMiss",
            "< Miss",
            $"{I18n.Tr("Previous miss")} ({settings.KeyReplayPreviousMiss.Value})",
            () => ReplayManager.JumpToMiss(false),
            64
        );
        add("NextMiss", "Miss >", $"{I18n.Tr("Next miss")} ({settings.KeyReplayNextMiss.Value})", () => ReplayManager.JumpToMiss(true), 64);
        AddChild(new Control { CustomMinimumSize = new(8, 0) });
        add("Slower", "-", $"{I18n.Tr("Slower")} ({settings.KeyReplaySlower.Value})", () => ReplayManager.ChangePlaybackSpeed(-1), 28);
        speed = add("Speed", "", I18n.Tr("Back to normal speed"), () => ReplayManager.ChangePlaybackSpeed(0), 56);
        add("Faster", "+", $"{I18n.Tr("Faster")} ({settings.KeyReplayFaster.Value})", () => ReplayManager.ChangePlaybackSpeed(1), 28);

        AddChild(new Control { CustomMinimumSize = new(8, 0) });
        view = add("View", "View", I18n.Tr("Choose what is shown (H hides everything)"), openView, 56);
        compare = add("Compare", "Compare", I18n.Tr("Watch another run of this map at the same time"), () => _ = openCompare(), 80);

        parts =
        [
            ("Stats", settings.ReplayStats),
            ("Hit timing bar", settings.ReplayTimingBar),
            ("Miss marks", settings.ReplayMissMarks),
            ("Difficulty graph", settings.ReplayDifficulty),
            ("Hitboxes", settings.ReplayHitboxes),
            ("Cursor path", settings.ReplayCursorPath),
            ("Frame times", settings.ReplayFrameTimes),
        ];

        // Stays open to switch several
        viewMenu = new() { Name = "ViewMenu", HideOnCheckableItemSelection = false };
        viewMenu.IndexPressed += index =>
        {
            SettingsItem<bool> setting = parts[index].Setting;
            setting.Value = !setting.Value;
            viewMenu.SetItemChecked((int)index, setting.Value);
        };
        AddChild(viewMenu);

        compareMenu = new() { Name = "CompareMenu", AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        compareMenu.IndexPressed += index => ReplayManager.Compare(index == 0 ? null : compared[(int)index - 1].Path);
        AddChild(compareMenu);

        // Another replay starts at normal speed
        VisibilityChanged += UpdateSpeed;
        UpdateSpeed();
    }

    public void UpdateSpeed() => speed.Text = SpeedText;

    private void openView()
    {
        viewMenu.Clear();

        foreach ((string name, SettingsItem<bool> setting) in parts)
        {
            viewMenu.AddCheckItem(name);
            viewMenu.SetItemChecked(viewMenu.ItemCount - 1, setting.Value);
        }

        openAbove(viewMenu, view);
    }

    private async Task openCompare()
    {
        Attempt attempt = ReplayManager.Runner.Attempt;

        if (attempt?.IsReplay != true)
        {
            return;
        }

        Replay watched = attempt.Replays[0];
        ReplayLibrary.Entry best = null;
        List<ReplayLibrary.Entry> others = [];

        try
        {
            (best, others) = await Task.Run(() => ReplayLibrary.Comparable(watched));
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }

        // The replay can be over by now
        if (!IsInstanceValid(this) || !IsVisibleInTree() || ReplayManager.Runner.Attempt != attempt)
        {
            return;
        }

        compared = [.. others.Take(max_compared)];
        compareMenu.Clear();

        if (best != null)
        {
            compared.Insert(0, best);
        }
        else if (compared.Count == 0)
        {
            compareMenu.AddItem(I18n.Tr("No other replays of this map"));
            compareMenu.SetItemDisabled(0, true);
            openAbove(compareMenu, compare);
            return;
        }

        // The watched run can be the player's best itself
        ReplayRun run = new(watched, attempt.Map.Notes, watched.PlayedRange(attempt.Map.Notes.Length).First);
        run.Update(double.MaxValue);
        bool watchingBest = best != null && !ReplayLibrary.IsImported(watched.ID) && run.Counter.Score >= best.Score;
        string current = ReplayManager.Comparison?.Replay.ID;
        compareMenu.AddRadioCheckItem(I18n.Tr("Off"));
        compareMenu.SetItemChecked(0, current == null);

        foreach (ReplayLibrary.Entry entry in compared)
        {
            compareMenu.AddRadioCheckItem(
                describe(
                    entry,
                    entry != best
                        ? entry.Imported
                            ? "Imported"
                            : null
                        : watchingBest
                            ? "Your next best"
                            : "Your best"
                )
            );
            compareMenu.SetItemChecked(compareMenu.ItemCount - 1, entry.ID == current);
        }

        openAbove(compareMenu, compare);
    }

    private static string describe(ReplayLibrary.Entry entry, string title)
    {
        CultureInfo culture = CultureInfo.InvariantCulture;
        List<string> texts =
        [
            entry.Time.ToString("yyyy-MM-dd HH:mm", culture),
            entry.Score.ToString("#,0", culture),
            $"{entry.Accuracy.ToString("0.00", culture)}%",
            I18n.TrN("{0} miss", "{0} misses", entry.Misses, entry.Misses),
        ];

        if (title != null)
        {
            texts.Insert(0, I18n.Tr(title));
        }

        if (entry.Speed != 1)
        {
            texts.Add($"{entry.Speed.ToString("0.00", culture)}x");
        }

        if (entry.Failed)
        {
            texts.Add(I18n.Tr("Failed at {0}", util.String.FormatTime(Math.Max(0, entry.End) / 1000)));
        }

        return string.Join(" · ", texts);
    }

    private static void openAbove(PopupMenu menu, Button button)
    {
        menu.ResetSize();

        Vector2 position = button.GetScreenPosition() - new Vector2(0, menu.Size.Y + 6);
        menu.Popup(new((Vector2I)position, menu.Size));
    }

    private Button add(string name, string text, string tooltip, Action pressed, int width)
    {
        Button button = PopupStyle.Button(text, pressed, tooltip);
        button.Name = name;
        button.CustomMinimumSize = new(width, 30);
        button.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        button.AddThemeFontSizeOverride("font_size", 13);

        // Already translated, and the keys' names should stay as they are
        button.TooltipAutoTranslateMode = AutoTranslateModeEnum.Disabled;

        // Narrower than in popups
        foreach (string style in new[] { "normal", "hover", "pressed" })
        {
            StyleBox box = button.GetThemeStylebox(style);
            box.ContentMarginLeft = box.ContentMarginRight = 4;
        }

        AddChild(button);

        return button;
    }
}

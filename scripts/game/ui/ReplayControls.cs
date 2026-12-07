using System.Globalization;
using Godot;
using util;

/// <summary>
/// The buttons next to a replay's seek bar that jump between misses and change how fast it plays
/// </summary>
public partial class ReplayControls : HBoxContainer
{
    public const int LEFT = 176;
    public const int WIDTH = 268;

    public ReplayManager ReplayManager;

    private Button speed;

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

        // Another replay starts at normal speed
        VisibilityChanged += UpdateSpeed;
        UpdateSpeed();
    }

    public void UpdateSpeed() => speed.Text = SpeedText;

    private Button add(string name, string text, string tooltip, System.Action pressed, int width)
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

using System;
using System.Threading;
using Godot;
using util;

/// <summary>
/// Shows how far an import of several maps is. The import counts on its own threads, this only reads the numbers.
/// </summary>
public partial class ImportProgress : CanvasLayer
{
    private static readonly Lock count_lock = new();
    private static int running;
    private static int total;
    private static int done;

    private Label label;
    private Godot.ProgressBar bar;

    /// <summary>
    /// Adds to the numbers of an import that is running already
    /// </summary>
    public static void Start(int files)
    {
        lock (count_lock)
        {
            running++;
            total += files;
        }
    }

    public static void Step()
    {
        lock (count_lock)
        {
            done++;
        }
    }

    public static void Finish()
    {
        lock (count_lock)
        {
            if (--running == 0)
            {
                total = 0;
                done = 0;
            }
        }
    }

    public override void _Ready()
    {
        Name = "ImportProgress";
        Layer = 90;
        Visible = false;

        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", PopupStyle.Box(PopupStyle.BACKGROUND, PopupStyle.BORDER, 8, 16));
        AddChild(panel);
        panel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Begin;
        panel.OffsetLeft = panel.OffsetRight = 0;
        panel.OffsetTop = panel.OffsetBottom = -96;

        var list = new VBoxContainer { CustomMinimumSize = new(360, 0) };
        panel.AddChild(list);

        label = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        list.AddChild(label);

        bar = new Godot.ProgressBar { ShowPercentage = false, CustomMinimumSize = new(0, 10) };
        bar.AddThemeStyleboxOverride("background", PopupStyle.Box(new(1, 1, 1, 0.08f), new(1, 1, 1, 0), 5));
        bar.AddThemeStyleboxOverride("fill", PopupStyle.Box(new(0.79f, 0, 0.27f), new(1, 1, 1, 0), 5));
        list.AddChild(bar);
    }

    public override void _Process(double delta)
    {
        int files;
        int finished;

        lock (count_lock)
        {
            (files, finished) = (total, done);
        }

        // A single map is done before anyone could read it, and nothing should cover the notes of a song
        Visible = files > 1 && SceneManager.Scene is not Game;

        if (Visible)
        {
            bar.MaxValue = files;
            bar.Value = finished;
            label.Text = I18n.Tr("Importing maps: {0} of {1}", finished, files);
        }
    }
}

using System;
using System.Globalization;
using Godot;

/// <summary>
/// Plays the HUD along with <see cref="LivePreview"/>: score, combo, multiplier, accuracy, hit and miss counts, hit
/// and miss popups and the health bar with its easing. HUD toggles (grid guides, visual assist, simple HUD, super
/// simple HUD, alt combo counter) apply as soon as they change.
/// </summary>
public partial class HudPreview : Node
{
    private const uint multiplier_increment = 4;

    // The preview has no end: its notes are worth as much as on a map of this length
    private const int preview_notes = 1000;

    private static readonly PackedScene hit_feedback = GD.Load<PackedScene>("res://prefabs/hit_popup.tscn");
    private static readonly PackedScene miss_feedback = GD.Load<PackedScene>("res://prefabs/miss_icon.tscn");

    private LivePreview preview;
    private Node3D grid;
    private Label score,
        multiplier,
        altCombo,
        accuracy,
        hits,
        misses,
        simpleMisses,
        sum;
    private Label3D combo;
    private TextureRect health;

    private ShaderMaterial multiplierProgress;
    private HudSkin hudSkin;

    private string hudState;
    private float healthWidth;
    private float currentProgress;
    private Color currentColor = Colors.White;
    private float hitOpacity = 0.62f;
    private float missOpacity = 0.62f;

    private readonly ScoreCounter counter = new(preview_notes, multiplier_increment);

    public uint Hits => counter.Hits;
    public uint Misses => counter.Misses;
    public double Health { get; private set; } = 100;
    public double HealthStep { get; private set; } = 15;

    /// <summary>
    /// Hit and miss popups on screen right now
    /// </summary>
    public int Popups { get; private set; }

    public override void _Ready()
    {
        Name = "HudPreview";

        preview = GetParent<LivePreview>();
        Node root = preview.GetParent();

        grid = root.GetNode<Node3D>("Grid");
        combo = root.GetNode<Label3D>("Combo/Label");

        Node left = root.GetNode("PanelLeft/PanelLeftViewport");
        score = left.GetNode<Label>("Score");
        multiplier = left.GetNode<Label>("Multiplier");
        altCombo = left.GetNode<Label>("ComboCount");
        multiplierProgress = left.GetNode<Panel>("MultiplierProgress").Material as ShaderMaterial;

        Node right = root.GetNode("PanelRight/PanelRightViewport");
        accuracy = right.GetNode<Label>("Accuracy");
        hits = right.GetNode<Label>("Hits");
        misses = right.GetNode<Label>("Misses");
        simpleMisses = right.GetNode<Label>("SimpleMisses");
        sum = right.GetNode<Label>("Sum");

        health = root.GetNode<TextureRect>("Health/HealthViewport/Main");

        multiplierProgress?.SetShaderParameter("sides", multiplier_increment);
        hudSkin = new HudSkin(this, root, root.GetNode<Camera3D>("Camera3D"), root.GetNode<Node3D>("PanelLeft"), root.GetNode<Node3D>("PanelRight"));

        preview.NoteJudged += onNoteJudged;
        preview.Restarted += reset;

        // Scenes are cached: the menu leaves the tree for every song and comes back, but _Ready runs only once
        TreeEntered += () =>
        {
            preview.NoteJudged += onNoteJudged;
            preview.Restarted += reset;
        };

        reset();
    }

    public override void _ExitTree()
    {
        preview.NoteJudged -= onNoteJudged;
        preview.Restarted -= reset;
    }

    public override void _Process(double delta)
    {
        var settings = SettingsManager.Instance.Settings;

        // The HUD parts of the preview only read these when the skin loads, so apply them when they change
        string state =
            $"{settings.GridGuides.Value}{settings.VisibilityAssist.Value}{settings.SimpleHUD.Value}{settings.SuperSimpleHUD.Value}{settings.AltComboCounter.Value}";

        if (state != hudState)
        {
            hudState = state;
            RefreshHud();
        }

        if (!preview.IsVisibleInTree() || SettingsMenu.Instance?.WasSkinPreviewToggled == false)
        {
            return;
        }

        // Same formula as the game's health bar; its viewport is 1088 wide in 2D like in game
        float target = 32 + (float)Health * 10.24f;
        float easing = Math.Clamp((float)settings.HPLerpValue.Value, 10f, 100f);
        healthWidth = Mathf.Lerp(healthWidth, target, Math.Min(1, (float)delta * easing));
        health.Size = new(healthWidth, health.Size.Y);

        currentProgress = Mathf.Lerp(currentProgress, (float)counter.MultiplierProgress / multiplier_increment, Math.Min(1, (float)delta * 16));
        currentColor = currentColor.Lerp(
            counter.Multiplier == Scoring.MAX_MULTIPLIER ? Color.Color8(255, 140, 0) : Colors.White,
            Math.Min(1, (float)delta * 2)
        );
        multiplierProgress?.SetShaderParameter("progress", currentProgress);
        multiplierProgress?.SetShaderParameter("colour", currentColor);

        hitOpacity = Mathf.MoveToward(hitOpacity, 0.62f, (float)delta * 1.5f);
        missOpacity = Mathf.MoveToward(missOpacity, 0.62f, (float)delta * 1.5f);
        hits.Modulate = new(1, 1, 1, hitOpacity);
        misses.Modulate = new(1, 1, 1, missOpacity);

        hudSkin.UpdatePanelExtras(counter.Grade(), 0);
        hudSkin.Update();
    }

    /// <summary>
    /// Applies the HUD visibility settings to the preview
    /// </summary>
    public void RefreshHud()
    {
        var settings = SettingsManager.Instance.Settings;

        GridPreview.Instance?.UpdateSkin();
        PanelLeftPreview.Instance?.UpdateSkin();
        PanelRightPreview.Instance?.UpdateSkin();
        HealthBarPreview.Instance?.UpdateSkin();
        TitlePreview.Instance?.UpdateSkin();

        combo.Visible = !settings.SuperSimpleHUD && !settings.AltComboCounter;

        // The skin's look last: it hides parts and restyles what the lines above showed
        hudSkin?.Apply();
    }

    private void reset()
    {
        counter.Reset();
        Health = 100;
        HealthStep = 15;
        healthWidth = 32 + 100 * 10.24f;

        updateLabels();
    }

    private void onNoteJudged(int index, bool hit)
    {
        var settings = SettingsManager.Instance.Settings;
        Vector2 position = LivePreview.NotePosition(index);

        if (hit)
        {
            double points = counter.Hit(HitTiming.Perfect);
            hitOpacity = 1;

            HealthStep = Math.Max(HealthStep / 1.45, 15);
            Health = Math.Min(100, Health + HealthStep / 1.75);

            if (settings.HitPopups)
            {
                Label3D popup = hit_feedback.Instantiate<Label3D>();
                popup.Text = util.String.PadMagnitude(points);
                spawnPopup(popup, position);
            }
        }
        else
        {
            counter.Miss();
            missOpacity = 1;

            Health = Math.Max(0, Health - HealthStep);
            HealthStep = Math.Min(HealthStep * 1.2, 100);

            if (settings.MissPopups)
            {
                Sprite3D icon = miss_feedback.Instantiate<Sprite3D>();
                icon.Texture = SkinManager.Instance.Skin.MissFeedbackImage;
                spawnPopup(icon, position);
            }
        }

        updateLabels();
    }

    // Same placement and animation as the game's grid
    private void spawnPopup(GeometryInstance3D popup, Vector2 notePosition)
    {
        Popups++;
        grid.AddChild(popup);
        popup.Position = new(notePosition.X, -1.4f, 0);

        Tween tween = popup.CreateTween();
        tween.TweenProperty(popup, "transparency", 1, 0.25f);
        tween
            .Parallel()
            .TweenProperty(popup, "position", popup.Position + Vector3.Up / 4f, 0.25f)
            .SetTrans(Tween.TransitionType.Quint)
            .SetEase(Tween.EaseType.Out);
        tween.TweenCallback(
            Callable.From(() =>
            {
                Popups--;
                popup.QueueFree();
            })
        );
    }

    private void updateLabels()
    {
        score.Text = util.String.PadMagnitude(counter.Score);
        multiplier.Text = $"{counter.Multiplier}x";
        altCombo.Text = $"{counter.Combo}";
        combo.Text = counter.Combo.ToString(CultureInfo.CurrentCulture);
        accuracy.Text = $"{counter.Accuracy:F2}%";
        hits.Text = $"{Hits}";
        misses.Text = $"{Misses}";
        simpleMisses.Text = $"{Misses}";
        sum.Text = util.String.PadMagnitude(counter.Judged);
    }
}

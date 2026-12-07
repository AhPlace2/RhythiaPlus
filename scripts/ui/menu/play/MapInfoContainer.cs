using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using util;

public partial class MapInfoContainer : Panel, ISkinnable
{
    /// <summary>
    /// Parsed map reference
    /// </summary>
    public Map Map;

    public Leaderboard Leaderboard = new();

    private readonly PackedScene leaderboardScoreTemplate = ResourceLoader.Load<PackedScene>("res://prefabs/score_panel.tscn");

    // Info & main buttons

    [ExportCategory("Info")]
    [Export]
    private Control info;

    [Export]
    private ColorRect dim;

    [Export]
    private TextureRect coverBackground;

    [Export]
    private TextureRect cover;

    [Export]
    private Control infoSubholder;

    [Export]
    private VBoxContainer mainLabelParent;
    private static readonly HashSet<string> epilepsy_warned = [];

    private List<Label> mainLabelLines = [];

    [Export]
    private VBoxContainer extraLabelParent;
    private List<Label> extraLabelLines = [];

    // Format templates captured once; the labels' text is overwritten in Setup
    private string mappersFormat = "by {0}";
    private string notesFormat = "{0} notes";

    [Export]
    private LinkPopupButton artistLink;
    private string artistLinkFormat;

    [Export]
    private Button exportButton;

    [Export]
    private Button favoriteButton;

    [Export]
    private Button videoButton;

    [Export]
    private Button copyButton;

    [Export]
    private FileDialog copyDialog;

    [Export]
    private Button deleteButton;

    // Actions panel

    [ExportCategory("Actions")]
    [Export]
    private Control actions;

    [Export]
    private FlatPreview preview;

    // [Export]
    // private Panel previewHolder;

    // [Export]
    // private Panel modesHolder;

    // [Export]
    // private Panel modifiersHolder;

    [Export]
    private Control speedHolder;

    [Export]
    private HBoxContainer speedPresets;

    [Export]
    private Control playHolder;

    [Export]
    private Button startButton;

    // Leaderboard

    [ExportCategory("Leaderboards")]
    [Export]
    private Control leaderboard;

    [Export]
    private ScrollContainer lbScrollContainer;

    [Export]
    private VBoxContainer lbContainer;

    [Export]
    private Button lbExpand;

    [Export]
    private Button lbHide;

    // Misc

    private ShaderMaterial outlineMaterial;
    private BookmarkBar bookmarks;
    private double estimatedBpm = 0;

    /// <summary>
    /// Shows the button that turns the map's own video on and off, for maps that have one
    /// </summary>
    private void updateVideoButton(Map map)
    {
        SkinProfile skin = SkinManager.Instance.Skin;

        videoButton.Visible = File.Exists(MapUtil.VideoPath(map));
        videoButton.TooltipText = map.VideoOff ? "Turn video on" : "Turn video off";
        videoButton.Icon = map.VideoOff ? skin.RemoveVideoButtonImage : skin.AddVideoButtonImage;
    }

    public static void Export(Map map)
    {
        string exportFilePath = Path.Combine($"{Constants.USER_FOLDER}/export/", $"{map.Name}.phxm");

        _ = ToastNotification.Notify(I18n.Tr("Exporting to {0}", exportFilePath), 1, autoTraslate: false);
        MapParser.ExportEncode(map);

        _ = ToastNotification.Notify("Done! Opening export...", 0);

        OS.ShellShowInFileManager(exportFilePath);
    }

    public override void _Ready()
    {
        mainLabelLines.Add(mainLabelParent.GetNode<Label>("Ln1"));
        mainLabelLines.Add(mainLabelParent.GetNode<Label>("Ln2"));
        mainLabelLines.Add(mainLabelParent.GetNode<Label>("Ln3"));
        mainLabelLines.Add(mainLabelParent.GetNode<Label>("Ln4"));

        extraLabelLines.Add(extraLabelParent.GetNode<Label>("Ln1"));
        extraLabelLines.Add(extraLabelParent.GetNode<Label>("Ln2"));

        mappersFormat = mainLabelLines[2].Text;
        notesFormat = extraLabelLines[1].Text;

        artistLinkFormat = artistLink.Text;
        outlineMaterial = info.GetNode<Panel>("Outline").Material as ShaderMaterial;

        exportButton.Pressed += () =>
        {
            Export(Map);
        };

        favoriteButton.Pressed += () =>
        {
            Map.Favorite = !Map.Favorite;
            MapManager.Update(Map);
        };

        videoButton.Pressed += () =>
        {
            Map.VideoOff = !Map.VideoOff;
            MapManager.Update(Map);
            updateVideoButton(Map);
        };

        // copyButton.Pressed += () =>
        // {
        //     copyDialog.Popup();
        // };

        // copyDialog.FileSelected += (path) =>
        // {
        //     File.Copy(Map.FolderPath, path);
        //     _ = ToastNotification.Notify($"Copied to {path}");
        // };

        deleteButton.Pressed += () =>
        {
            MapManager.Delete(Map);
        };

        Modulate = Color.Color8(255, 255, 255, 0);

        // Speed setup

        var speedSlider = speedHolder.GetNode<HSlider>("HSlider");
        var speedEdit = speedHolder.GetNode<LineEdit>("LineEdit");

        void displaySpeed(double speed)
        {
            if (!IsInstanceValid(speedSlider))
            {
                return;
            }

            speed *= 100;

            double rounded = Math.Round(speed * 10) / 10;

            if (Math.Abs(rounded - speed) <= Mathf.Epsilon)
            {
                speed = rounded;
            }

            speedSlider.SetValueNoSignal(speed);
            speedEdit.Text = speed.ToString(CultureInfo.InvariantCulture);
            showTimes();
        }

        displaySpeed(Lobby.Speed);

        Lobby.Instance.SpeedChanged += displaySpeed;

        void applySpeed()
        {
            if (!double.TryParse(speedEdit.Text, CultureInfo.InvariantCulture, out double value))
            {
                value = 100;
            }

            value = Math.Clamp(value, 25, 1000) / 100;

            Lobby.SetSpeed(value);

            if (SoundManager.Map?.Name == Map.Name && SoundManager.Song.Playing)
            {
                SoundManager.Song.PitchScale = (float)Lobby.Speed;
            }
        }

        speedEdit.FocusExited += applySpeed;
        speedEdit.TextSubmitted += (_) =>
        {
            applySpeed();
        };
        speedSlider.ValueChanged += (value) =>
        {
            speedEdit.Text = value.ToString(CultureInfo.InvariantCulture);
            applySpeed();
        };

        // StartFrom setup

        var startFromSlider = playHolder.GetNode<HSlider>("HSlider");
        var startFromEdit = playHolder.GetNode<LineEdit>("LineEdit");

        void displayStartFrom(double startFrom)
        {
            if (!IsInstanceValid(startFromSlider))
            {
                return;
            }

            int length = Map != null ? Map.Length : 1;

            startFromSlider.SetValueNoSignal(startFrom / length);
            startFromEdit.Text = util.String.FormatTime(startFrom / 1000);
            startButton.Text = $"START{(startFrom > 0 ? $" ({startFromEdit.Text})" : "")}";
        }

        Lobby.Instance.StartFromChanged += displayStartFrom;

        void applyStartFrom(string input = null, bool seek = true)
        {
            double value;

            // The box shows whole seconds. Leaving it unchanged must not round the time that was set
            if (input == null && startFromEdit.Text == util.String.FormatTime(Lobby.StartFrom / 1000))
            {
                value = Math.Clamp(Lobby.StartFrom, 0, Map.Length);
            }
            else
            {
                input ??= startFromEdit.Text == "" ? startFromEdit.PlaceholderText : startFromEdit.Text;
                value = util.Misc.ParseTimeInput(input, Map.Length);
            }

            Lobby.SetStartFrom(value);

            if (SoundManager.Map?.Name != Map.Name)
            {
                SoundManager.StartMapSelectionPlayback(Map);
            }

            if (seek && SoundManager.Song.Playing)
            {
                preview.Seek(Lobby.StartFrom);
                SoundManager.Song.Seek((float)Lobby.StartFrom / 1000);
            }
        }

        startFromEdit.FocusExited += () =>
        {
            applyStartFrom();
        };
        startFromEdit.TextSubmitted += (_) =>
        {
            applyStartFrom();
        };
        startFromSlider.ValueChanged += value =>
        {
            applyStartFrom((Math.Round(value * Map.Length) / 1000).ToString("F2", CultureInfo.InvariantCulture), false);
        };
        startFromSlider.DragEnded += changed =>
        {
            if (changed)
            {
                applyStartFrom();
            }
        };

        bookmarks = new BookmarkBar(startFromSlider);
        bookmarks.Chosen += time => applyStartFrom((time / 1000.0).ToString("F3", CultureInfo.InvariantCulture));

        //

        startButton.Pressed += () =>
        {
            Game.Play(Map, Lobby.Speed, Lobby.StartFrom, Lobby.CameraMode, Lobby.Modifiers);
        };

        // Leaderboard

        var lbExpandHover = lbExpand.GetNode<Panel>("Hover");

        void tweenExpandHover(bool show)
        {
            CreateTween()
                .SetEase(Tween.EaseType.Out)
                .SetTrans(Tween.TransitionType.Quart)
                .TweenProperty(lbExpandHover, "modulate", Color.Color8(255, 255, 255, (byte)(show ? 255 : 0)), 0.25);
        }

        lbExpand.MouseEntered += () =>
        {
            tweenExpandHover(true);
        };
        lbExpand.MouseExited += () =>
        {
            tweenExpandHover(false);
        };
        lbExpand.Pressed += () =>
        {
            toggleLeaderboard(true);
        };
        lbHide.Pressed += () =>
        {
            toggleLeaderboard(false);
        };

        //

        SkinManager.Instance.Loaded += UpdateSkin;

        UpdateSkin();
    }

    public override void _Process(double delta)
    {
        outlineMaterial?.SetShaderParameter("cursor_position", GetViewport().GetMousePosition());
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseButton && mouseButton.Pressed)
        {
            switch (mouseButton.ButtonIndex)
            {
                case MouseButton.Right:
                    toggleLeaderboard(false);
                    break;
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseButton && mouseButton.Pressed)
        {
            switch (mouseButton.ButtonIndex)
            {
                case MouseButton.Left:
                    toggleLeaderboard(false);
                    break;
            }
        }
    }

    public void Setup(Map map)
    {
        if (map == null)
            return;

        if (Name == map.Name)
        {
            // It can have been played or edited in the meantime
            UpdateInfo();
            return;
        }

        Map = map;
        Name = map.Name;

        // Transition

        Position = Vector2.Zero;
        Scale = Vector2.One;

        info.OffsetLeft -= 64;
        info.OffsetRight -= 64;
        actions.OffsetLeft -= 80;
        actions.OffsetRight -= 80;
        leaderboard.OffsetLeft -= 96;
        leaderboard.OffsetRight -= 96;

        Tween inTween = CreateTween().SetEase(Tween.EaseType.Out).SetParallel();
        inTween.SetTrans(Tween.TransitionType.Quint).TweenProperty(info, "offset_left", 0, 0.5);
        inTween.TweenProperty(info, "offset_right", 0, 0.5);
        inTween.SetTrans(Tween.TransitionType.Quart).TweenProperty(actions, "offset_left", 0, 0.6);
        inTween.TweenProperty(actions, "offset_right", 0, 0.6);
        inTween.SetTrans(Tween.TransitionType.Cubic).TweenProperty(leaderboard, "offset_left", 0, 0.7);
        inTween.TweenProperty(leaderboard, "offset_right", 0, 0.7);

        OffsetRight = 0;
        Position += Vector2.Left * 64;

        // Info

        mainLabelLines[0].Text = map.PrettyTitle;
        mainLabelLines[2].Text = I18n.TrF(CultureInfo.CurrentCulture, mappersFormat, map.PrettyMappers);

        UpdateInfo();

        artistLink.Visible = map.ArtistLink != "";
        artistLink.Text = string.Format(CultureInfo.CurrentCulture, artistLinkFormat, map.ArtistPlatform);

        artistLink.UpdateLink(map.ArtistLink);

        // Warn once per session for maps flagged as containing flashing lights
        if (map.EpilepsyWarning && epilepsy_warned.Add(map.Name))
        {
            _ = ToastNotification.Notify("Epilepsy warning: this map contains flashing lights that may trigger seizures", 1);
        }

        // Actions

        Lobby.SetStartFrom(0);

        LoadLeaderboard(map);

        preview.Setup(map, true);
    }

    /// <summary>
    /// Shows what can change while the map stays selected
    /// </summary>
    public void UpdateInfo()
    {
        Map map = Map;
        SkinProfile skin = SkinManager.Instance.Skin;
        Color difficultyColor = Constants.DIFFICULTY_COLORS[Math.Clamp(map.Difficulty, 0, Constants.DIFFICULTY_COLORS.Length - 1)];

        mainLabelLines[1].Text = map.DifficultyName;
        mainLabelLines[1].SelfModulate = difficultyColor;
        mainLabelLines[3].Text = string.IsNullOrEmpty(map.Tags) ? map.Name : $"{map.Name}\n{map.Tags}";

        string notes = I18n.TrF(CultureInfo.CurrentCulture, notesFormat, map.Notes.Length);
        extraLabelLines[1].Text = map.PlayCount > 0 ? $"{notes} · {I18n.TrN("{0} attempt", "{0} attempts", map.PlayCount, map.PlayCount)}" : notes;

        estimatedBpm = 0;
        showTimes();

        if (map.Bpm <= 0)
        {
            _ = estimateBpm(map);
        }

        coverBackground.SelfModulate = difficultyColor;
        cover.Texture = map.LoadedCover;
        CoverLoader.Load(map, () => IsInstanceValid(this) && Map == map, texture => cover.Texture = texture);
        favoriteButton.TooltipText = map.Favorite ? "Unfavorite" : "Favorite";
        favoriteButton.Icon = map.Favorite ? skin.UnfavoriteButtonImage : skin.FavoriteButtonImage;
        updateVideoButton(map);
        bookmarks.Show(map);
    }

    private async Task estimateBpm(Map map)
    {
        double bpm = await MapTiming.EstimateInBackground(map);

        if (IsInstanceValid(this) && Map == map)
        {
            estimatedBpm = bpm;
            showTimes();
        }
    }

    /// <summary>
    /// Length and BPM at the chosen speed
    /// </summary>
    private void showTimes()
    {
        if (Map == null)
        {
            return;
        }

        double speed = Lobby.Speed;
        double bpm = Map.Bpm > 0 ? Map.Bpm : estimatedBpm;
        string length = util.String.FormatTime(Map.Length / 1000 / speed);

        // "~" for numbers that are only worked out from the notes
        extraLabelLines[0].Text =
            bpm > 0 ? $"{length} · {(Map.Bpm > 0 ? "" : "~")}{(bpm * speed).ToString("0.#", CultureInfo.CurrentCulture)} BPM" : length;
    }

    public void Refresh()
    {
        Setup(Map);
        LoadLeaderboard(Map);
    }

    public void LoadLeaderboard(Map map)
    {
        // Leaderboard

        Leaderboard = Leaderboard.Load(map.Name, ScoreConverter.NoteTimes(map));

        leaderboard.Visible = Leaderboard.Valid && Leaderboard.ScoreCount > 0;

        foreach (Node child in lbContainer.GetChildren())
        {
            lbContainer.RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < Math.Min(8, Leaderboard.ScoreCount); i++)
        {
            ScorePanel panel = leaderboardScoreTemplate.Instantiate<ScorePanel>();

            lbContainer.AddChild(panel);
            panel.Setup(Leaderboard.Scores[i]);
            panel.GetNode<ColorRect>("Background").Color = Color.Color8(255, 255, 255, (byte)(i % 2 * 8));

            panel.Button.Pressed += () =>
            {
                toggleLeaderboard(false);
            };
        }
    }

    public Tween Transition(bool show)
    {
        Tween tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic).SetParallel();
        float time = show ? 0.4f : 0.3f;

        PivotOffset = Size / 2;

        tween.TweenProperty(this, "modulate", Color.Color8(255, 255, 255, (byte)(show ? 255 : 0)), time);
        tween.TweenProperty(this, "position", show ? Vector2.Zero : Vector2.Down * 24, time);
        tween.TweenProperty(this, "scale", Vector2.One * (show ? 1f : 0.9f), time);
        tween.Chain();

        return tween;
    }

    public void UpdateSkin(SkinProfile skin = null)
    {
        skin ??= SkinManager.Instance.Skin;

        coverBackground.Texture = skin.MapInfoCoverBackgroundImage;
        speedPresets.GetNode("MinusMinus").GetNode<SpeedPresetButton>("SpeedPresetButton").Icon = skin.SpeedPresetMinusMinusButtonImage;
        speedPresets.GetNode("Minus").GetNode<SpeedPresetButton>("SpeedPresetButton").Icon = skin.SpeedPresetMinusButtonImage;
        speedPresets.GetNode("Middle").GetNode<SpeedPresetButton>("SpeedPresetButton").Icon = skin.SpeedPresetMiddleButtonImage;
        speedPresets.GetNode("Plus").GetNode<SpeedPresetButton>("SpeedPresetButton").Icon = skin.SpeedPresetPlusButtonImage;
        speedPresets.GetNode("PlusPlus").GetNode<SpeedPresetButton>("SpeedPresetButton").Icon = skin.SpeedPresetPlusPlusButtonImage;
    }

    private void toggleLeaderboard(bool show)
    {
        lbExpand.Visible = !show;
        lbHide.Visible = show;
        lbScrollContainer.VerticalScrollMode = show ? ScrollContainer.ScrollMode.Auto : ScrollContainer.ScrollMode.ShowNever;

        foreach (Node node in lbContainer.GetChildren())
        {
            if (node is ScorePanel panel)
            {
                panel.Button.Visible = show;
            }
        }

        Tween tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quart).SetParallel();

        tween.TweenProperty(leaderboard, "offset_top", -100 * (show ? Math.Min(4, Leaderboard.ScoreCount) : 1), 0.25);
        tween.TweenProperty(dim, "color", Color.Color8(0, 0, 0, (byte)(show ? 128 : 0)), 0.25);

        if (!show)
        {
            tween.TweenProperty(lbScrollContainer, "scroll_vertical", 0, 0.15);
        }
    }
}

using System;
using System.ComponentModel;
using Godot;
using Updatum;
using util;

public partial class Loading : BaseScene
{
    private Color opaque = new(1, 1, 1, 1);
    private Color transparent = new(1, 1, 1, 0);

    [Export]
    private ColorRect background;

    [Export]
    private TextureRect splash;

    [Export]
    private Label progressLabel;

    [Export]
    private Panel progressBar;

    [Export]
    private Panel progressBarFill;

    private ShaderMaterial splashMaterial;

    // The intro opens on the original Rhythia splash, then turns it into the Rhythia Plus one: the plus
    // icon drops onto the logo and the word "plus" slides out from behind "rhythia". The pieces are cut
    // from the 1280x720 splash images and laid out in that pixel space (see buildPlusIntro).
    private const float splashWidth = 1280;
    private const float splashHeight = 720;

    private static readonly Vector2 squareStart = new(196, 205);
    private static readonly Vector2 squareEnd = new(166, 205);
    private static readonly Vector2 rhythiaStart = new(530, 288);
    private static readonly Vector2 rhythiaSmallEnd = new(560, 300);
    private static readonly Vector2 plusIconEnd = new(374, 323);
    private static readonly Vector2 plusWordEnd = new(975, 300);
    private const float rhythiaEndScale = 0.8f;

    private Control introCanvas;
    private TextureRect introSquare;
    private TextureRect introRhythia;
    private TextureRect introRhythiaSmall;
    private TextureRect introPlusIcon;
    private TextureRect introPlusWord;
    private Control introPlusWordClip;

    public override async void _Ready()
    {
        base._Ready();

        splashMaterial = splash.Material as ShaderMaterial;
        splashMaterial.SetShaderParameter("shift", 0);

        buildPlusIntro();

        progressLabel.Modulate = transparent;
        progressBar.Modulate = transparent;

        bool updateFound = false;
        try
        {
            updateFound = await Releases.CheckForUpdatesAsync();
        }
        catch (Exception ex)
        {
            Logger.Log($"Could not get latest release: {ex.Message}");
        }

        if (updateFound)
        {
            var popup = new OptionPopup("Update Found", "Would you like to download the new version?");

            popup.AddOption("Update", Callable.From(updateStep));
            popup.AddOption("Cancel", Callable.From(mapInitializeStep));

            popup.Canceled += mapInitializeStep;

            popup.Show();
        }
        else
        {
            mapInitializeStep();
        }
    }

    public void UpdateProgressBar(float progress)
    {
        progressBarFill.AnchorRight = progress;
    }

    public void UpdateProgressLabel(string label)
    {
        progressLabel.Text = label;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (introCanvas == null || !introCanvas.Visible)
        {
            return;
        }

        // Match the splash TextureRect's "keep aspect centered" fit
        Rect2 area = splash.GetGlobalRect();
        float scale = Math.Min(area.Size.X / splashWidth, area.Size.Y / splashHeight);

        introCanvas.Scale = Vector2.One * scale;
        introCanvas.Position = area.Position + (area.Size - new Vector2(splashWidth, splashHeight) * scale) / 2;
    }

    private static TextureRect introLayer(Control parent, string texture, Vector2 position)
    {
        var tex = GD.Load<Texture2D>($"res://textures/{texture}");
        var rect = new TextureRect
        {
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = position,
            Size = tex.GetSize(),
        };

        parent.AddChild(rect);

        return rect;
    }

    private void buildPlusIntro()
    {
        introCanvas = new Control
        {
            Name = "PlusIntro",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(splashWidth, splashHeight),
            Visible = false,
        };
        splash.AddSibling(introCanvas);

        introSquare = introLayer(introCanvas, "splash_square.png", squareStart);

        // "rhythia" at its original size, cross-faded into the smaller copy from the plus splash as it shrinks
        introRhythia = introLayer(introCanvas, "splash_rhythia.png", rhythiaStart);
        introRhythiaSmall = introLayer(introCanvas, "splash_rhythia_small.png", rhythiaSmallStart());
        introRhythiaSmall.Scale = Vector2.One / rhythiaEndScale;
        introRhythiaSmall.Modulate = transparent;

        // "plus" is clipped at the end of "rhythia" so it looks like it slides out from behind it
        introPlusWordClip = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            Position = new Vector2(944, 280),
            Size = new Vector2(splashWidth - 944, 160),
        };
        introCanvas.AddChild(introPlusWordClip);

        introPlusWord = introLayer(introPlusWordClip, "splash_plus_word.png", plusWordHidden());
        introPlusWord.Modulate = transparent;

        introPlusIcon = introLayer(introCanvas, "splash_plus_icon.png", plusIconStart());
        introPlusIcon.PivotOffset = introPlusIcon.Size / 2;
        introPlusIcon.Modulate = transparent;
    }

    // Where the small "rhythia" must sit at 1.25x so its glyphs overlap the original one
    private static Vector2 rhythiaSmallStart()
    {
        // Glyph top-left inside each crop: (6, 5) in the original, (6, 6) in the small one
        Vector2 glyphs = rhythiaStart + new Vector2(6, 5);

        return glyphs - new Vector2(6, 6) / rhythiaEndScale;
    }

    // Rhythia's crop is scaled around its top-left, so move it to keep its glyphs on the small copy's
    private static Vector2 rhythiaEnd() => rhythiaSmallEnd + new Vector2(6, 6) - new Vector2(6, 5) * rhythiaEndScale;

    private static Vector2 plusIconStart() => plusIconEnd - new Vector2(0, 420);

    private Vector2 plusWordFinal() => plusWordEnd - introPlusWordClip.Position;

    private Vector2 plusWordHidden() => new(-230, plusWordFinal().Y);

    private Tween enter()
    {
        const double splitTime = 1.2;
        const double fallTime = 0.65;
        const double slideStart = splitTime + 0.55;
        const double slideTime = 0.6;

        var inTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetParallel();
        inTween.TweenProperty(background, "color", Color.FromHtml("#060509"), 1);
        inTween.TweenProperty(progressLabel, "modulate", opaque, 0.5);
        inTween.TweenProperty(progressBar, "modulate", opaque, 0.5);

        // 1. The original intro: logo and text split apart from the middle seam
        inTween
            .TweenMethod(
                Callable.From(
                    (float shift) =>
                    {
                        splashMaterial.SetShaderParameter("shift", shift);
                    }
                ),
                0.2,
                1.0,
                splitTime
            )
            .SetTrans(Tween.TransitionType.Quint)
            .SetEase(Tween.EaseType.Out);

        // Swap the single splash image for the separate pieces, which start exactly where it ends
        inTween
            .TweenCallback(
                Callable.From(() =>
                {
                    // Not hidden: its rect still places the pieces
                    splash.Texture = null;
                    introCanvas.Visible = true;
                    _Process(0);
                })
            )
            .SetDelay(splitTime);

        // 2. The plus drops onto the logo while logo and text make room for it
        inTween
            .TweenProperty(introPlusIcon, "position", plusIconEnd, fallTime)
            .SetDelay(splitTime)
            .SetTrans(Tween.TransitionType.Bounce)
            .SetEase(Tween.EaseType.Out);
        inTween.TweenProperty(introPlusIcon, "modulate", opaque, 0.15).SetDelay(splitTime);
        introPlusIcon.RotationDegrees = -90;
        inTween
            .TweenProperty(introPlusIcon, "rotation_degrees", 0f, fallTime * 0.6)
            .SetDelay(splitTime)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);

        inTween
            .TweenProperty(introSquare, "position", squareEnd, 0.5)
            .SetDelay(splitTime)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut);

        foreach (
            (TextureRect rect, Vector2 position, Vector2 scale) in new[]
            {
                (introRhythia, rhythiaEnd(), Vector2.One * rhythiaEndScale),
                (introRhythiaSmall, rhythiaSmallEnd, Vector2.One),
            }
        )
        {
            inTween
                .TweenProperty(rect, "position", position, 0.5)
                .SetDelay(splitTime)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.InOut);
            inTween.TweenProperty(rect, "scale", scale, 0.5).SetDelay(splitTime).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        }

        inTween.TweenProperty(introRhythia, "modulate", transparent, 0.4).SetDelay(splitTime + 0.1);
        inTween.TweenProperty(introRhythiaSmall, "modulate", opaque, 0.4).SetDelay(splitTime + 0.1);

        // 3. "plus" slides out from behind "rhythia"
        inTween
            .TweenProperty(introPlusWord, "position", plusWordFinal(), slideTime)
            .SetDelay(slideStart)
            .SetTrans(Tween.TransitionType.Expo)
            .SetEase(Tween.EaseType.Out);
        inTween.TweenProperty(introPlusWord, "modulate", opaque, slideTime * 0.5).SetDelay(slideStart);

        // Short hold on the finished logo before the menu can take over
        inTween.TweenInterval(slideStart + slideTime + 0.25);

        return inTween;
    }

    private void exit()
    {
        var outTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetParallel();
        outTween.TweenProperty(background, "color", Color.Color8(0, 0, 0), 0.25);
        outTween
            .Chain()
            .TweenCallback(
                Callable.From(() =>
                {
                    SceneManager.Load("res://scenes/main_menu.tscn");
                })
            );
    }

    private async void updateStep()
    {
        enter();

        progressLabel.Text = I18n.Tr("Downloading {0} %", Releases.MANAGER.DownloadedPercentage);

        Releases.MANAGER.PropertyChanged += updateDownloadBar;
        Releases.MANAGER.DownloadCompleted += onDownloadCompleted;

        bool installed = await Releases.UpdateToLatest();

        Releases.MANAGER.PropertyChanged -= updateDownloadBar;
        Releases.MANAGER.DownloadCompleted -= onDownloadCompleted;

        if (!installed && IsInsideTree())
        {
            // Don't leave the player stuck on the download screen; continue into the game
            _ = ToastNotification.Notify("Could not install the update", 2);
            mapInitializeStep();
        }
    }

    // Updatum raises this on a thread-pool thread, so hop to the main thread before touching nodes
    private void onDownloadCompleted(object sender, UpdatumDownloadedAsset asset) =>
        Callable
            .From(() =>
            {
                if (IsInstanceValid(progressLabel))
                {
                    progressLabel.Text = I18n.Tr("Installing");
                }
            })
            .CallDeferred();

    private void mapInitializeStep()
    {
        int toSync = MapCache.FilesToSync.Value;
        bool allSynced = MapCache.FilesSynced.Value == toSync;

        if (allSynced)
        {
            progressLabel.Text = I18n.Tr("Done!");
            progressBarFill.AnchorRight = 1;
        }
        else
        {
            // The map cache counts from a worker thread: only flag the change there and draw it on the
            // main thread, once per frame at most
            bool updateQueued = false;

            void drawProgress()
            {
                updateQueued = false;

                if (allSynced || !IsInstanceValid(this) || !IsInsideTree())
                {
                    return;
                }

                int synced = MapCache.FilesSynced.Value;
                float progress = synced / (float)toSync;

                progressLabel.Text = I18n.Tr("Initializing maps ({0}/{1})", synced, toSync);
                progressBarFill.AnchorRight = progress;

                if (progress >= 1)
                {
                    allSynced = true;
                    progressLabel.Text = "Done!";
                }
            }

            MapCache.FilesSynced.ValueChanged += (_, _) =>
            {
                if (allSynced || updateQueued)
                {
                    return;
                }

                updateQueued = true;
                Callable.From(drawProgress).CallDeferred();
            };
        }

        var inTween = enter();

        inTween.Chain();

        inTween.TweenCallback(
            Callable.From(() =>
            {
                if (MapManager.Initialized)
                {
                    exit();
                }
                else
                {
                    MapManager.MapsInitialized += _ => Callable.From(exit).CallDeferred();
                }
            })
        );
    }

    private void updateDownloadBar(object _, PropertyChangedEventArgs @event)
    {
        if (@event.PropertyName == nameof(UpdatumManager.DownloadedPercentage))
        {
            CallDeferred("UpdateProgressLabel", I18n.Tr("Downloading {0} %", Releases.MANAGER.DownloadedPercentage));
            float progress = (float)Releases.MANAGER.DownloadedPercentage / 100;
            CallDeferred("UpdateProgressBar", progress);
        }
    }
}

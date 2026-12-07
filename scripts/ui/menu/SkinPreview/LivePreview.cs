using System;
using Godot;

/// <summary>
/// Plays a short looping pattern in the settings preview, so note, camera and cursor settings can be seen while
/// changing them: approach rate and distance, fade in and out, note size and opacity, pushback, field of view,
/// camera parallax, cursor scale and opacity, and the skin's note colors. One note per loop is missed on purpose
/// so <see cref="HudPreview"/> can show miss popups and the health bar. The skin's background, hit effect and HUD look
/// show like in game, laid out for the game window's shape and cut off at the sides, with the skin's video playing.
/// </summary>
public partial class LivePreview : Node3D
{
    private const float note_spacing_ms = 240;

    /// <summary>
    /// The note in the pattern the autoplay cursor misses, so misses show in the preview too
    /// </summary>
    public const int MISSED_NOTE = 7;

    private static readonly Vector2[] pattern =
    [
        new(-1, 1),
        new(1, 1),
        new(0, 0),
        new(1, -1),
        new(-1, -1),
        new(0, 1),
        new(1, 0),
        new(0, -1),
        new(-1, 0),
        new(1, 1),
        new(-1, 1),
        new(0, 0),
    ];

    private static readonly Transform3D hidden = new(Basis.Identity.Scaled(Vector3.Zero), Vector3.Zero);

    private Camera3D camera;
    private MeshInstance3D cursor;
    private MultiMeshInstance3D notes;
    private readonly StandardMaterial3D material = new();
    private Mesh noteMesh;
    private Vector3 cameraOrigin;
    private double time;
    private bool running;
    private HudPreview hud;
    private HitEffects hitEffects;

    // The skin's space, drawn on its own under the background like the game draws it
    private SubViewport spaceView;
    private string spaceName;

    // What the background was laid out for, to lay it out again when the view or the field of view changes
    private Vector2 backgroundView;
    private float backgroundFov;
    private float backgroundAspect;

    // The skin's background video, played only while the preview shows; the path is kept after a failed open so it
    // is not tried again every frame
    private VideoBackground video;
    private string videoPath;

    // When the video file was last written, so a reloaded skin reopens its video only when the file changed
    private DateTime videoStamp;

    /// <summary>
    /// A note reached the grid: true when the cursor hit it
    /// </summary>
    public event Action<int, bool> NoteJudged;

    /// <summary>
    /// The pattern starts over after the preview was hidden
    /// </summary>
    public event Action Restarted;

    /// <summary>
    /// Where the autoplay cursor is, in grid units (-1 to 1 per axis)
    /// </summary>
    public Vector2 CursorPosition { get; private set; }

    /// <summary>
    /// How many notes are drawn right now
    /// </summary>
    public int VisibleNotes { get; private set; }

    public override void _Ready()
    {
        Name = "LivePreview";

        camera = GetParent().GetNode<Camera3D>("Camera3D");
        cursor = GetParent().GetNode<MeshInstance3D>("Grid/Cursor");
        cameraOrigin = camera.Position;

        material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass;
        material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        material.DisableFog = true;
        material.DisableAmbientLight = true;
        material.VertexColorUseAsAlbedo = true;
        material.VertexColorIsSrgb = true;

        notes = new()
        {
            Name = "Notes",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Multimesh = new()
            {
                UseColors = true,
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                InstanceCount = pattern.Length,
            },
        };
        AddChild(notes);
        hud = new HudPreview();
        AddChild(hud);
        hitEffects = new HitEffects { Name = "HitEffects" };
        AddChild(hitEffects);
        NoteJudged += onNoteJudged;

        applySkin(SkinManager.Instance.Skin);
        SkinManager.Instance.Loaded += applySkin;

        // Scenes are cached: the menu leaves the tree for every song and comes back, but _Ready runs only once
        TreeEntered += () =>
        {
            applySkin(SkinManager.Instance.Skin);
            SkinManager.Instance.Loaded += applySkin;
        };
    }

    public override void _ExitTree()
    {
        SkinManager.Instance.Loaded -= applySkin;
        closeVideo();
    }

    private void applySkin(SkinProfile skin)
    {
        hitEffects.Setup(null, SettingsManager.Instance.Settings);

        // A reloaded skin keeps its playing video unless the file changed or was closed (see updateVideo); the skin is
        // loaded several times when a profile is switched, and opening a video waits for its first frame
        applyBackground();

        // After the HUD parts of the preview took the new skin's pictures
        Callable.From(hud.RefreshHud).CallDeferred();

        noteMesh = skin.NoteMesh;

        if (noteMesh == null)
        {
            return;
        }

        noteMesh = (Mesh)noteMesh.Duplicate();

        // Same material handling as the game's note renderer, so the skin's own note material is kept
        for (int i = 0; i < noteMesh.GetSurfaceCount(); i++)
        {
            if (noteMesh.SurfaceGetMaterial(i) is not StandardMaterial3D skinMaterial)
            {
                noteMesh.SurfaceSetMaterial(i, noteMesh.SurfaceGetMaterial(i) ?? material);
                continue;
            }

            var copy = (StandardMaterial3D)skinMaterial.Duplicate();
            copy.Transparency = BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass;
            copy.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            copy.DisableFog = true;
            copy.DisableAmbientLight = true;
            copy.VertexColorUseAsAlbedo = true;
            copy.VertexColorIsSrgb = true;
            noteMesh.SurfaceSetMaterial(i, copy);
        }

        notes.Multimesh.Mesh = noteMesh;
    }

    /// <summary>
    /// Shows the skin's background pictures, color and moving shapes behind the preview, like in game
    /// </summary>
    private void applyBackground()
    {
        SkinProfile skin = SkinManager.Instance.Skin;

        if (!BackgroundEffects.Wanted(skin))
        {
            Background?.GetParent()?.RemoveChild(Background);
            Background?.QueueFree();
            Background = null;
            removeSpace();
            closeVideo();

            return;
        }

        if (Background == null || !IsInstanceValid(Background))
        {
            Background = new BackgroundEffects();
            camera.AddChild(Background);
        }

        updateVideo(skin);
        backgroundView = GetViewport().GetVisibleRect().Size;
        backgroundFov = camera.Fov;
        backgroundAspect = gameAspect();
        Background.Setup(null, backgroundFov, backgroundView, video, this, backgroundAspect);
        applySpace(skin);
    }

    /// <summary>
    /// The preview has a viewport of its own, so it does not notice by itself when the settings are closed
    /// </summary>
    private bool shown =>
        IsVisibleInTree()
        && (SettingsMenu.Instance == null || (SettingsMenu.Instance.WasSkinPreviewToggled && SettingsMenu.Instance.IsVisibleInTree()));

    /// <summary>
    /// The shape of the game window, which the game lays the skin's background out for
    /// </summary>
    private float gameAspect()
    {
        Vector2 window = GetTree().Root.GetVisibleRect().Size;

        return window.X > 0 && window.Y > 0 ? window.X / window.Y : 16f / 9;
    }

    /// <summary>
    /// The background video the preview should play now, or null
    /// </summary>
    private string wantedVideo(SkinProfile skin) =>
        shown && skin.BackgroundVideo != null && skin.BackgroundLayers.Exists(layer => layer.Layer.File == BackgroundLayer.VIDEO)
            ? skin.BackgroundVideo
            : null;

    private void updateVideo(SkinProfile skin)
    {
        string wanted = wantedVideo(skin);
        DateTime stamp = wanted != null ? System.IO.File.GetLastWriteTimeUtc(wanted) : default;

        // A new video file at the same path (a reinstalled skin) is opened again, and so is one closed to replace it
        if (wanted == videoPath && stamp == videoStamp && video?.Closed != true)
        {
            return;
        }

        closeVideo();
        videoPath = wanted;
        videoStamp = stamp;
        video = wanted != null ? VideoBackground.Open(wanted) : null;
    }

    private void closeVideo()
    {
        video?.Dispose();
        video = null;
        videoPath = null;
        videoStamp = default;
    }

    /// <summary>
    /// Draws the space the game shows with the skin, when it shows through the skin's background
    /// </summary>
    private void applySpace(SkinProfile skin)
    {
        bool filled = skin.Style.BackgroundColor != null && SettingsManager.Instance.Settings.GameSpace.Value == "skin";

        if (filled && skin.Style.SpaceOpacity <= 0)
        {
            removeSpace();
            Background.ShowSpace(null);

            return;
        }

        if (spaceView == null)
        {
            spaceView = new SubViewport
            {
                Name = "SpaceView",
                OwnWorld3D = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            };
            AddChild(spaceView);
        }

        spaceView.Size = (Vector2I)backgroundView;
        BaseSpace next = SkinManager.NewGameSpace(skin, out string name);

        if (Space == null || !IsInstanceValid(Space) || name != spaceName)
        {
            Space?.QueueFree();
            Space = next;
            spaceName = name;
            spaceView.AddChild(Space);
        }
        else
        {
            next.Free();
        }

        Space.Load();
        Background.ShowSpace(spaceView.GetTexture());
    }

    private void removeSpace()
    {
        spaceView?.QueueFree();
        spaceView = null;
        Space = null;
        spaceName = null;
    }

    /// <summary>
    /// The space drawn under the preview's background, or null when none shows
    /// </summary>
    public BaseSpace Space { get; private set; }

    private void onNoteJudged(int index, bool hit)
    {
        if (!hit)
        {
            return;
        }

        Color[] colors = SkinManager.Instance.Skin.NoteColors;
        Color color = colors.Length > 0 ? colors[index % colors.Length] : Colors.White;
        hitEffects.Spawn(pattern[index], color);
        Background?.NoteHit(color);
    }

    /// <summary>
    /// The background shown behind the preview, or null when the skin has none
    /// </summary>
    public BackgroundEffects Background { get; private set; }

    public override void _Process(double delta)
    {
        bool shown = this.shown;

        // The space and the video are drawn only while the preview shows
        spaceView?.RenderTargetUpdateMode = shown ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;

        if (!shown)
        {
            running = false;
            closeVideo();
            return;
        }

        video?.Update();

        if (
            Background != null
            && (
                GetViewport().GetVisibleRect().Size != backgroundView
                || !Mathf.IsEqualApprox(camera.Fov, backgroundFov)
                || !Mathf.IsEqualApprox(gameAspect(), backgroundAspect)
                || wantedVideo(SkinManager.Instance.Skin) != videoPath
            )
        )
        {
            applyBackground();
        }

        var settings = SettingsManager.Instance.Settings;
        double loop = pattern.Length * note_spacing_ms;

        if (!running)
        {
            running = true;
            time = 0;
            Restarted?.Invoke();
        }

        double previous = time;
        time = (time + Math.Min(delta, 0.1) * 1000) % loop;
        judgeNotes(previous, loop);

        updateCursor(settings, loop);
        updateCamera(settings);
        renderNotes(settings, loop);
    }

    private void updateCursor(SettingsProfile settings, double loop)
    {
        // Glide from the last note to the next one like autoplay does
        int next = (int)Math.Ceiling(time / note_spacing_ms) % pattern.Length;
        int previous = (next - 1 + pattern.Length) % pattern.Length;
        double sinceLast = time - Math.Floor(time / note_spacing_ms) * note_spacing_ms;
        float t = (float)(sinceLast / note_spacing_ms);
        t = t * t * (3 - 2 * t);

        CursorPosition = target(previous).Lerp(target(next), t).Clamp(-Constants.BOUNDS, Constants.BOUNDS);

        float scale = (float)(double)settings.CursorScale;
        cursor.Position = new(CursorPosition.X, CursorPosition.Y, cursor.Position.Z);
        cursor.Scale = new(scale, scale, 1);
        cursor.Transparency = 1 - (float)(double)settings.CursorOpacity;
    }

    /// <summary>
    /// Where the cursor heads for a note: on it, or off to the side for the missed one
    /// </summary>
    private static Vector2 target(int index) => index == MISSED_NOTE ? pattern[index] * -0.35f : pattern[index];

    private void judgeNotes(double previous, double loop)
    {
        for (int i = 0; i < pattern.Length; i++)
        {
            double due = (i + 1) * note_spacing_ms % loop;
            bool reached = time >= previous ? previous < due && due <= time : due > previous || due <= time;

            if (reached)
            {
                NoteJudged?.Invoke(i, i != MISSED_NOTE);
            }
        }
    }

    /// <summary>
    /// Grid position of a pattern note
    /// </summary>
    public static Vector2 NotePosition(int index) => pattern[index];

    private void updateCamera(SettingsProfile settings)
    {
        float parallax = (float)(double)settings.CameraParallax;

        camera.Fov = (float)(double)settings.FoV;
        camera.Position = cameraOrigin + new Vector3(CursorPosition.X, CursorPosition.Y, 0) * parallax;
    }

    private void renderNotes(SettingsProfile settings, double loop)
    {
        float ar = (float)(double)settings.ApproachRate;
        float ad = (float)(double)settings.ApproachDistance;
        float at = (float)(double)settings.ApproachTime;
        float noteSize = (float)(double)settings.NoteSize;
        float fadeIn = (float)(double)settings.FadeIn / 100;
        float fadeOut = (float)(double)settings.FadeOut / 100;
        float noteOpacity = (float)(double)settings.NoteOpacity;
        float opacityExponent = Math.Max(Mathf.Epsilon, (float)(double)settings.NoteOpacityExponent);
        bool pushback = settings.Pushback;
        float hitWindowDepth = pushback ? (float)Constants.HIT_WINDOW * ar / 1000 : 0;
        Color[] colors = SkinManager.Instance.Skin.NoteColors;
        Basis basis = Basis.Identity.Scaled(Vector3.One * noteSize / 2);

        VisibleNotes = 0;

        for (int i = 0; i < pattern.Length; i++)
        {
            // Each note comes round once per loop; pick the next time it is due
            double due = (i + 1) * note_spacing_ms;
            double until = (due - time + loop) % loop;

            if (until <= 0 || until > at * 1000)
            {
                notes.Multimesh.SetInstanceTransform(i, hidden);
                continue;
            }

            float depth = (float)until / (1000 * at) * ad;
            float progress = 1 - Math.Max(0, (depth + hitWindowDepth) / (ad + hitWindowDepth));
            float opacity = 1;

            if (fadeIn > 0)
            {
                opacity = Math.Min(1, progress / fadeIn);
            }

            if (fadeOut > 0)
            {
                opacity -= 1 - Math.Min(1, (1 - progress) / fadeOut);
            }

            Color color = colors.Length > 0 ? colors[i % colors.Length] : Colors.White;
            color.A = Math.Clamp((float)Math.Pow(Math.Max(0, opacity * noteOpacity), opacityExponent), 0, 1);

            notes.Multimesh.SetInstanceTransform(i, new(basis, new(pattern[i].X, pattern[i].Y, -depth)));
            notes.Multimesh.SetInstanceColor(i, color);
            VisibleNotes++;
        }
    }
}

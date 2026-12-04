using System;
using Godot;

/// <summary>
/// Plays a short looping pattern in the settings preview, so note, camera and cursor settings can be seen while
/// changing them: approach rate and distance, fade in and out, note size and opacity, pushback, field of view,
/// camera parallax, cursor scale and opacity, and the skin's note colors. One note per loop is missed on purpose
/// so <see cref="HudPreview"/> can show miss popups and the health bar.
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
        AddChild(new HudPreview());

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
    }

    private void applySkin(SkinProfile skin)
    {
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

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || SettingsMenu.Instance?.WasSkinPreviewToggled == false)
        {
            running = false;
            return;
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

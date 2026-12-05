using System;
using Godot;

public partial class BaseSpace : Node3D
{
    public bool Playing = false;

    public Camera3D Camera;
    public WorldEnvironment WorldEnvironment;
    public ImageTexture Cover;
    public Color NoteHitColor = new(0xffffffff);
    public bool CustomColor;

    public override void _Ready()
    {
        base._Ready();

        Camera = (Camera3D)FindChild("Camera3D", false);

        if (Camera == null)
        {
            Camera = new() { Fov = 70 };
            AddChild(Camera);
        }

        WorldEnvironment = GetNode<WorldEnvironment>("WorldEnvironment");
    }

    private void onHitResultChanged(int noteIndex, HitResult hitResult)
    {
        if (hitResult == HitResult.Hit)
        {
            OnHit(Game.Instance.Runner.Attempt.Combo);
        }
    }

    public override void _ExitTree()
    {
        if (Game.Instance?.Runner != null)
        {
            Game.Instance.Runner.HitResultChanged -= onHitResultChanged;
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        CustomColor = SettingsManager.Instance.Settings.CustomSpaceColor;

        if (Playing)
        {
            if (SettingsManager.Instance.Settings.SpaceHitEffects)
            {
                NoteHitColor = NoteHitColor.Lerp(Game.Attempt.LastHitColour, Math.Min(1, (float)delta * 8));
            }
            else if (CustomColor)
            {
                NoteHitColor = (Color)SettingsManager.Instance.Settings.SpaceColor.GetVariant();
            }
        }
    }

    public virtual void OnHit(uint combo) { }

    public virtual void Load()
    {
        var skin = SkinManager.Instance.Skin;
        if (CustomColor)
        {
            NoteHitColor = (Color)SettingsManager.Instance.Settings.SpaceColor.GetVariant();
        }
        else
        {
            NoteHitColor = skin.NoteColors[^1];
        }
    }

    public virtual void UpdateMap(Map map)
    {
        Cover = ImageTexture.CreateFromImage(map.Cover.GetImage());
    }

    /// <summary>
    /// Average colour of the visible pixels of <paramref name="image"/>, or null if it has none
    /// </summary>
    protected static Color? AverageColor(Image image)
    {
        if (image == null || image.IsEmpty())
        {
            return null;
        }

        image = (Image)image.Duplicate();

        if (image.IsCompressed() && image.Decompress() != Error.Ok)
        {
            return null;
        }

        // Sample a small copy: reading every pixel of a large cover hitches the main thread
        const int sample_side = 64;

        if (image.GetWidth() > sample_side || image.GetHeight() > sample_side)
        {
            image.Resize(sample_side, sample_side, Image.Interpolation.Nearest);
        }

        image.Convert(Image.Format.Rgba8);

        byte[] data = image.GetData();
        long r = 0,
            g = 0,
            b = 0;
        int count = 0;

        for (int i = 0; i + 3 < data.Length; i += 4)
        {
            if (data[i + 3] == 0)
            {
                continue;
            }

            r += data[i];
            g += data[i + 1];
            b += data[i + 2];
            count++;
        }

        return count == 0 ? null : new Color(r / 255f / count, g / 255f / count, b / 255f / count);
    }

    public virtual void UpdateState(bool playing)
    {
        Playing = playing;
        Camera.Current = !Playing;

        if (Playing && Game.Instance?.Runner != null)
        {
            Game.Instance.Runner.HitResultChanged -= onHitResultChanged;
            Game.Instance.Runner.HitResultChanged += onHitResultChanged;
        }
    }
}

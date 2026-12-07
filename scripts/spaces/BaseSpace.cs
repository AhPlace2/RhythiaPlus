using System;
using Godot;

public partial class BaseSpace : Node3D
{
    public bool Playing = false;

    public Camera3D Camera;
    public WorldEnvironment WorldEnvironment;
    public Texture2D Cover;
    public Color NoteHitColor = new(0xffffffff);
    public bool CustomColor;

    /// <summary>
    /// Seconds the space has been moving, at the speed from the settings
    /// </summary>
    protected double Clock { get; private set; } = Time.GetTicksMsec() / 1000.0;

    /// <summary>
    /// Seconds to move this frame, at the speed from the settings
    /// </summary>
    protected double Step { get; private set; }

    private double particleSpeed = 1;
    private const string own_speed = "own_speed";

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
        Step = delta * SettingsManager.Instance.Settings.SpaceSpeed;
        Clock += Step;
        updateParticles(SettingsManager.Instance.Settings.SpaceSpeed);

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

    private void updateParticles(double speed)
    {
        if (speed == particleSpeed)
        {
            return;
        }

        foreach (Node node in FindChildren("*", owned: false))
        {
            // Their own speed is kept in the node, for when the setting goes through 0
            if (node is GpuParticles3D or CpuParticles3D)
            {
                if (!node.HasMeta(own_speed))
                {
                    node.SetMeta(own_speed, node.Get("speed_scale"));
                }

                node.Set("speed_scale", node.GetMeta(own_speed).AsDouble() * speed);
            }
        }

        particleSpeed = speed;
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

    private Map nextMap;

    /// <summary>
    /// Calls <see cref="UpdateMap"/> once the cover of <paramref name="map"/> is loaded, without holding up the menu
    /// </summary>
    public void ShowMap(Map map)
    {
        nextMap = map;
        CoverLoader.Load(map, () => IsInstanceValid(this) && IsInsideTree() && !Playing && nextMap == map, _ => UpdateMap(map));
    }

    public virtual void UpdateMap(Map map)
    {
        // Only menus show it
        Cover = Playing ? null : map.Cover;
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

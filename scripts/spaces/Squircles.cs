using Godot;

namespace spaces;

public partial class Squircles : BaseSpace
{
    private CpuParticles3D particlesNear;
    private CpuParticles3D particlesFar;

    private Color defaultEnvironmentColor;
    private Color defaultParticleColor;
    private bool hasCover;

    public override void _Ready()
    {
        base._Ready();

        particlesNear = GetNode<CpuParticles3D>("ParticlesNear");
        particlesFar = GetNode<CpuParticles3D>("ParticlesFar");

        defaultEnvironmentColor = WorldEnvironment.Environment.BackgroundColor;
        defaultParticleColor = particlesNear.Color;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (Playing)
        {
            updateColor(NoteHitColor);
        }
        else
        {
            Viewport viewport = GetViewport();
            Vector2 centerOffset = viewport.GetMousePosition() - viewport.GetVisibleRect().Size / 2;

            Camera.Position = new Vector3(centerOffset.X, centerOffset.Y, 0) / 40000;
        }
    }

    public override void UpdateMap(Map map)
    {
        base.UpdateMap(map);

        // Cover is never null (maps without one get the default texture)
        hasCover = map.Cover != Map.DefaultCover;

        Color color = defaultParticleColor;

        if (!Playing && hasCover)
        {
            color = AverageColor(Cover.GetImage()) ?? defaultParticleColor;
        }

        updateColor(color);
    }

    private void updateColor(Color color)
    {
        var darkened = color.Darkened(0);
        if (!Playing || !CustomColor)
        {
            darkened = color.Darkened(0.9f);
        }

        WorldEnvironment.Environment.BackgroundColor = Playing ? darkened : (hasCover ? darkened : defaultEnvironmentColor);
        particlesNear.Color = color.Lightened(0.1f);
        particlesFar.Color = particlesNear.Color;
    }
}

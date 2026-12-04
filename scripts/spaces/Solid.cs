using Godot;

namespace spaces;

public partial class Solid : BaseSpace
{
    private Color defaultEnvironmentColor;
    private bool hasCover;

    public override void _Ready()
    {
        base._Ready();

        defaultEnvironmentColor = WorldEnvironment.Environment.BackgroundColor;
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
            var viewport = GetViewport();
            var centerOffset = viewport.GetMousePosition() - viewport.GetVisibleRect().Size / 2;

            Camera.Position = new Vector3(centerOffset.X, centerOffset.Y, 0) / 40000;
        }
    }

    public override void UpdateMap(Map map)
    {
        base.UpdateMap(map);

        // Cover is never null (maps without one get the default texture)
        hasCover = map.Cover != Map.DefaultCover;

        var color = defaultEnvironmentColor;

        if (!Playing && hasCover)
        {
            color = AverageColor(Cover.GetImage()) ?? defaultEnvironmentColor;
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
    }
}

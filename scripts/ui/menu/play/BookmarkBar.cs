using System;
using Godot;

/// <summary>
/// Lies over the slider for the start time and shows the map's bookmarks on it. A click on one starts from there, a
/// right click adds or removes one.
/// </summary>
public partial class BookmarkBar : Control
{
    private const float reach = 7;
    private const string hint = "Right-click to add or remove a bookmark";
    private static readonly Color color = new(1, 0.75f, 0.2f);

    public event Action<int> Chosen;

    private readonly HSlider slider;
    private Map map;
    private int hovered = -1;

    // Godot creates scripts without arguments
    private BookmarkBar() { }

    public BookmarkBar(HSlider slider)
    {
        this.slider = slider;
        Name = "Bookmarks";
        MouseFilter = MouseFilterEnum.Ignore;
        slider.AddChild(this);
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        slider.TooltipText = hint;

        // Runs before the slider itself takes the click
        slider.GuiInput += input;
        slider.MouseExited += () => hover(-1);
    }

    public void Show(Map map)
    {
        this.map = map;
        hover(-1);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (map == null)
        {
            return;
        }

        foreach (int time in map.GetBookmarks())
        {
            float x = TimeToX(time);
            float size = time == hovered ? 7 : 5;

            DrawLine(new(x, 0), new(x, Size.Y / 2), color, 2);
            DrawColoredPolygon([new(x - size, -size), new(x + size, -size), new(x, size)], color);
        }
    }

    // The middle of the grabber doesn't reach the ends of the slider
    public float TimeToX(int time) => grabber / 2 + Math.Clamp((float)time / Math.Max(1, map.Length), 0, 1) * (Size.X - grabber);

    private float grabber => slider.GetThemeIcon("grabber")?.GetWidth() ?? 0;

    private void input(InputEvent @event)
    {
        if (map == null || map.Length <= 0)
        {
            return;
        }

        if (@event is InputEventMouseMotion motion)
        {
            hover(nearest(motion.Position.X));
            return;
        }

        if (@event is not InputEventMouseButton { Pressed: true } button)
        {
            return;
        }

        int near = nearest(button.Position.X);

        if (button.ButtonIndex == MouseButton.Right)
        {
            if (near >= 0)
            {
                map.RemoveBookmark(near);
            }
            else
            {
                float ratio = Math.Clamp((button.Position.X - grabber / 2) / Math.Max(1, Size.X - grabber), 0, 1);
                map.AddBookmark((int)(ratio * map.Length));
            }

            MapCache.UpdateMap(map);
            hover(-1);
            QueueRedraw();
            slider.AcceptEvent();
        }
        else if (button.ButtonIndex == MouseButton.Left && near >= 0)
        {
            Chosen?.Invoke(near);
            slider.AcceptEvent();
        }
    }

    private void hover(int time)
    {
        if (hovered != time)
        {
            hovered = time;
            slider.TooltipText = time >= 0 ? util.String.FormatTime(time / 1000.0) : hint;
            QueueRedraw();
        }
    }

    private int nearest(float x)
    {
        int best = -1;

        foreach (int time in map.GetBookmarks())
        {
            float distance = Math.Abs(TimeToX(time) - x);

            if (distance <= reach && (best < 0 || distance < Math.Abs(TimeToX(best) - x)))
            {
                best = time;
            }
        }

        return best;
    }
}

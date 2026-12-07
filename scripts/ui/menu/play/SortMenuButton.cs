using System;
using System.Linq;
using Godot;

public partial class SortMenuButton : Button, ISkinnable
{
    [Export]
    private Control panel;

    [Export]
    private Button order;

    [Export]
    private Label orderLabel;

    [Export]
    private VBoxContainer buttons;

    private Button previousButton;

    public override void _Ready()
    {
        Toggled += toggle;
        order.Pressed += toggleOrder;
        SkinManager.Instance.Loaded += UpdateSkin;

        foreach (Button button in buttons.GetChildren().Cast<Button>())
        {
            button.Pressed += () => selectSort(button);
        }

        // The sort can also change without a click, when the saved one is restored
        MapList.Instance.Sorting.ValueChanged += (_, _) => Callable.From(syncState).CallDeferred();
        MapList.Instance.Ascending.ValueChanged += (_, _) => Callable.From(syncState).CallDeferred();

        syncState();
    }

    private void syncState()
    {
        if (!IsInstanceValid(this))
        {
            return;
        }

        string current = MapList.Instance.Sorting.Value.ToString();

        foreach (Button button in buttons.GetChildren().Cast<Button>())
        {
            bool selected = button.Name.ToString().Equals(current, StringComparison.OrdinalIgnoreCase);
            button.Disabled = selected;

            if (selected)
            {
                previousButton = button;
            }
        }

        UpdateSkin(SkinManager.Instance.Skin);
        orderLabel.Text = OrderName(MapList.Instance.Sorting.Value, MapList.Instance.Ascending.Value);
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseButton && mouseButton.Pressed)
        {
            Rect2 rect = new(panel.GlobalPosition, panel.Size);
            Rect2 rect2 = new(GlobalPosition, Size);

            if (!rect.HasPoint(mouseButton.Position) && !rect2.HasPoint(mouseButton.Position))
            {
                ButtonPressed = false;
            }
        }
    }

    public void UpdateSkin(SkinProfile skin)
    {
        order.Icon = MapList.Instance.Ascending.Value ? skin.SortAscendButtonImage : skin.SortButtonImage;
        Icon = order.Icon;
    }

    private void toggle(bool toggled)
    {
        panel.Visible = toggled;
    }

    private void selectSort(Button button)
    {
        if (Enum.TryParse<MapList.SortType>(button.Name, true, out var result) && MapList.Instance.Sorting.Value != result)
        {
            previousButton?.Disabled = false;
            button.Disabled = true;
            previousButton = button;

            // Each sort starts in its natural direction: newest first for dates, A to Z / easiest first otherwise
            MapList.Instance.Sorting.Value = result;
            setOrder(result != MapList.SortType.DateAdded);
        }
    }

    private void toggleOrder() => setOrder(!MapList.Instance.Ascending.Value);

    private void setOrder(bool ascending)
    {
        var skin = SkinManager.Instance.Skin;

        MapList.Instance.Ascending.Value = ascending;
        orderLabel.Text = OrderName(MapList.Instance.Sorting.Value, ascending);
        order.Icon = MapList.Instance.Ascending.Value ? skin.SortAscendButtonImage : skin.SortButtonImage;

        Icon = order.Icon;
    }

    /// <summary>
    /// Names the order by what it shows, since "ascending" alone is unclear for dates
    /// </summary>
    public static string OrderName(MapList.SortType sort, bool ascending) =>
        sort switch
        {
            MapList.SortType.DateAdded => ascending ? "Oldest first" : "Newest first",
            MapList.SortType.NoteCount => ascending ? "Fewest notes first" : "Most notes first",
            MapList.SortType.Difficulty => ascending ? "Easiest first" : "Hardest first",
            _ => ascending ? "A to Z" : "Z to A",
        };
}

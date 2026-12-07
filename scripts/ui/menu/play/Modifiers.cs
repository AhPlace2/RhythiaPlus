using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class Modifiers : Panel
{
    [Export]
    private HBoxContainer container;

    [Export]
    private Button templateButton;

    private List<Button> buttons = [];

    /// <summary>
    /// Modifiers are stacked in columns of this many, side by side, so more fit without scrolling
    /// </summary>
    private const int rows = 3;

    private const int separation = 4;
    private const int padding = 3;
    private const float min_button_size = 30;
    private const float max_button_size = 54;

    private static readonly string[] button_styles = ["normal", "hover", "pressed", "hover_pressed"];

    public override void _Ready()
    {
        container.RemoveChild(templateButton);

        // The theme's padding would leave little room for the icons
        foreach (string name in button_styles)
        {
            if (templateButton.GetThemeStylebox(name).Duplicate() is StyleBox style)
            {
                style.SetContentMarginAll(padding);
                templateButton.AddThemeStyleboxOverride(name, style);
            }
        }

        templateButton.ExpandIcon = true;
        container.GetParent<Control>().Resized += fitButtons;

        Lobby.Instance.ModifiersChanged += updateButtons;

        updateModifiers();
    }

    public override void _EnterTree()
    {
        updateButtons([.. Lobby.Modifiers.Select(mod => mod.Name)]);
    }

    private void updateModifiers()
    {
        buttons = [];

        foreach (var child in container.GetChildren())
        {
            child.QueueFree();
        }

        container.AddThemeConstantOverride("separation", separation);
        VBoxContainer column = null;

        foreach (var mod in Rhythia.Modifiers)
        {
            if (column == null || column.GetChildCount() >= rows)
            {
                column = new();
                column.AddThemeConstantOverride("separation", separation);
                container.AddChild(column);
            }

            var button = templateButton.Duplicate() as Button;

            button.Name = mod.Name;
            button.TooltipText = mod.Name;
            button.Icon = util.Misc.GetModIcon(mod.Name);
            button.AddThemeColorOverride("icon_pressed_color", mod.Color);
            button.AddThemeColorOverride("icon_hover_pressed_color", mod.Color);

            button.Pressed += () =>
            {
                Lobby.SetModifier(mod, !Lobby.Modifiers.Select(mod => mod.Name).Contains(mod.Name));
            };

            column.AddChild(button);
            buttons.Add(button);
        }

        fitButtons();

        updateButtons([.. Lobby.Modifiers.Select(mod => mod.Name)]);
    }

    /// <summary>
    /// Sizes the buttons so that every column and row fits in the panel
    /// </summary>
    private void fitButtons()
    {
        int columns = (buttons.Count + rows - 1) / rows;

        if (columns == 0)
        {
            return;
        }

        Vector2 space = container.GetParent<Control>().Size;
        float width = (space.X - separation * (columns - 1)) / columns;
        float height = (space.Y - separation * (rows - 1)) / rows;
        float size = Mathf.Floor(Mathf.Clamp(Math.Min(width, height), min_button_size, max_button_size));

        foreach (Button button in buttons)
        {
            button.CustomMinimumSize = new(size, size);
        }
    }

    private void updateButtons(string[] modifiers)
    {
        foreach (var button in buttons)
        {
            button.ButtonPressed = modifiers.Contains(button.Name);
        }
    }
}

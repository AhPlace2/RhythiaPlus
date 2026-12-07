using System;
using Godot;

/// <summary>
/// The dark look shared by popups that are built in code
/// </summary>
public static class PopupStyle
{
    public static readonly Color BACKGROUND = new(0.07f, 0.07f, 0.09f, 0.98f);
    public static readonly Color BORDER = new(1, 1, 1, 0.12f);

    /// <summary>
    /// Gives the popup its background and returns the list to put its content in
    /// </summary>
    public static VBoxContainer Setup(PopupPanel popup)
    {
        popup.Transient = true;
        popup.Exclusive = false;
        popup.AddThemeStyleboxOverride("panel", Box(BACKGROUND, BORDER, 8));

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 12);
        margin.AddThemeConstantOverride("margin_bottom", 12);
        popup.AddChild(margin);

        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 8);
        margin.AddChild(list);

        return list;
    }

    public static Button Button(string text, Action pressed, string tooltip = null)
    {
        var button = new Button
        {
            Text = text,
            TooltipText = tooltip,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        button.Pressed += pressed;
        button.AddThemeStyleboxOverride("normal", Box(new Color(1, 1, 1, 0.06f), new Color(1, 1, 1, 0.1f), 6, 10));
        button.AddThemeStyleboxOverride("hover", Box(new Color(1, 1, 1, 0.12f), new Color(1, 1, 1, 0.25f), 6, 10));
        button.AddThemeStyleboxOverride("pressed", Box(new Color(1, 1, 1, 0.18f), new Color(1, 1, 1, 0.3f), 6, 10));
        button.AddThemeStyleboxOverride("disabled", Box(new Color(1, 1, 1, 0.02f), new Color(1, 1, 1, 0.05f), 6, 10));

        return button;
    }

    public static StyleBoxFlat Box(Color background, Color border, int radius, int padding = 0)
    {
        var style = new StyleBoxFlat { BgColor = background, BorderColor = border };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(radius);
        style.ContentMarginLeft = style.ContentMarginRight = padding;
        style.ContentMarginTop = style.ContentMarginBottom = padding / 2f;

        return style;
    }
}

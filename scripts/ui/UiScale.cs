using System;
using Godot;

/// <summary>
/// Draws the UI larger on windows above 1080p. The menus are laid out in pixels for a 1080p screen, so without this they
/// shrink as the resolution goes up. Text stays sharp, and gameplay keeps using real pixels.
/// </summary>
public static class UiScale
{
    private const float design_width = 1920;
    private const float design_height = 1080;

    /// <summary>
    /// Real pixels to one UI pixel
    /// </summary>
    public static float Factor { get; private set; } = 1;

    /// <summary>
    /// Keeps the UI scale of <paramref name="window"/> matched to its size
    /// </summary>
    public static void Follow(Window window)
    {
        window.SizeChanged += () => update(window);
        update(window);
    }

    /// <summary>
    /// The scale for a window of <paramref name="size"/> pixels. Never below 1: smaller windows show the UI as before.
    /// </summary>
    public static float For(Vector2I size) => Math.Max(1, Math.Min(size.X / design_width, size.Y / design_height));

    private static void update(Window window)
    {
        float factor = For(window.Size);

        // Changing the scale raises SizeChanged again
        if (Mathf.IsEqualApprox(factor, Factor))
        {
            return;
        }

        Factor = factor;
        window.ContentScaleFactor = factor;
        RenderingServer.GlobalShaderParameterSet("ui_scale", factor);
    }
}

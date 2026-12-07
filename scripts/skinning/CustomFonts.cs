using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

/// <summary>
/// Swaps the font of the menus for the skin's or the player's own. Every scene and theme shares the same loaded font
/// files, so changing their data changes all texts at once.
/// </summary>
public static class CustomFonts
{
    /// <summary>
    /// The skin's "menu_font" file, or the game's font if it has none
    /// </summary>
    public const string SKIN = "skin";
    public const string DEFAULT = "default";
    private const string skin_file = "menu_font";

    // The ones scenes and themes use
    private static readonly string[] used_fonts =
    [
        "Comfortaa/Comfortaa-Bold",
        "Nunito/Nunito-Bold",
        "Nunito/Nunito-SemiBold",
        "Roboto/Roboto-Bold",
        "Roboto/Roboto-Medium",
        "Ubuntu/Ubuntu-Medium",
        "Ubuntu/Ubuntu-Regular",
    ];

    private static readonly string[] extensions = [".ttf", ".otf"];
    private static readonly Dictionary<FontFile, byte[]> originals = [];
    private static string applied;

    public static string Folder => $"{Constants.USER_FOLDER}/fonts";

    public static List<string> Names()
    {
        List<string> names = [SKIN, DEFAULT];

        try
        {
            Directory.CreateDirectory(Folder);
            names.AddRange(Directory.GetFiles(Folder).Where(isFont).Select(Path.GetFileName).Order());
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }

        return names;
    }

    /// <summary>
    /// Uses the font from the settings. Files that aren't fonts leave the game's own.
    /// </summary>
    public static void Apply()
    {
        string file = chosenFile();

        // Reading all fonts again takes a moment, and most skins have none
        if (file == applied)
        {
            return;
        }

        byte[] data = null;

        if (file != null)
        {
            data = File.ReadAllBytes(file);

            using FontFile test = new() { Data = data };

            if (test.GetSupportedChars().Length == 0)
            {
                _ = ToastNotification.Notify("This font could not be read", 1);
                data = null;
            }
        }

        if (originals.Count == 0)
        {
            foreach (FontFile font in findFonts())
            {
                originals[font] = font.Data;
            }
        }

        foreach ((FontFile font, byte[] original) in originals)
        {
            font.Data = data ?? original;

            // Sizes already used keep the old font otherwise, and texts only notice a change of the fallbacks
            font.ClearCache();
            font.Fallbacks = font.Fallbacks;
        }

        applied = file;
    }

    private static string chosenFile()
    {
        var settings = SettingsManager.Instance.Settings;
        string name = settings.MenuFont.Value;

        if (name == SKIN)
        {
            return extensions
                .Select(extension => $"{Constants.USER_FOLDER}/skins/{settings.Skin.Value}/{skin_file}{extension}")
                .FirstOrDefault(File.Exists);
        }

        // The name comes from a profile, so only a plain file name is used
        string path = $"{Folder}/{Path.GetFileName(name)}";

        return name != DEFAULT && isFont(path) && File.Exists(path) ? path : null;
    }

    private static bool isFont(string path) => extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    private static FontFile[] findFonts() => [.. used_fonts.Select(name => GD.Load<FontFile>($"res://fonts/{name}.ttf"))];
}

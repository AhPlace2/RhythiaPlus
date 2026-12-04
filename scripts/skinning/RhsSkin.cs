using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;

/// <summary>
/// Turns a Steam Rhythia skin pack (.rhs) into a Rhythia Plus skin. An .rhs file is a zip with a settings file and
/// folders for the cursor, cursor trail, border, note image, colorset, font and backgrounds. All of them are carried over,
/// and the settings Rhythia Plus has too can be applied. Not possible: video backgrounds (the engine only plays Ogg
/// Theora) and borders or colorsets built into Steam Rhythia, which the file only names.
/// </summary>
public static partial class RhsSkin
{
    /// <summary>
    /// Marks a skin folder made from an .rhs file, so installing the same pack again replaces it instead of making a copy
    /// </summary>
    public const string MARKER_FILE = "rhs_source.txt";

    private const long max_entry_bytes = 32L * 1024 * 1024;

    private static readonly string[] image_extensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tga"];
    private static readonly string[] font_extensions = [".ttf", ".otf"];

    /// <summary>
    /// Pack settings with a Rhythia Plus equivalent: pack key, setting, and the factor between their scales
    /// </summary>
    private static readonly (string Pack, Func<SettingsProfile, SettingsItem<double>> Setting, double Factor)[] number_settings =
    [
        ("ApproachRate", settings => settings.ApproachRate, 1),
        ("SpawnDistance", settings => settings.ApproachDistance, 1),
        ("CameraFov", settings => settings.FoV, 1),
        // Steam's note scale 1 is the size of a default note, which is 0.875 here
        ("NoteScale", settings => settings.NoteSize, 0.875),
        ("NoteOpacity", settings => settings.NoteOpacity, 1),
        // A fraction of the approach in the pack, a percentage here
        ("FadeLength", settings => settings.FadeIn, 100),
        ("CursorScale", settings => settings.CursorScale, 1),
        ("CursorOpacity", settings => settings.CursorOpacity, 1),
        ("CursorRotation", settings => settings.CursorRotation, 1),
        ("CursorTrailFadeTimeSeconds", settings => settings.TrailTime, 1),
    ];

    private static readonly (string Pack, Func<SettingsProfile, SettingsItem<bool>> Setting)[] flag_settings =
    [
        ("PushBack", settings => settings.Pushback),
        ("CursorTrailEnabled", settings => settings.CursorTrail),
    ];

    /// <summary>
    /// What a skin pack contained
    /// </summary>
    public sealed class Contents
    {
        public Image Cursor;
        public Image Border;
        public Image Note;
        public Image CursorTrail;
        public Image Background;
        public List<Color> Colors = [];

        /// <summary>
        /// Font file for the in-game HUD, and its extension
        /// </summary>
        public byte[] Font;
        public string FontExtension;

        /// <summary>
        /// The pack's settings: name and value
        /// </summary>
        public Dictionary<string, JsonElement> Settings = [];

        /// <summary>
        /// True when the background is a video, which cannot be shown
        /// </summary>
        public bool HasVideoBackground;

        public bool IsEmpty =>
            Cursor == null && Border == null && Note == null && CursorTrail == null && Background == null && Colors.Count == 0 && Font == null;
    }

    /// <summary>
    /// Reads the parts of an .rhs file that Rhythia Plus can use. Throws when <paramref name="data"/> is not a skin pack.
    /// </summary>
    public static Contents Read(byte[] data)
    {
        using var archive = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);

        if (archive.GetEntry("config") == null)
        {
            throw new InvalidDataException("Not a Rhythia skin pack");
        }

        var contents = new Contents
        {
            Cursor = readImage(archive, "cursorSkin/"),
            Border = readImage(archive, "borderSkin/"),
            Note = readImage(archive, "noteSkin/"),
            CursorTrail = readImage(archive, "cursorTrailSkin/"),
            Background = readImage(archive, "backgrounds/"),
        };

        ZipArchiveEntry colorSet = entriesIn(archive, "colorSet/").FirstOrDefault();

        if (colorSet != null)
        {
            contents.Colors = ParseColors(Encoding.UTF8.GetString(readEntry(colorSet)));
        }

        ZipArchiveEntry font = entriesIn(archive, "interfaceFont/").FirstOrDefault(entry => hasExtension(entry, font_extensions));

        if (font != null)
        {
            byte[] fontData = readEntry(font);

            if (isFont(fontData))
            {
                contents.Font = fontData;
                contents.FontExtension = Path.GetExtension(font.Name).ToLowerInvariant();
            }
        }

        contents.HasVideoBackground =
            contents.Background == null && entriesIn(archive, "backgrounds/").Any(entry => !hasExtension(entry, image_extensions));
        contents.Settings = readSettings(archive.GetEntry("config"));

        return contents;
    }

    /// <summary>
    /// Installs <paramref name="data"/> as a skin named after <paramref name="name"/>, based on the default skin.
    /// Returns the skin's folder name.
    /// </summary>
    public static string Install(byte[] data, string name, string sourceId, out Contents contents)
    {
        contents = Read(data);

        if (contents.IsEmpty)
        {
            throw new InvalidDataException("The skin pack has nothing Rhythia Plus can use");
        }

        string skins = $"{Constants.USER_FOLDER}/skins";
        string skinName = freeSkinName(skins, sanitize(name), sourceId);
        string target = $"{skins}/{skinName}";

        if (Directory.Exists(target))
        {
            Directory.Delete(target, true);
        }

        CopyDirectory($"{skins}/default", target);
        File.Delete($"{target}/config.toml");
        File.WriteAllText($"{target}/{MARKER_FILE}", sourceId ?? "");

        Directory.CreateDirectory($"{target}/game");
        contents.Cursor?.SavePng($"{target}/game/cursor.png");
        contents.Border?.SavePng($"{target}/game/grid.png");
        contents.Note?.SavePng($"{target}/{SkinManager.NOTE_IMAGE}");
        contents.CursorTrail?.SavePng($"{target}/game/cursor_trail.png");
        contents.Background?.SavePng($"{target}/{SkinManager.BACKGROUND_IMAGE}");

        if (contents.Font != null)
        {
            File.WriteAllBytes($"{target}/{SkinManager.FONT_FILE}{contents.FontExtension}", contents.Font);
        }

        string config = File.Exists($"{skins}/default/config.toml") ? File.ReadAllText($"{skins}/default/config.toml") : "";

        if (contents.Colors.Count > 0)
        {
            string colorsets = $"{Constants.USER_FOLDER}/colorsets";
            Directory.CreateDirectory(colorsets);
            File.WriteAllText($"{colorsets}/{skinName}.txt", string.Join(",", contents.Colors.Select(color => color.ToHtml(false))));

            string line = $"note_colors = \"{skinName.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
            config = noteColorsLine().IsMatch(config) ? noteColorsLine().Replace(config, line) : $"{config.TrimEnd()}\n{line}\n".TrimStart();
        }

        if (config != "")
        {
            File.WriteAllText($"{target}/config.toml", config);
        }

        return skinName;
    }

    /// <summary>
    /// Sets the pack's settings that Rhythia Plus has as well, within each setting's range. Returns how many were set.
    /// </summary>
    public static int ApplySettings(Contents contents, SettingsProfile settings)
    {
        int applied = 0;

        foreach ((string key, Func<SettingsProfile, SettingsItem<double>> setting, double factor) in number_settings)
        {
            if (!contents.Settings.TryGetValue(key, out JsonElement value) || value.ValueKind != JsonValueKind.Number)
            {
                continue;
            }

            SettingsItem<double> item = setting(settings);
            double number = value.GetDouble() * factor;

            if (item.Slider != null)
            {
                number = Math.Clamp(number, item.Slider.MinValue, item.Slider.MaxValue);
            }

            if (double.IsFinite(number))
            {
                item.Value = number;
                applied++;
            }
        }

        foreach ((string key, Func<SettingsProfile, SettingsItem<bool>> setting) in flag_settings)
        {
            if (contents.Settings.TryGetValue(key, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                setting(settings).Value = value.GetBoolean();
                applied++;
            }
        }

        return applied;
    }

    /// <summary>
    /// Reads colors from a colorset file: hex colors separated by commas or new lines
    /// </summary>
    public static List<Color> ParseColors(string text) =>
        [
            .. text.ReplaceLineEndings(",")
                .Split(',')
                .Select(entry => entry.Trim())
                .Where(entry => entry != "" && Color.HtmlIsValid(entry))
                .Select(entry => Color.FromHtml(entry)),
        ];

    public static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (string file in Directory.GetFiles(source))
        {
            if (!file.EndsWith(".import", StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            }
        }

        foreach (string directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    /// <summary>
    /// The folder name to install into: the pack's own earlier install, or a name no other skin uses
    /// </summary>
    private static string freeSkinName(string skins, string name, string sourceId)
    {
        for (int number = 1; ; number++)
        {
            string candidate = number == 1 ? name : $"{name} ({number})";
            string folder = $"{skins}/{candidate}";

            if (!Directory.Exists(folder))
            {
                return candidate;
            }

            string marker = $"{folder}/{MARKER_FILE}";

            if (File.Exists(marker) && File.ReadAllText(marker) == (sourceId ?? ""))
            {
                return candidate;
            }
        }
    }

    private static string sanitize(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            name = (name ?? "").Replace(invalid.ToString(), "");
        }

        name = name.Trim().Trim('.');

        // Never take the name of a built-in skin, even one the player deleted
        return name == "" || name.Equals("default", StringComparison.OrdinalIgnoreCase) || name.Equals("legacy", StringComparison.OrdinalIgnoreCase)
            ? $"rhs {name}".Trim()
            : name;
    }

    private static IEnumerable<ZipArchiveEntry> entriesIn(ZipArchive archive, string folder) =>
        archive.Entries.Where(entry => entry.FullName.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && entry.Name != "");

    private static Dictionary<string, JsonElement> readSettings(ZipArchiveEntry config)
    {
        Dictionary<string, JsonElement> settings = [];

        try
        {
            using JsonDocument document = JsonDocument.Parse(readEntry(config));

            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return settings;
            }

            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object && property.Value.TryGetProperty("Value", out JsonElement value))
                {
                    settings[property.Name] = value.Clone();
                }
            }
        }
        catch (JsonException)
        {
            // A pack with unreadable settings still has its images
        }

        return settings;
    }

    private static bool hasExtension(ZipArchiveEntry entry, string[] extensions) =>
        extensions.Contains(Path.GetExtension(entry.Name).ToLowerInvariant());

    /// <summary>
    /// TrueType or OpenType font data
    /// </summary>
    private static bool isFont(byte[] data) =>
        data.Length > 4
        && ((data[0] == 0 && data[1] == 1 && data[2] == 0 && data[3] == 0) || Encoding.ASCII.GetString(data, 0, 4) is "OTTO" or "true" or "ttcf");

    private static Image readImage(ZipArchive archive, string folder)
    {
        // Only image files: a video background is large and cannot be shown anyway
        foreach (ZipArchiveEntry entry in entriesIn(archive, folder).Where(entry => hasExtension(entry, image_extensions)))
        {
            Image image = util.Misc.LoadImageFromBuffer(readEntry(entry));

            if (image != null)
            {
                return image;
            }
        }

        return null;
    }

    private static byte[] readEntry(ZipArchiveEntry entry)
    {
        if (entry.Length > max_entry_bytes)
        {
            throw new InvalidDataException($"{entry.FullName} is too large");
        }

        using Stream stream = entry.Open();
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;

        // The size in the zip header can lie, so the limit is also checked while unpacking
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > max_entry_bytes)
            {
                throw new InvalidDataException($"{entry.FullName} is too large");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    [GeneratedRegex("^note_colors\\s*=.*$", RegexOptions.Multiline)]
    private static partial Regex noteColorsLine();
}

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Godot;

/// <summary>
/// Turns a Steam Rhythia skin pack (.rhs) into a Rhythia Plus skin. An .rhs file is a zip with a settings file and
/// folders for the cursor, cursor trail, border, note image, colorset, font and backgrounds. Everything but the font and
/// the gameplay settings is carried over; borders and colorsets that are built into Steam Rhythia are not in the file.
/// </summary>
public static partial class RhsSkin
{
    /// <summary>
    /// Marks a skin folder made from an .rhs file, so installing the same pack again replaces it instead of making a copy
    /// </summary>
    public const string MARKER_FILE = "rhs_source.txt";

    private const long max_entry_bytes = 32L * 1024 * 1024;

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

        public bool IsEmpty => Cursor == null && Border == null && Note == null && CursorTrail == null && Background == null && Colors.Count == 0;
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

    private static Image readImage(ZipArchive archive, string folder)
    {
        foreach (ZipArchiveEntry entry in entriesIn(archive, folder))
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

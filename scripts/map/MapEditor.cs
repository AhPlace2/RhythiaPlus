using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

/// <summary>
/// Changes the details of a map in the library, in its own files
/// </summary>
public static class MapEditor
{
    public const int MAX_COVER_SIDE = 1024;

    private static readonly JsonSerializerOptions write_options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private static readonly JsonDocumentOptions read_options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <param name="Cover">An image file to use as the cover, or null to keep the one it has</param>
    public record Details(int Difficulty, string DifficultyName, double Bpm, string Tags, string Cover = null);

    /// <summary>
    /// Writes the details to the map's files and the library. Throws if a file can't be read or written.
    /// </summary>
    public static void Save(Map map, Details details)
    {
        string folder = MapUtil.ContentFolder(map);
        string path = $"{folder}/metadata.json";
        JsonObject metadata =
            JsonNode.Parse(File.ReadAllText(path), null, read_options) as JsonObject
            ?? throw new InvalidDataException("metadata.json is not an object");

        int difficulty = Math.Clamp(details.Difficulty, 0, Constants.DIFFICULTIES.Length - 1);
        string name = clean(details.DifficultyName).Trim();
        double bpm = details.Bpm > 0 ? Math.Clamp(details.Bpm, MapTiming.MIN_BPM, MapTiming.MAX_BPM) : 0;
        string tags = CleanTags(details.Tags);

        if (name == "")
        {
            name = Constants.DIFFICULTIES[difficulty];
        }

        // The styled name is only for the plain name it was made for
        string prettyName = name == map.DifficultyName ? map.PrettyDifficultyName ?? "" : "";

        metadata["Difficulty"] = difficulty;
        metadata["DifficultyName"] = name;
        metadata["PrettyDifficultyName"] = prettyName;
        metadata["Bpm"] = bpm;
        metadata["Tags"] = tags;

        if (details.Cover != null)
        {
            replace($"{folder}/cover.png", readCover(details.Cover));
            metadata["HasCover"] = true;
        }

        replace(path, Encoding.UTF8.GetBytes(metadata.ToJsonString(write_options)));

        map.Difficulty = difficulty;
        map.DifficultyName = name;
        map.PrettyDifficultyName = prettyName;
        map.Bpm = bpm;
        map.Tags = tags;

        // So that the next start doesn't take it for a map that was changed from outside
        map.LastModifiedMetadata = File.GetLastWriteTime(path).ToString("O", CultureInfo.InvariantCulture);
        map.MetadataObjectHash = MapCache.GetMd5Checksum(folder);

        if (details.Cover != null)
        {
            map.ForgetContent();
        }

        MapManager.Update(map);
    }

    /// <summary>
    /// The tags separated by ", ", without empty and repeated ones
    /// </summary>
    public static string CleanTags(string tags) =>
        string.Join(
            ", ",
            clean(tags)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
        );

    private static string clean(string text) => util.String.SanitizeZalgo(util.String.SanitizeControlCharacters(text ?? ""));

    private static byte[] readCover(string path)
    {
        using Image image = util.Misc.LoadImageFromBuffer(File.ReadAllBytes(path)) ?? throw new InvalidDataException("The image can't be read");
        int side = Math.Max(image.GetWidth(), image.GetHeight());

        if (side > MAX_COVER_SIDE)
        {
            float scale = (float)MAX_COVER_SIDE / side;
            int width = Math.Max(1, (int)(image.GetWidth() * scale));
            int height = Math.Max(1, (int)(image.GetHeight() * scale));

            image.Resize(width, height, Image.Interpolation.Lanczos);
        }

        return image.SavePngToBuffer();
    }

    /// <summary>
    /// Writes next to the file first, so a full disk doesn't leave half a file behind
    /// </summary>
    private static void replace(string path, byte[] content)
    {
        string temporary = $"{path}.tmp";

        try
        {
            File.WriteAllBytes(temporary, content);
            File.Move(temporary, path, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

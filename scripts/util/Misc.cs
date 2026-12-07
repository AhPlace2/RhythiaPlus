using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Godot;

namespace util;

public class Misc
{
    public static GodotObject OBJParser = (GodotObject)GD.Load<GDScript>("res://scripts/util/OBJParser.gd").New();

    /// <summary>
    /// Frees nodes that are kept outside the scene tree for reuse (cached scenes, spaces, list items).
    /// On exit Godot only frees the tree; detached nodes were left to engine shutdown, after the renderer
    /// was gone, which corrupted the heap and crashed release builds.
    /// </summary>
    public static void FreeDetached(IEnumerable<Node> nodes)
    {
        foreach (Node node in nodes)
        {
            if (node != null && GodotObject.IsInstanceValid(node) && node.GetParent() == null)
            {
                node.Free();
            }
        }
    }

    public static Texture2D GetModIcon(string mod)
    {
        var skin = SkinManager.Instance.Skin;
        Texture2D tex;

        switch (mod)
        {
            case "NoFail":
                tex = skin.ModNoFailImage;
                break;
            case "Autoplay":
                tex = skin.ModAutoplayImage;
                break;
            case "Ghost":
                tex = skin.ModGhostImage;
                break;
            case "Strobe":
                tex = skin.ModStrobeImage;
                break;
            case "Flicker":
                tex = skin.ModFlickerImage;
                break;
            case "Flashlight":
                tex = skin.ModFlashlightImage;
                break;
            case "Chaos":
                tex = skin.ModChaosImage;
                break;
            case "Vortex":
                tex = skin.ModVortexImage;
                break;
            case "Earthquake":
                tex = skin.ModEarthquakeImage;
                break;
            case "HFlip":
                tex = skin.ModHFlipImage;
                break;
            case "VFlip":
                tex = skin.ModVFlipImage;
                break;
            case "Hardrock":
                tex = skin.ModHardrockImage;
                break;
            case "SuddenDeath":
                tex = skin.ModSuddenDeathImage;
                break;
            case "Perfection":
                tex = skin.ModPerfectionImage;
                break;
            case "Reverse":
                tex = skin.ModReverseImage;
                break;
            case "SpinNotes":
                tex = skin.ModSpinNotesImage;
                break;
            case "Click":
                tex = skin.ModClickImage;
                break;
            default:
                tex = new PlaceholderTexture2D() { Size = Vector2.One * 32 };
                break;
        }

        return tex;
    }

    public static void CopyProperties(Node node, Node reference)
    {
        foreach (Godot.Collections.Dictionary property in reference.GetPropertyList())
        {
            string key = (string)property["name"];

            if (key == "size" || key == "script")
            {
                continue;
            }

            node.Set(key, reference.Get(key));
        }
    }

    public static byte[] HashFiles(string[] paths)
    {
        using var md5 = MD5.Create();

        foreach (string path in paths) // we do not need to order the paths since it will always be the same -fog
        {
            byte[] fileData = File.ReadAllBytes(path);
            md5.TransformBlock(fileData, 0, fileData.Length, null, 0);
        }

        md5.TransformFinalBlock([], 0, 0);

        return md5.Hash;
    }

    public static void CopyReference(Node node, Node reference)
    {
        CopyProperties(node, reference);

        reference.ReplaceBy(node);
        reference.QueueFree();
    }

    /// <summary>
    /// Average colour of the visible pixels of <paramref name="source"/>, or null if it has none
    /// </summary>
    public static Color? AverageColor(Image source)
    {
        if (source == null || source.IsEmpty())
        {
            return null;
        }

        using Image image = (Image)source.Duplicate();

        if (image.IsCompressed() && image.Decompress() != Error.Ok)
        {
            return null;
        }

        // Sample a small copy: reading every pixel of a large cover is slow
        const int sample_side = 64;

        if (image.GetWidth() > sample_side || image.GetHeight() > sample_side)
        {
            image.Resize(sample_side, sample_side, Image.Interpolation.Nearest);
        }

        image.Convert(Image.Format.Rgba8);

        byte[] data = image.GetData();
        long r = 0,
            g = 0,
            b = 0;
        int count = 0;

        for (int i = 0; i + 3 < data.Length; i += 4)
        {
            if (data[i + 3] == 0)
            {
                continue;
            }

            r += data[i];
            g += data[i + 1];
            b += data[i + 2];
            count++;
        }

        return count == 0 ? null : new Color(r / 255f / count, g / 255f / count, b / 255f / count);
    }

    public static Image LoadImageFromBuffer(byte[] buffer)
    {
        if (buffer == null || buffer.Length < 4)
        {
            return null;
        }

        // A small file can declare a size that takes gigabytes once decoded
        if (RhsSkin.ImageTooLarge(buffer))
        {
            Logger.Log($"Skipped image from buffer: larger than {RhsSkin.MAX_IMAGE_SIDE} pixels");
            return null;
        }

        Image img = new Image();

        bool isPng = buffer[0] == 137 && buffer[1] == 80 && buffer[2] == 78 && buffer[3] == 71;
        if (isPng && img.LoadPngFromBuffer(buffer) == Error.Ok)
        {
            return img;
        }

        bool isJpeg = buffer.Length >= 3 && buffer[0] == 0xFF && buffer[1] == 0xD8 && buffer[2] == 0xFF;
        if (isJpeg && img.LoadJpgFromBuffer(buffer) == Error.Ok)
        {
            return img;
        }

        bool isBmp = buffer.Length >= 2 && buffer[0] == 0x42 && buffer[1] == 0x4D;
        if (isBmp && img.LoadBmpFromBuffer(buffer) == Error.Ok)
        {
            return img;
        }

        bool isWebp =
            buffer.Length >= 12
            && buffer[0] == 0x52
            && buffer[1] == 0x49
            && buffer[2] == 0x46
            && buffer[3] == 0x46
            && buffer[8] == 0x57
            && buffer[9] == 0x45
            && buffer[10] == 0x42
            && buffer[11] == 0x50;
        if (isWebp && img.LoadWebpFromBuffer(buffer) == Error.Ok)
        {
            return img;
        }

        Logger.Log(
            $"""
				Couldn't load image from buffer
				Type: {(
                isPng ? "PNG"
                : isJpeg ? "JPG"
                : isBmp ? "BMP"
                : isWebp ? "WEBP"
                : "Unknown"
            )};
				Size: {buffer.Length}
			"""
        );

        return null;
    }

    public static Color ParseColor(string hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        try
        {
            hex = hex.Trim();
            if (!hex.StartsWith('#'))
            {
                hex = "#" + hex;
            }
            return Color.FromHtml(hex);
        }
        catch
        {
            Logger.Log($"Invalid color: {hex} (reset to default value)");
            return fallback;
        }
    }

    public static float ParseFloatInput(string input, float fallback = 0f)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return fallback;
        }

        string normalized = input.Replace(',', '.');
        if (float.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out float result))
        {
            return result;
        }

        return fallback;
    }

    /// <summary>
    /// Reads a time in a song as milliseconds: "m:ss", plain seconds ("12.5") or a percentage of its length ("50%").
    /// Text that is not a time gives 0.
    /// </summary>
    public static double ParseTimeInput(string input, double length)
    {
        string trimmed = (input ?? "").Trim();
        double time = 0;

        if (trimmed.EndsWith('%'))
        {
            time = ParseDoubleInput(trimmed.TrimEnd('%')) / 100 * length;
        }
        else
        {
            foreach (string part in trimmed.Split(':'))
            {
                time = time * 60 + ParseDoubleInput(part) * 1000;
            }
        }

        return double.IsFinite(time) ? Math.Clamp(time, 0, length) : 0;
    }

    public static double ParseDoubleInput(string input, double fallback = 0.0)
    {
        return TryParseDoubleInput(input, out double result) ? result : fallback;
    }

    public static bool TryParseDoubleInput(string input, out double result)
    {
        result = 0;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string normalized = input.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out result);
    }

    public static int BinarySearch(double[] values, double time)
    {
        int left = 0,
            right = values.Length;

        while (left < right)
        {
            int middle = (left + right) / 2;

            if (time < values[middle])
            {
                right = middle;
            }
            else
            {
                left = middle + 1;
            }
        }

        return left - 1;
    }
}

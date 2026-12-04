using System;
using System.IO;
using System.Linq;
using Godot;

/// <summary>
/// Hit and miss sounds the player picked in game. They override the skin's sounds and are kept in the user folder,
/// so nobody has to dig through skin folders to change them.
/// </summary>
public static class CustomSounds
{
    public const string HIT = "hit";
    public const string MISS = "miss";

    /// <summary>
    /// Formats the game can play
    /// </summary>
    public static readonly string[] EXTENSIONS = ["mp3", "ogg", "wav"];

    public static string Folder => $"{Constants.USER_FOLDER}/sounds";

    public static bool IsSoundFile(string path) => EXTENSIONS.Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant());

    /// <summary>
    /// The custom file for <paramref name="name"/>, or null when the skin's sound is used
    /// </summary>
    public static string PathFor(string name) => EXTENSIONS.Select(ext => $"{Folder}/{name}.{ext}").FirstOrDefault(File.Exists);

    public static string Label(string name) => name == HIT ? "Hit Sound" : "Miss Sound";

    /// <summary>
    /// Copies <paramref name="source"/> in as the new sound and reloads the skin
    /// </summary>
    public static bool Set(string name, string source)
    {
        if (!IsSoundFile(source))
        {
            _ = ToastNotification.Notify($"Use an {string.Join(", ", EXTENSIONS)} file", 1);
            return false;
        }

        byte[] buffer;

        try
        {
            buffer = File.ReadAllBytes(source);
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
            _ = ToastNotification.Notify("Could not read that file", 2);
            return false;
        }

        if (!util.Audio.CanPlay(buffer))
        {
            _ = ToastNotification.Notify("That file is not a sound the game can play", 2);
            return false;
        }

        Directory.CreateDirectory(Folder);
        remove(name);
        File.WriteAllBytes($"{Folder}/{name}.{Path.GetExtension(source).TrimStart('.').ToLowerInvariant()}", buffer);

        SkinManager.Load();
        Preview(name);

        _ = ToastNotification.Notify($"{Label(name)} set to {Path.GetFileName(source)}", 0, true, false);
        return true;
    }

    /// <summary>
    /// Goes back to the skin's own sound
    /// </summary>
    public static void Reset(string name)
    {
        if (PathFor(name) == null)
        {
            _ = ToastNotification.Notify($"{Label(name)} already uses the skin's sound", 0, true, false);
            return;
        }

        remove(name);
        SkinManager.Load();
        Preview(name);

        _ = ToastNotification.Notify($"{Label(name)} reset to the skin's sound", 0, true, false);
    }

    public static void Preview(string name)
    {
        AudioStreamPlayer player = name == HIT ? SoundManager.HitSound : SoundManager.MissSound;
        player?.Play();
    }

    /// <summary>
    /// Opens the system file picker for <paramref name="name"/>
    /// </summary>
    public static void Choose(string name)
    {
        FileDialog dialog = new()
        {
            Title = $"Choose a {Label(name).ToLowerInvariant()}",
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = [$"{string.Join(", ", EXTENSIONS.Select(ext => $"*.{ext}"))} ; Sound files"],
            UseNativeDialog = true,
        };

        dialog.FileSelected += path =>
        {
            Set(name, path);
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;

        (SceneManager.Scene ?? (Node)Rhythia.Instance).AddChild(dialog);
        dialog.PopupCentered(new(900, 600));
    }

    private static void remove(string name)
    {
        foreach (string ext in EXTENSIONS)
        {
            string path = $"{Folder}/{name}.{ext}";

            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}

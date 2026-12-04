using System;
using System.IO;
using System.Linq;
using Godot;
using util;

/// <summary>
/// Copies maps, scores, replays, skins and settings from an existing Rhythia install into this game's own user folder.
/// The copy runs at the next start, before anything opens the database, so the game restarts once to import.
/// </summary>
public static class RhythiaImport
{
    // Engine caches and logs are rebuilt on their own; the pointer file belongs to the other install
    private static readonly string[] skipped = ["logs", "cache", "shader_cache", "vulkan", "objectdb_snapshots", "user_folder_path.txt"];

    private static string pendingMarker => $"{Constants.DEFAULT_USER_FOLDER}/rhythia_import_pending.txt";

    private static string offeredMarker => $"{Constants.DEFAULT_USER_FOLDER}/rhythia_import_offered.txt";

    /// <summary>
    /// The original Rhythia user folder, following its own "Set User Folder Path" pointer if it moved; null when there is none
    /// </summary>
    public static string SourceFolder
    {
        get
        {
            string folder = Path.Combine(Path.GetDirectoryName(Constants.DEFAULT_USER_FOLDER) ?? "", "Rhythia");

            try
            {
                string pointer = Path.Combine(folder, "user_folder_path.txt");

                if (File.Exists(pointer))
                {
                    string current = File.ReadAllLines(pointer)
                        .Select(line => line.TrimEnd('\r'))
                        .FirstOrDefault(line => line.StartsWith("CurrentDir:", StringComparison.Ordinal))
                        ?["CurrentDir:".Length..];

                    if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
                    {
                        folder = current;
                    }
                }
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
            }

            if (!Directory.Exists(folder) || samePath(folder, Constants.USER_FOLDER))
            {
                return null;
            }

            bool hasData = File.Exists(Path.Combine(folder, "data.db")) || Directory.Exists(Path.Combine(folder, "maps"));

            return hasData ? folder : null;
        }
    }

    /// <summary>
    /// Called while <see cref="Constants"/> initialises, before the database or settings are loaded
    /// </summary>
    public static void RunPending()
    {
        if (!File.Exists(pendingMarker))
        {
            return;
        }

        string source = File.ReadAllText(pendingMarker).Trim();
        File.Delete(pendingMarker);

        if (!Directory.Exists(source) || samePath(source, Constants.USER_FOLDER))
        {
            return;
        }

        try
        {
            foreach (string file in Directory.GetFiles(source).Where(file => !skipped.Contains(Path.GetFileName(file))))
            {
                File.Copy(file, Path.Combine(Constants.USER_FOLDER, Path.GetFileName(file)), true);
            }

            foreach (string dir in Directory.GetDirectories(source).Where(dir => !skipped.Contains(Path.GetFileName(dir))))
            {
                FileOperations.CopyDir(dir, Path.Combine(Constants.USER_FOLDER, Path.GetFileName(dir)), true);
            }

            Logger.Log($"Imported Rhythia data from {source}");
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }
    }

    /// <summary>
    /// Queues the import and restarts the game so it runs before anything is loaded
    /// </summary>
    public static void ImportAndRestart(string source)
    {
        File.WriteAllText(pendingMarker, source);
        SettingsManager.RestartGame();
    }

    /// <summary>
    /// Asks once, on the first main menu, whether to bring over data from an existing Rhythia install
    /// </summary>
    public static void OfferOnce()
    {
        if (File.Exists(offeredMarker) || SmokeTestRunner.Requested() || Rhythia.TempMode)
        {
            return;
        }

        string source = SourceFolder;

        if (source == null)
        {
            return;
        }

        File.WriteAllText(offeredMarker, source);
        Offer(source);
    }

    /// <summary>
    /// Shows the import popup; also reachable from Settings → Other
    /// </summary>
    public static OptionPopup Offer(string source = null)
    {
        source ??= SourceFolder;

        if (source == null)
        {
            ToastNotification.Notify("No Rhythia install found to import from", 1);
            return null;
        }

        var popup = new OptionPopup(
            I18n.Tr("Import from Rhythia?"),
            I18n.Tr(
                "Found maps, scores, replays, skins and settings from Rhythia in {0}.\n\nCopy them into Rhythia Plus? The game restarts once; your Rhythia folder is left untouched.",
                source
            ),
            true
        );

        popup.AddOption(I18n.Tr("Import and restart"), Callable.From(() => ImportAndRestart(source)));
        popup.AddOption(I18n.Tr("Not now"), Callable.From(popup.Hide));
        popup.Show();

        return popup;
    }

    private static bool samePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a).TrimEnd('/', '\\'), Path.GetFullPath(b).TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase);
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Godot;
using Godot.Collections;
using util;

[GlobalClass]
public partial class SettingsManager : Node
{
    public static bool Shown => SettingsMenu.Instance?.Shown == true;

    /// <summary>
    /// The user folder that can't be opened right now, e.g. on a drive that is not connected, or null. The default
    /// folder is used until the next start.
    /// </summary>
    public static string MissingUserFolder { get; private set; }

    public static bool HideNotifications = false;

    public static SettingsMenu Menu;

    public static SettingsManager Instance { get; private set; }

    public SettingsProfile Settings = new();

    public string LangCode
    {
        get => Constants.ALIAS_TO_LANGCODE.GetValueOrDefault(Settings.Language) ?? Constants.SUPPORTED_LANGUAGES[0];
        private set;
    }

    [Signal]
    public delegate void SavedEventHandler();

    [Signal]
    public delegate void LoadedEventHandler();

    public override void _Ready()
    {
        Instance = this;

        Menu = SceneManager.Instance.GetNode<SettingsMenu>("Settings");
        I18n.SyncLocale();
    }

    /// <summary>
    /// What was last written to which profile, null if unknown
    /// </summary>
    private static (string Profile, string Data)? lastSaved;

    /// <summary>
    /// Saves the current profile unless it is already saved like this
    /// </summary>
    public static void SaveIfChanged()
    {
        if (lastSaved != (GetCurrentProfile(), SettingsProfileConverter.Serialize(Instance.Settings)))
        {
            Save();
        }
    }

    public static void Save(string profile = null)
    {
        profile ??= GetCurrentProfile();

        string data = SettingsProfileConverter.Serialize(Instance.Settings);

        FileOperations.WriteSafely($"{Constants.USER_FOLDER}/profiles/{profile}.json", data);
        lastSaved = (profile, data);

        Logger.Log($"Saved settings {profile}");

        Instance.EmitSignal(SignalName.Saved);

        SkinManager.Save();
    }

    public static void Load(string profile = null)
    {
        profile ??= GetCurrentProfile();
        lastSaved = null;

        string path = $"{Constants.USER_FOLDER}/profiles/{profile}.json";

        try
        {
            SettingsProfileConverter.Deserialize(path, Instance.Settings);

            if (!Instance.Settings.HideNotifications.Value)
            {
                ToastNotification.Notify(I18n.Tr("Loaded profile [{0}]", profile), autoTraslate: false);
            }
        }
        catch (Exception exception)
        {
            ToastNotification.Notify("Settings file corrupted", 2);
            Logger.Error(exception);
            keepCorrupted(path);
        }

        if (!Directory.Exists($"{Constants.USER_FOLDER}/skins/{Instance.Settings.Skin.Value}"))
        {
            string missing = Instance.Settings.Skin.Value;
            Instance.Settings.Skin.Value = new("default");
            ToastNotification.Notify(I18n.Tr("Could not find skin {0}", missing), 1);
        }

        // Older profiles hold the code instead of the name, which left the list in the settings blank
        string language = Instance.Settings.Language.Value;

        if (Constants.ALIAS_TO_LANGCODE.FirstOrDefault(pair => pair.Value == language).Key is string languageName)
        {
            Instance.Settings.Language.Value = languageName;
        }

        static void addUserContentToSettingsList(SettingsItem<string> settingsItem, IEnumerable<string> options)
        {
            foreach (string option in options)
            {
                string name = option.GetFile().GetBaseName();

                if (settingsItem.List.Values.IndexOf(name) == -1)
                {
                    settingsItem.List.Values.Add(name);
                }
            }
        }

        addUserContentToSettingsList(Instance.Settings.Skin, Directory.GetDirectories($"{Constants.USER_FOLDER}/skins"));
        addUserContentToSettingsList(Instance.Settings.NoteColors, Directory.GetFiles($"{Constants.USER_FOLDER}/colorsets"));

        Logger.Log($"Loaded settings {profile}");

        Instance.EmitSignal(SignalName.Loaded);

        SkinManager.Load();
    }

    /// <summary>
    /// The next save replaces a profile that can't be read, so keep a copy that can still be repaired by hand
    /// </summary>
    private static void keepCorrupted(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Copy(path, $"{path}.corrupted", true);
            }
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }
    }

    public static void Reload()
    {
        Save();
        Load();
    }

    public static void SetCurrentProfile(string profile = null)
    {
        profile ??= GetCurrentProfile();

        FileOperations.WriteSafely($"{Constants.USER_FOLDER}/current_profile.txt", profile);
    }

    public static string GetCurrentProfile()
    {
        string file = $"{Constants.USER_FOLDER}/current_profile.txt";

        if (File.Exists(file))
        {
            return File.ReadAllText(file);
        }

        return "default";
    }

    public static string[] GetUserFolderPointerContent()
    {
        string currentDir = "";
        string previousDir = "";

        if (!File.Exists(Constants.USER_FOLDER_POINTER) || string.IsNullOrWhiteSpace(File.ReadAllText(Constants.USER_FOLDER_POINTER)))
        {
            currentDir = Constants.DEFAULT_USER_FOLDER;
            File.WriteAllText(Constants.USER_FOLDER_POINTER, $"CurrentDir:{Constants.DEFAULT_USER_FOLDER}\nPreviousDir:");
            return [currentDir, previousDir];
        }

        string pointerContent = File.ReadAllText(Constants.USER_FOLDER_POINTER).Trim();
        string[] lines = pointerContent.Split("\n");

        foreach (string line in lines)
        {
            string normalLine = line.TrimEnd('\r');

            if (normalLine.StartsWith("CurrentDir:"))
            {
                currentDir = normalLine.Substring("CurrentDir:".Length);
            }
            else if (normalLine.StartsWith("PreviousDir:"))
            {
                previousDir = normalLine.Substring("PreviousDir:".Length);
            }
            else
            {
                Logger.Error("Unexpected line in user pointer file.");
            }
        }

        return [currentDir, previousDir];
    }

    public static string GetUserFolder()
    {
        string[] paths = GetUserFolderPointerContent();
        string currentDir = paths[0];

        try
        {
            var _ = Directory.EnumerateFileSystemEntries(currentDir);
        }
        catch (Exception exception)
        {
            // The pointer stays, so the folder is used again once it is back
            MissingUserFolder = currentDir;
            Logger.Error(exception);
            return Constants.DEFAULT_USER_FOLDER;
        }

        return currentDir;
    }

    /// <summary>
    /// Says once that the user folder is missing. Clicking the message keeps the default folder for good.
    /// </summary>
    public static void ReportMissingUserFolder()
    {
        if (MissingUserFolder == null)
        {
            return;
        }

        string missing = MissingUserFolder;
        MissingUserFolder = null;

        _ = ToastNotification.Notify(
            I18n.Tr("User folder {0} can't be opened, so the default one is used for now. Click to always use the default one", missing),
            2,
            autoTraslate: false,
            onClick: () => writeUserFolderPointer(Constants.DEFAULT_USER_FOLDER, missing)
        );
    }

    private static void writeUserFolderPointer(string current, string previous) =>
        FileOperations.WriteSafely(Constants.USER_FOLDER_POINTER, $"CurrentDir:{current}\nPreviousDir:{previous}");

    public static string GetPreviousUserFolder()
    {
        string[] paths = GetUserFolderPointerContent();
        string previousDir = paths[1];

        if (string.IsNullOrWhiteSpace(previousDir))
        {
            return "";
        }

        try
        {
            var _ = Directory.EnumerateFileSystemEntries(previousDir);
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
            return "";
        }

        return previousDir;
    }

    public static void SetUserFolder(string path)
    {
        try
        {
            var _ = Directory.EnumerateFileSystemEntries(path);
        }
        catch (Exception exception)
        {
            ToastNotification.Notify("Invalid User Path. Setting has not been changed.", 2);
            Logger.Error(exception);
            showCurrentUserFolder();
            return;
        }

        // Copying a folder into itself or into its own parent would recurse into the copy or overwrite the source
        bool inside = isSameOrInside(path, Constants.USER_FOLDER);
        bool contains = isSameOrInside(Constants.USER_FOLDER, path);

        if (inside && contains)
        {
            // Already the user folder: nothing to change or copy
            return;
        }

        if (inside || contains)
        {
            ToastNotification.Notify("The new user folder cannot be inside the current one, or contain it", 2);
            showCurrentUserFolder();
            return;
        }

        var popup = new OptionPopup("Restart required.", "Would you like to restart the game?");

        popup.AddOption(
            "Restart",
            Callable.From(() =>
            {
                writeUserFolderPointer(path, Constants.USER_FOLDER);
                RestartGame();
            })
        );
        popup.AddOption("Restart And Copy", Callable.From(() => showUserFolderConfirmationPopup(path)));
        popup.AddOption("Cancel", Callable.From(cancelUserFolderChange));
        popup.Canceled += cancelUserFolderChange;

        SettingsMenu.Instance.Hide();
        popup.Show();
    }

    private static void cancelUserFolderChange()
    {
        showCurrentUserFolder();

        // It was only hidden for the popup
        if (Shown)
        {
            SettingsMenu.Instance.Show();
        }
    }

    /// <summary>
    /// Puts the folder in use back into the setting after a change that didn't happen
    /// </summary>
    private static void showCurrentUserFolder() =>
        // Once the setting is done changing to the other one
        Callable.From(() => Instance.Settings.SetUserFolderPath.Value = Constants.USER_FOLDER).CallDeferred();

    /// <summary>
    /// Whether folder <paramref name="path"/> is <paramref name="folder"/> or somewhere inside it
    /// </summary>
    private static bool isSameOrInside(string path, string folder)
    {
        static string withSeparator(string dir)
        {
            dir = Path.GetFullPath(dir);
            return Path.EndsInDirectorySeparator(dir) ? dir : dir + Path.DirectorySeparatorChar;
        }

        string full = withSeparator(path);
        string parent = withSeparator(folder);
        StringComparison comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        return full.StartsWith(parent, comparison);
    }

    // the HideNotifications bool exists to prevent a lot of toasts that inform the user of changing the skin to "default",
    // this bool is only used inside of SkinManager.Load.
    public static void ResetToDefaults()
    {
        string[] excludeFromReset = ["SetUserFolderPath", "SetUserFolderDialog"];

        HideNotifications = true;

        try
        {
            SettingsProfile defaults = new SettingsProfile();

            foreach (var property in typeof(SettingsProfile).GetProperties())
            {
                if (!typeof(ISettingsItem).IsAssignableFrom(property.PropertyType))
                    continue;
                if (excludeFromReset.Contains(property.Name))
                    continue;

                ISettingsItem current = (ISettingsItem)property.GetValue(Instance.Settings);
                ISettingsItem defs = (ISettingsItem)property.GetValue(defaults);

                current.SetVariant(defs.GetVariant());
            }

            Save();
        }
        finally
        {
            HideNotifications = false;
        }

        ToastNotification.Notify("Settings reset to default successfully!");
    }

    public static void RestartGame()
    {
        Rhythia.SaveProgress();

        int pid = OS.GetProcessId();
        string executablePath = OS.GetExecutablePath();

        switch (OS.GetName())
        {
            case "Windows":
                // A ' inside a PowerShell single-quoted string is written ''
                OS.CreateProcess(
                    "powershell.exe",
                    ["-Command", $"Wait-Process -Id {pid}; Start-Process -FilePath '{executablePath.Replace("'", "''")}'"]
                );
                break;
            case "macOS":
                OS.CreateProcess("/bin/sh", ["-c", $"{Platform.WaitForExitScript}; open {Platform.ShellQuote(Platform.MacAppBundlePath)}"]);
                break;
            case "Linux":
                OS.CreateProcess("/bin/sh", ["-c", $"{Platform.WaitForExitScript}; exec {Platform.ShellQuote(executablePath)}"]);
                break;
        }

        Instance.GetTree().Quit();
    }

    private static void showUserFolderConfirmationPopup(string destinationPath)
    {
        string popupMessage =
            $"{I18n.Tr("This will overwrite the contents of the new folder and double the game in size unless you remove the old files.")}\n\n{I18n.Tr("PS: you can find the old folder in {0} > {1} > {2}", I18n.Tr("Settings"), I18n.Tr("Other"), I18n.Tr("Open Previous User Folder"))}";

        var popup = new OptionPopup(I18n.Tr("Are you sure?"), popupMessage, true);

        popup.AddOption(
            I18n.Tr("Restart And Copy"),
            Callable.From(() =>
            {
                try
                {
                    Rhythia.SaveProgress();
                    FileOperations.CopyDir(Constants.USER_FOLDER, destinationPath, true);
                    File.Delete(Path.Combine(destinationPath, "user_folder_path.txt"));

                    // Only once everything is there. This also writes the file again if the new folder is the default one
                    writeUserFolderPointer(destinationPath, Constants.USER_FOLDER);
                }
                catch (Exception exception)
                {
                    Logger.Error(exception);
                    ToastNotification.Notify("Could not copy the user folder. Setting has not been changed.", 2);
                    cancelUserFolderChange();
                    return;
                }

                RestartGame();
            })
        );
        popup.AddOption(I18n.Tr("Cancel"), Callable.From(cancelUserFolderChange));
        popup.Canceled += cancelUserFolderChange;

        popup.Show();
    }
}

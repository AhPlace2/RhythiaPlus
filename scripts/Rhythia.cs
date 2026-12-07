using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class Rhythia : Node
{
    private static bool loaded = false;

    [Signal]
    public delegate void FilesDroppedEventHandler(string[] files);

    public static Rhythia Instance;
    public static bool Quitting { get; private set; } = false;

    // Updates once on startup
    public static CameraMode[] CameraModes = [];
    public static Modifier[] Modifiers = [];

    // For Temporary Maps
    public static List<Modifier> TempMods = [new NoFailModifier()];
    public static CameraMode TempCam = new CameraLock();

    public static bool TempMode = false;
    public static string TextFilePath = null;
    public static string AudioFilePath = null;
    public static string StartFromParameter = "";
    public static string SpeedParameter = "1";

    /// <summary>
    /// Completes once the startup legacy map migration is done (or failed). MapCache.Load waits for it,
    /// so the full cache sync never runs on the same database while migrated maps are still being inserted
    /// </summary>
    public static readonly TaskCompletionSource LEGACY_MAPS_MIGRATED = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override async void _Ready()
    {
        Instance = this;

        GetTree().AutoAcceptQuit = false;

        // Temporary map testing support. Parsed before anything awaits, so the map cache and the main
        // scene (which are set up before the migration below finishes) already see TempMode
        string[] cmdArgs = OS.GetCmdlineArgs();

        foreach (string command in cmdArgs)
        {
            string[] split = command.Split("=", 2);

            if (split.Length < 2)
            {
                continue;
            }

            switch (split[0])
            {
                case "--t":
                    TextFilePath = split[1];
                    break;
                case "--a":
                    AudioFilePath = split[1];
                    break;
                case "--sp":
                    SpeedParameter = split[1];
                    break;
                case "--sf":
                    StartFromParameter = split[1];
                    break;
                default:
                    break;
            }
        }

        TempMode = TextFilePath != null;

        try
        {
            // Settings

            if (!File.Exists($"{Constants.USER_FOLDER}/profiles/default.json"))
            {
                SettingsManager.Save("default");
            }

            try
            {
                SettingsManager.Load();
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
                SettingsManager.Save();
            }

            // Stats
            Stats.Initialize();
            Stats.Instance.GamesOpened++;

            // Map import
            // A new player has no maps folder yet
            Directory.CreateDirectory($"{Constants.USER_FOLDER}/maps");

            var nonConvertedMaps = Directory
                .EnumerateFiles($"{Constants.USER_FOLDER}/maps", $"*.*", SearchOption.AllDirectories)
                .Where(f =>
                    !f.GetExtension().Equals(Constants.DEFAULT_MAP_EXT, StringComparison.CurrentCultureIgnoreCase)
                    && MapParser.IsValidExt(f.GetExtension().ToLowerInvariant())
                );

            await MapParser.BulkImport([.. nonConvertedMaps], notify: true, migrateLegacyMaps: true);
        }
        finally
        {
            LEGACY_MAPS_MIGRATED.TrySetResult();
        }

        if (TempMode)
        {
            var tempMap = MapParser.Decode(TextFilePath, AudioFilePath);

            Game.Play(tempMap, 1.0, 0.0, TempCam, TempMods);
        }

        RegisterCameraModes();
        RegisterModifiers();
        ScoreConverter.Start();

        if (SmokeTestRunner.Requested())
        {
            AddChild(new SmokeTestRunner());
        }

        // Downloads left behind by a link import that was cut short
        _ = System.Threading.Tasks.Task.Run(MapLinkImport.CleanUpLeftovers);

        GetViewport()
            .Connect(
                "files_dropped",
                Callable.From(
                    (string[] files) =>
                    {
                        EmitSignal(SignalName.FilesDropped, files);

                        List<string> maps = [];
                        List<Replay> replays = [];

                        foreach (string file in files)
                        {
                            string ext = file.GetExtension().ToLowerInvariant();

                            if (MapParser.IsValidExt(ext) || ext == "zip")
                            {
                                maps.Add(file);
                            }
                            else
                            {
                                switch (ext)
                                {
                                    case "phxr":
                                        // One unreadable replay must not stop the rest of the drop from importing
                                        try
                                        {
                                            Replay replay = new(file);

                                            if (!replay.Valid)
                                            {
                                                continue;
                                            }

                                            replays.Add(replay);
                                        }
                                        catch (Exception exception)
                                        {
                                            Logger.Error(exception);
                                        }
                                        break;
                                }
                            }
                        }

                        if (maps.Count > 0)
                        {
                            _ = MapLinkImport.ImportFiles([.. maps]);

                            if (SceneManager.Scene is MainMenu)
                            {
                                var menu = SceneManager.Scene as MainMenu;
                                menu.Transition(menu.PlayMenu);
                            }
                        }

                        if (replays.Count > 0)
                        {
                            List<Replay> matching = [];

                            foreach (Replay replay in replays)
                            {
                                if (replay == replays[0])
                                {
                                    matching.Add(replay);
                                }
                            }

                            Game.Play(
                                new Map { FolderPath = matching[0].MapFilePath },
                                matching[0].Speed,
                                matching[0].StartFrom,
                                matching[0].CameraMode,
                                matching[0].Modifiers,
                                null,
                                [.. matching]
                            );
                        }
                    }
                )
            );

        loaded = true;
    }

    public static void RegisterCameraModes()
    {
        CameraModes = [new CameraLock(), new CameraSpin()];
    }

    public static void RegisterModifiers()
    {
        Modifiers =
        [
            new NoFailModifier(),
            new AutoplayModifier(),
            new GhostModifier(),
            new StrobeModifier(),
            new FlickerModifier(),
            new FlashlightModifier(),
            new ChaosModifier(),
            new VortexModifier(),
            new EarthquakeModifier(),
            new HorizontalFlipModifier(),
            new VerticalFlipModifier(),
            new HardrockModifier(),
            new SuddenDeathModifier(),
            new PerfectionModifier(),
            new ReverseModifier(),
            new SpinNotesModifier(),
            new ClickModifier(),
        ];
    }

    /// <summary>
    /// Saves settings and stats while the game runs, so a crash loses little. Called between scenes, where a short
    /// hitch doesn't show.
    /// </summary>
    public static void SaveProgress()
    {
        // Smoke tests change settings for a moment, and a map test from the editor runs next to the real game
        if (!loaded || Quitting || TempMode || SmokeTestRunner.Requested())
        {
            return;
        }

        attempt(SettingsManager.SaveIfChanged);
        attempt(Stats.Save);
    }

    private static void attempt(Action step)
    {
        try
        {
            step();
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }
    }

    public static void Quit()
    {
        if (Quitting)
        {
            return;
        }

        Quitting = true;

        Logger.Log("Attempting to quit...");

        bool playing = (Game.Instance?.Runner?.Playing ?? false) && (!Game.Attempt?.IsReplay ?? false);

        // Quitting only starts once, so a step that fails (a full disk, a missing folder) must not keep the window open
        if (playing)
        {
            attempt(() => Game.Instance.Runner.Stop(false));
        }

        if (loaded)
        {
            attempt(() => SettingsManager.Save());
            attempt(Stats.Save);
        }

        attempt(Discord.Client.Dispose);

        var quitTween = Instance.CreateTween();
        quitTween
            .TweenCallback(
                Callable.From(() =>
                {
                    Logger.Log("Quitting");
                    Instance.GetTree().Quit();
                })
            )
            .SetDelay(0.5);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            if (SceneManager.Scene != null && SceneManager.Scene is Game)
            {
                Stats.Instance.RageQuits++;
            }

            Quit();
        }
        else if (what == NotificationApplicationFocusOut)
        {
            Engine.MaxFps = 30;
        }
        // macOS sends this before the settings are there; loading them sets the frame rate
        else if (what == NotificationApplicationFocusIn && SettingsManager.Instance?.Settings is { } settings)
        {
            Engine.MaxFps = settings.LockFPS ? settings.FPS : 0;
        }
    }
}

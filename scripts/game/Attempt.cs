using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class Attempt : RefCounted
{
    public ulong TimeStarted;
    public double DeathTime = -1;

    /// <summary>
    /// Each time the run would have ended but went on, because of No Fail, in milliseconds
    /// </summary>
    public List<double> Deaths = [];
    public string ID;
    public Map Map;

    /// <summary>
    /// The map's entry in the library (<see cref="MapManager.Maps"/>). <see cref="Map"/> is a fresh decode of its files
    /// without database state, so play counts and offsets are read from and saved to this one. Null for maps not in the library.
    /// </summary>
    public Map LibraryMap;
    public CameraMode CameraMode { get; set; } = new CameraLock();
    public List<Modifier> Modifiers { get; set; } = [];
    public Dictionary<Type, List<ITimelineObject>> Objects { get; set; } = [];
    public SettingsProfile Settings;
    public bool UseFadeOut = true;
    public bool IsReplay = false;
    public bool Stopped = false;

    /// <summary>
    /// How often the player paused this attempt
    /// </summary>
    public int Pauses;
    public bool Paused = false;
    public bool Alive = true;
    public bool CanSkip = false;
    public bool Qualifies = true;

    public string[] Players = [];

    public double Progress { get; set; }
    public double Speed;
    public double StartFrom;
    public double Length;

    public double Health = 100;
    public double HealthStep = 15;
    public bool HasHealthModifier = false;

    /// <summary>
    /// The lowest <see cref="Note.ApproachSpeed"/>: notes have to be shown this much earlier
    /// </summary>
    public double SlowestApproach = 1;

    /// <summary>
    /// Counts the hits, misses, combo and score of this attempt
    /// </summary>
    public ScoreCounter Counter { get; private set; }
    public double Accuracy => Counter.Accuracy;
    public uint Hits => Counter.Hits;
    public uint Misses => Counter.Misses;
    public uint Sum => Counter.Judged;
    public ulong Score => Counter.Score;
    public uint Combo => Counter.Combo;
    public uint ComboMultiplier => Counter.Multiplier;
    public uint ComboMultiplierProgress => Counter.MultiplierProgress;
    public uint ComboMultiplierIncrement => Counter.MultiplierIncrement;
    public double ModsMultiplier = 1;

    /// <summary>
    /// The grade to show once the attempt is over: failed runs are always an F
    /// </summary>
    public string FinalGrade => Alive && (!IsReplay || Replays[0].Status != "FAILED") ? Counter.Grade() : "F";
    public float[] HitsInfo = [];
    public Color LastHitColour = new();

    public Vector3 CameraPosition { get; set; } = new(0, 0, 3.75f);
    public Vector3 CameraRotation { get; set; } = Vector3.Zero;
    public Vector3 CameraBasisZ { get; set; } = new();

    /// <summary>
    /// Global local offset plus the map's own offset, in milliseconds
    /// </summary>
    public double AudioOffset => Settings.LocalOffset + Map.LocalOffset;

    public Vector2 CursorPosition = Vector2.Zero;
    public Vector2 RawCursorPosition = Vector2.Zero;
    public Vector2 BufferCursorPosition = Vector2.Zero;
    public double DistanceMM = 0;

    public ulong FirstNote = 0;
    public string ReplayPath;
    public Replay[] Replays;
    public List<float[]> ReplayFrames = [];
    public List<float> ReplaySkips = [];
    public float MaxReplayLength = 0;
    public ulong LastReplayFrame = 0;
    public uint ReplayFrameCountOffset = 0;
    public uint ReplayAttemptStatusOffset = 0;

    public Attempt(
        Map map,
        double speed,
        double startFrom,
        CameraMode cameraMode,
        List<Modifier> mods,
        string[] players = null,
        Replay[] replays = null
    )
    {
        ID = $"{map.Name}_{OS.GetUniqueId()}_{Time.GetDatetimeStringFromUnixTime((long)Time.GetUnixTimeFromSystem())}".Replace(":", "_");
        Settings = SettingsManager.Instance.Settings;
        Replays = replays;
        IsReplay = Replays != null;
        Map = map;
        Speed = speed;
        StartFrom = startFrom;
        // the song playing now isn't this map's yet; Runner.Play extends this to the map's audio length once it is loaded
        Length = Map.Length + 1000;
        Players = players ?? [];
        Progress = Speed * -1000 - Settings.ApproachTime * 1000 + StartFrom;
        CameraMode = cameraMode;
        Modifiers = mods;
        ModsMultiplier = Modifiers.Aggregate(1.0, (multiplier, mod) => multiplier * mod.ScoreMultiplier);
        HasHealthModifier = Modifiers.Any(mod => mod is IHealthModifier);
        Objects[typeof(Note)] = [.. map.Notes];
        HitsInfo = IsReplay ? Replays[0].Notes : new float[Map.Notes.Length];

        if (IsReplay)
        {
            foreach (var replay in Replays)
            {
                if (replay.Length > MaxReplayLength)
                {
                    MaxReplayLength = replay.Length;
                }
            }
        }

        if (StartFrom > 0)
        {
            Qualifies = false;

            foreach (var note in Map.Notes)
            {
                FirstNote = (ulong)note.Index;

                if (note.Millisecond >= StartFrom)
                {
                    break;
                }
            }
        }

        // Practice runs count from their first note, so a perfect one gets the full score too
        Counter = new(Map.Notes.Length - (int)FirstNote, Scoring.MultiplierIncrement(Map.Notes.Length), ModsMultiplier * Scoring.SpeedBonus(Speed));

        var skin = SkinManager.Instance.Skin;
        int index = (int)(FirstNote - 1) % skin.NoteColors.Length;

        if (Settings.CustomSpaceColor)
        {
            LastHitColour = Settings.SpaceColor;
        }
        else
        {
            LastHitColour = skin.NoteColors[^1];
        }
    }
}

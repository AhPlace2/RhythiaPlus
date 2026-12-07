using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Godot;
using util;

public struct Replay
{
    public string ID;
    public string MapID;
    public ulong MapNoteCount;
    public string MapFilePath;
    public ulong ReplayNoteCount;
    public string Player;

    public FileParser FileBuffer;
    public SettingsProfile Settings;
    public bool Valid;
    public float Length;
    public string Status;

    public double Speed;
    public double StartFrom;
    public ulong FirstNote;
    public CameraMode CameraMode;
    public List<Modifier> Modifiers;
    public double ApproachRate;
    public double ApproachDistance;
    public double ApproachTime;
    public double FadeIn;
    public bool FadeOut;
    public bool Pushback;
    public double Parallax;
    public double FoV;
    public double NoteSize;
    public double Sensitivity;

    public bool Complete;
    public ulong LastNote;
    public ulong LastFrame;
    public Vector2 CurrentPosition;
    public Frame[] Frames;
    public int FrameIndex;
    public float[] Notes;
    public float[] Skips;
    public int SkipIndex;

    public struct Frame(float progress, float x, float y)
    {
        public float Progress = progress;
        public Vector2 CursorPosition = new(x, y);

        public override readonly string ToString() => $"({CursorPosition}) @{Progress}ms";
    }

    public Replay(string path)
    {
        FileBuffer = new(path);
        Valid = true;
        Complete = false;
        LastNote = 0;
        LastFrame = 0;

        // Get the replay's hash
        byte[] bytes = FileBuffer.Get((int)FileBuffer.Length - 32);
        string ReplaySHA256 = FileBuffer.Get(32).Stringify();

        // crc32 is faster, will change later -fog
        if (SHA256.HashData(bytes).Stringify() != ReplaySHA256)
        {
            Valid = false;
            ToastNotification.Notify("Replay file corrupted", 2);
            Logger.Error($"Replay file corrupted; invalid SHA256 hash");
            return;
        }

        FileBuffer.Seek(0);

        string sig = FileBuffer.GetString(4);

        if (sig != "phxr")
        {
            Valid = false;
            ToastNotification.Notify("Replay file corrupted", 2);
            Logger.Error($"Replay file corrupted; invalid file sig {sig}");
            return;
        }

        int version = FileBuffer.GetUInt8();

        if (version == 1 || version == 2)
        {
            ID = path.GetFile().GetBaseName();
            Speed = FileBuffer.GetDouble();
            StartFrom = FileBuffer.GetDouble();
            ApproachRate = FileBuffer.GetDouble();
            ApproachDistance = FileBuffer.GetDouble();
            ApproachTime = ApproachDistance / ApproachRate;
            FadeIn = FileBuffer.GetDouble();
            FadeOut = FileBuffer.GetBool();
            Pushback = FileBuffer.GetBool();
            Parallax = FileBuffer.GetDouble();
            FoV = FileBuffer.GetDouble();
            NoteSize = FileBuffer.GetDouble();
            Sensitivity = FileBuffer.GetDouble();

            Settings = new();
            Settings.ApproachRate.Value = ApproachRate;
            Settings.ApproachDistance.Value = ApproachDistance;
            Settings.ApproachTime.Value = ApproachTime;
            Settings.FadeIn.Value = FadeIn;
            Settings.FadeOut.Value = FadeOut ? 100 : 0;
            Settings.Pushback.Value = Pushback;
            Settings.FoV.Value = FoV;
            Settings.NoteSize.Value = NoteSize;
            Settings.Sensitivity.Value = Sensitivity;

            ushort status = FileBuffer.GetUInt8();
            Status =
                status == 0 ? "PASSED"
                : status == 1 ? "DISQUALIFIED"
                : "FAILED";

            List<string> rawMods = [.. FileBuffer.GetString((int)FileBuffer.GetUInt32()).Split("_")];

            Modifiers = [];
            CameraMode = new CameraLock();

            foreach (string modName in rawMods)
            {
                // i hate this
                // this should be centralized
                switch (modName)
                {
                    case "NoFail":
                        Modifiers.Add(new NoFailModifier());
                        break;
                    case "Autoplay":
                        Modifiers.Add(new AutoplayModifier());
                        break;
                    case "Ghost":
                        Modifiers.Add(new GhostModifier());
                        break;
                    case "Chaos":
                        Modifiers.Add(new ChaosModifier());
                        break;
                    case "Flicker":
                        Modifiers.Add(new FlickerModifier());
                        break;
                    case "Flashlight":
                        Modifiers.Add(new FlashlightModifier());
                        break;
                    case "Earthquake":
                        Modifiers.Add(new EarthquakeModifier());
                        break;
                    case "Vortex":
                        Modifiers.Add(new VortexModifier());
                        break;
                    case "VFlip":
                        Modifiers.Add(new VerticalFlipModifier());
                        break;
                    case "HFlip":
                        Modifiers.Add(new HorizontalFlipModifier());
                        break;
                    case "Hardrock":
                        Modifiers.Add(new HardrockModifier());
                        break;
                    case "SuddenDeath":
                        Modifiers.Add(new SuddenDeathModifier());
                        break;
                    case "Spin":
                        CameraMode = new CameraSpin();
                        break;
                    default:
                        if (CreateModifier(modName) is Modifier modifier)
                        {
                            Modifiers.Add(modifier);
                        }
                        break;
                }
            }

            // Modifiers = new()
            // {
            //     ["NoFail"] = rawMods.Contains("NoFail"),
            //     ["Ghost"] = rawMods.Contains("Ghost"),
            //     ["Spin"] = rawMods.Contains("Spin"),
            //     ["Flashlight"] = rawMods.Contains("Flashlight"),
            //     ["Chaos"] = rawMods.Contains("Chaos"),
            //     ["HardRock"] = rawMods.Contains("HardRock")
            // };

            MapID = FileBuffer.GetString((int)FileBuffer.GetUInt32());

            MapNoteCount = FileBuffer.GetUInt64();
            MapFilePath = $"{Constants.USER_FOLDER}/maps/{MapID}";
            if (Path.GetExtension(MapFilePath).Equals(".phxm", StringComparison.OrdinalIgnoreCase))
            {
                Logger.Log($"Legacy Replay detected: {MapFilePath}");
                MapFilePath = Path.ChangeExtension(MapFilePath, null); // just in case it tries to read a .phxm file
            }

            // The map may have been sorted into another folder since
            if (!File.Exists($"{MapFilePath}/objects.phxmo") && MapManager.GetMapByFolder(MapFilePath) is Map moved)
            {
                MapFilePath = moved.FolderPath;
            }

            if (!Directory.Exists(MapFilePath))
            {
                Valid = false;
                ToastNotification.Notify("Replay map not found", 2);
                Logger.Log($"Replay map not found, path: {MapFilePath}");
                return;
            }

            Player = FileBuffer.GetString((int)FileBuffer.GetUInt32());
            Frames = new Frame[FileBuffer.GetUInt64()];
            CurrentPosition = new();
            FrameIndex = 0;
            SkipIndex = 0;

            if (Frames.Length <= 1)
            {
                Valid = false;
                return;
            }

            for (int i = 0; i < Frames.Length; i++)
            {
                Frames[i] = new(FileBuffer.GetFloat(), FileBuffer.GetFloat(), FileBuffer.GetFloat());
            }

            Length = Frames.Length > 0 ? Frames[^1].Progress : 0;
            Notes = new float[MapNoteCount];
            FirstNote = FileBuffer.GetUInt64();
            ReplayNoteCount = FileBuffer.GetUInt64();

            for (ulong i = 0; i < FirstNote; i++)
            {
                Notes[i] = -1;
            }

            // version 1 files were written with the integer factor 254 / 55 == 4
            float hitTimeScale = version == 1 ? 4f : Scoring.REPLAY_TIMING_SCALE;

            for (ulong i = FirstNote; i < FirstNote + ReplayNoteCount; i++)
            {
                ushort note = FileBuffer.GetUInt8();
                Notes[i] = note == 255 ? -1 : note / hitTimeScale;
            }

            for (ulong i = FirstNote + ReplayNoteCount; i < MapNoteCount; i++)
            {
                Notes[i] = -1;
            }

            Skips = new float[FileBuffer.GetUInt64()];

            for (int i = 0; i < Skips.Length; i++)
            {
                Skips[i] = FileBuffer.GetFloat();
            }
        }
        else
        {
            Valid = false;
            ToastNotification.Notify("Unsupported replay version", 2);
            Logger.Error($"Unsupported replay file version {version}");
        }
    }

    /// <summary>
    /// The first note of the run and the one after its last, within a map of <paramref name="noteCount"/> notes
    /// </summary>
    public readonly (int First, int Last) PlayedRange(int noteCount)
    {
        int first = (int)Math.Min(FirstNote, (ulong)noteCount);
        int last = (int)Math.Min(FirstNote + ReplayNoteCount, (ulong)Math.Min(noteCount, Notes?.Length ?? 0));

        return (first, Math.Max(first, last));
    }

    /// <summary>
    /// The last frame recorded at or before this time of the map, 0 before the first
    /// </summary>
    public readonly int FrameAt(double time)
    {
        int low = 0;
        int high = Frames.Length - 1;

        while (low < high)
        {
            int middle = (low + high + 1) / 2;

            if (Frames[middle].Progress <= time)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>
    /// Where the cursor was at this time of the map
    /// </summary>
    public readonly Vector2 PositionAt(double time)
    {
        int index = FrameAt(time);
        Frame frame = Frames[index];
        Frame next = Frames[Math.Min(index + 1, Frames.Length - 1)];

        if (next.Progress <= frame.Progress)
        {
            return frame.CursorPosition;
        }

        double weight = (time - frame.Progress) / (next.Progress - frame.Progress);

        return frame.CursorPosition.Lerp(next.CursorPosition, (float)Math.Clamp(weight, 0, 1));
    }

    /// <summary>
    /// Creates a fresh instance of the registered modifier with this name, or null if none matches
    /// </summary>
    public static Modifier CreateModifier(string name)
    {
        Modifier registered = Rhythia.Modifiers.FirstOrDefault(mod => mod.Name == name);

        return registered == null ? null : (Modifier)Activator.CreateInstance(registered.GetType());
    }

    public override readonly string ToString() => ID;

    public override readonly bool Equals(object obj)
    {
        return GetHashCode() == obj.GetHashCode();
    }

    public override readonly int GetHashCode()
    {
        int hashCode = 0;
        byte[] bytes = $"{MapID}{Valid}{Speed}{StartFrom}{Modifiers}".ToUtf16Buffer();
        byte[] hash = SHA256.HashData(bytes);

        for (int i = 0; i < hash.Length; i += 4)
        {
            hashCode += BitConverter.ToInt32(hash, i); // this is so ass
        }

        return hashCode;
    }

    public static bool operator ==(Replay left, Replay right) => left.Equals(right);

    public static bool operator !=(Replay left, Replay right) => !(left == right);
}

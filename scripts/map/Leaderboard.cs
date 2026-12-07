using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Godot;

public struct Leaderboard
{
    private static readonly System.Threading.Lock file_lock = new();

    public string MapID;
    public bool Valid = false;
    public string Path;
    public uint ScoreCount;
    public List<Score> Scores = [];

    public Leaderboard() { }

    /// <summary>
    /// The folder with one leaderboard file per map, named like the map
    /// </summary>
    public static string Folder => $"{Constants.USER_FOLDER}/pbs";

    /// <summary>
    /// Reads a leaderboard file. If it can't be read it is kept as "name.corrupted" and <see cref="Valid"/> stays false.
    /// </summary>
    public Leaderboard(string mapID, string path)
    {
        MapID = mapID;
        Path = path;

        try
        {
            read(File.ReadAllBytes(path));
            Valid = true;
        }
        catch (Exception exception)
        {
            Logger.Error($"Leaderboard {path} could not be read: {exception.Message}");
            Scores = [];
            ScoreCount = 0;
            setAside(path);
        }
    }

    /// <summary>
    /// The map's saved scores, converted to the current scoring if they are older. Not <see cref="Valid"/> if there are none.
    /// </summary>
    /// <param name="noteTimes">When each note of the map comes, in milliseconds; null if the map isn't installed</param>
    public static Leaderboard Load(string mapID, int[] noteTimes)
    {
        string path = $"{Folder}/{mapID}";

        lock (file_lock)
        {
            if (!File.Exists(path))
            {
                return new() { MapID = mapID, Path = path };
            }

            Leaderboard leaderboard = new(mapID, path);

            if (leaderboard.Valid)
            {
                try
                {
                    ScoreConverter.Convert(leaderboard, noteTimes);
                }
                catch (Exception exception)
                {
                    Logger.Error(exception);
                }
            }

            return leaderboard;
        }
    }

    /// <summary>
    /// Adds a score to the map's saved ones
    /// </summary>
    public static void AddScore(string mapID, int[] noteTimes, Score score)
    {
        lock (file_lock)
        {
            Leaderboard leaderboard = Load(mapID, noteTimes);
            leaderboard.Add(score);
            leaderboard.Save();
        }
    }

    private void read(byte[] bytes)
    {
        if (bytes.Length < 36 || !SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32)).AsSpan().SequenceEqual(bytes.AsSpan(bytes.Length - 32)))
        {
            throw new InvalidDataException("invalid leaderboard hash");
        }

        FileParser file = new(bytes);
        uint count = file.GetUInt32();

        for (uint i = 0; i < count; i++)
        {
            Scores.Add(new(file.Get((int)file.GetUInt32())));
        }

        Scores.Sort(new ScoreComparer());
        ScoreCount = count;
    }

    private static void setAside(string path)
    {
        try
        {
            File.Move(path, $"{path}.corrupted", true);
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
        }
    }

    public void Add(Score score)
    {
        Scores.Add(score);
        Scores.Sort(new ScoreComparer());

        if (Scores.Count > 8)
        {
            Scores.RemoveRange(8, Scores.Count - 8);
        }

        ScoreCount = (uint)Scores.Count;
    }

    /// <summary>
    /// Writes the file. It is replaced in one step, so a crash can't leave half of it.
    /// </summary>
    public readonly void Save()
    {
        lock (file_lock)
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);

            writer.Write((uint)Scores.Count);

            foreach (Score score in Scores)
            {
                byte[] entry = score.ToBytes();
                writer.Write((uint)entry.Length);
                writer.Write(entry);
            }

            writer.Flush();
            writer.Write(SHA256.HashData(stream.ToArray()));
            writer.Flush();

            Directory.CreateDirectory(Folder);
            File.WriteAllBytes($"{Path}.tmp", stream.ToArray());
            File.Move($"{Path}.tmp", Path, true);
        }
    }

    public struct Score
    {
        public string AttemptID;
        public string Player;
        public bool Qualifies;
        public ulong Value;
        public double Accuracy;
        public double Time;
        public double Progress;
        public double MapLength;
        public double Speed;
        public Dictionary<string, bool> Modifiers;

        /// <summary>
        /// The <see cref="Scoring.VERSION"/> the score was counted with
        /// </summary>
        public int ScoringVersion = 1;
        public string Grade = "";

        /// <summary>
        /// The score before it was converted from older scoring, 0 if it never was
        /// </summary>
        public ulong OldValue;

        /// <summary>
        /// Converted without a replay, from the old score and accuracy
        /// </summary>
        public bool Estimated;

        public Score(byte[] buffer)
        {
            FileParser FileBuffer = new(buffer);

            int attemptIdLength = (int)FileBuffer.GetUInt32();
            // Logger.Log($"[Leaderboard] attemptId length={attemptIdLength}, remaining={FileBuffer.Length - FileBuffer.Pointer}");
            AttemptID = FileBuffer.GetString(attemptIdLength);

            int playerLength = (int)FileBuffer.GetUInt32();
            // Logger.Log($"[Leaderboard] player length={playerLength}, remaining={FileBuffer.Length - FileBuffer.Pointer}");
            Player = FileBuffer.GetString(playerLength);

            Qualifies = FileBuffer.GetBool();
            Value = FileBuffer.GetUInt64();
            Accuracy = FileBuffer.GetDouble();
            Time = FileBuffer.GetDouble();
            Progress = FileBuffer.GetDouble();
            MapLength = FileBuffer.GetDouble();
            Speed = FileBuffer.GetDouble();
            Modifiers = [];

            int modifiersLength = (int)FileBuffer.GetUInt32();
            // Logger.Log($"[Leaderboard] modifiers length={modifiersLength}, remaining={FileBuffer.Length - FileBuffer.Pointer}");

            foreach (
                KeyValuePair<string, bool> entry in (Godot.Collections.Dictionary<string, bool>)
                    Json.ParseString(FileBuffer.GetString(modifiersLength))
            )
            {
                Modifiers[entry.Key] = entry.Value;
            }

            // Not in files from before the scoring had versions. Those versions of the game skip it.
            if (FileBuffer.Remaining > 0)
            {
                ScoringVersion = FileBuffer.GetUInt8();
                Grade = FileBuffer.GetString((int)FileBuffer.GetUInt32());
                OldValue = FileBuffer.GetUInt64();
                Estimated = FileBuffer.GetBool();
            }
        }

        public Score(
            string id,
            string player,
            bool qualifies,
            ulong value,
            double accuracy,
            double time,
            double progress,
            double mapLength,
            double speed,
            Dictionary<string, bool> modifiers,
            string grade
        )
        {
            AttemptID = id;
            Player = player;
            Qualifies = qualifies;
            Value = value;
            Accuracy = accuracy;
            Time = time;
            Progress = progress;
            MapLength = mapLength;
            Speed = speed;
            Modifiers = modifiers;
            Grade = grade;
            ScoringVersion = Scoring.VERSION;
        }

        public readonly byte[] ToBytes()
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);

            void writeString(string text)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
                writer.Write((uint)bytes.Length);
                writer.Write(bytes);
            }

            writeString(AttemptID);
            writeString(Player);
            writer.Write(Qualifies);
            writer.Write(Value);
            writer.Write(Accuracy);
            writer.Write(Time);
            writer.Write(Progress);
            writer.Write(MapLength);
            writer.Write(Speed);

            Godot.Collections.Dictionary<string, bool> modifiers = [];

            foreach (KeyValuePair<string, bool> entry in Modifiers)
            {
                modifiers[entry.Key] = entry.Value;
            }

            writeString(Json.Stringify(modifiers));

            if (ScoringVersion > 1)
            {
                writer.Write((byte)ScoringVersion);
                writeString(Grade);
                writer.Write(OldValue);
                writer.Write(Estimated);
            }

            writer.Flush();

            return stream.ToArray();
        }

        public override readonly string ToString() => $"{Accuracy}, {Value} by {Player}";
    }

    public struct ScoreComparer : IComparer<Score>
    {
        public readonly int Compare(Score a, Score b)
        {
            return b.Value.CompareTo(a.Value);
        }
    }
}

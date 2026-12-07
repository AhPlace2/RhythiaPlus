using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Godot;
using util;

/// <summary>
/// Converts saved scores from the first scoring (100 points per note, multiplier up to 8) to the one in <see cref="Scoring"/>.
/// A score with a replay is counted again note by note. Without one it is estimated from the old score and accuracy.
/// The original files are kept in <see cref="BackupFolder"/>.
/// </summary>
public static class ScoreConverter
{
    private const uint old_max_multiplier = 8;

    // Over the hit window, late hits lose about twice as much now as they did before
    private const double timing_loss_change = 2;

    // 2026-12-04 22:36:41 UTC. Until then the bonus of modifiers was shown but never counted
    private const double modifiers_counted_since = 1796423801;

    // Where the misses were isn't saved, only how many. Estimates average this many random ways to place them,
    // in this many groups per miss: people rarely miss every note on its own.
    private const int estimate_layouts = 9;
    private const double groups_per_miss = 0.75;

    /// <summary>
    /// Leaderboard files as they were before their scores were converted
    /// </summary>
    public static string BackupFolder => $"{Constants.USER_FOLDER}/pbs_old_scoring";

    /// <summary>
    /// When each note of a map comes, in milliseconds, or null if its notes can't be read
    /// </summary>
    public static int[] NoteTimes(Map map)
    {
        try
        {
            string path = $"{map.FolderPath}/objects.phxmo";

            return File.Exists(path) ? [.. MapParser.DecodePHXMO(File.ReadAllBytes(path)).Select(note => note.Millisecond)] : null;
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
            return null;
        }
    }

    /// <summary>
    /// Converts every saved score in the background the first time the game runs with the current scoring.
    /// Scores of maps that aren't installed are converted when the map is back.
    /// </summary>
    public static void Start()
    {
        if (Rhythia.TempMode || Stats.Instance.ScoringVersion >= Scoring.VERSION)
        {
            return;
        }

        if (MapManager.Initialized)
        {
            run();
        }
        else
        {
            MapManager.MapsInitialized += _ => run();
        }
    }

    private static void run()
    {
        Dictionary<string, Map> maps = [];

        foreach (Map map in MapManager.Maps)
        {
            maps[map.Name] = map;
        }

        Task.Run(() =>
        {
            try
            {
                (int converted, ulong highest, double ratio) = ConvertAll(maps);

                Callable
                    .From(() =>
                    {
                        Stats.Instance.ConvertScores(highest, ratio);
                        Stats.Save();

                        if (converted > 0)
                        {
                            _ = ToastNotification.Notify(I18n.Tr("Scoring has changed: {0} saved scores were converted", converted));
                        }
                    })
                    .CallDeferred();
            }
            catch (Exception exception)
            {
                Logger.Error(exception);
            }
        });
    }

    /// <summary>
    /// Converts all leaderboards. Returns how many scores are converted, the highest pass and how much passes changed on average.
    /// </summary>
    public static (int converted, ulong highest, double ratio) ConvertAll(Dictionary<string, Map> maps)
    {
        int converted = 0;
        ulong highest = 0;
        double before = 0;
        double after = 0;

        if (!Directory.Exists(Leaderboard.Folder))
        {
            return (0, 0, 1);
        }

        foreach (string path in Directory.GetFiles(Leaderboard.Folder))
        {
            string name = Path.GetFileName(path);

            if (name.EndsWith(".tmp", StringComparison.Ordinal) || name.EndsWith(".corrupted", StringComparison.Ordinal) || name.StartsWith('.'))
            {
                continue;
            }

            try
            {
                Leaderboard leaderboard = Leaderboard.Load(name, maps.TryGetValue(name, out Map map) ? NoteTimes(map) : null);

                foreach (Leaderboard.Score score in leaderboard.Scores.Where(score => score.ScoringVersion == Scoring.VERSION))
                {
                    converted += score.OldValue > 0 ? 1 : 0;

                    if (!score.Qualifies)
                    {
                        continue;
                    }

                    highest = Math.Max(highest, score.Value);

                    if (score.OldValue > 0)
                    {
                        before += score.OldValue;
                        after += score.Value;
                    }
                }
            }
            catch (Exception exception)
            {
                // One file that can't be read or written must not stop the rest
                Logger.Error(exception);
            }
        }

        return (converted, highest, before > 0 ? after / before : 1);
    }

    /// <summary>
    /// Converts and saves a leaderboard's older scores. Leaves them as they are if the number of notes isn't known.
    /// </summary>
    public static void Convert(Leaderboard leaderboard, int[] noteTimes)
    {
        List<Leaderboard.Score> scores = leaderboard.Scores;

        if (Rhythia.Modifiers.Length == 0)
        {
            return;
        }

        if (scores.All(score => score.ScoringVersion >= Scoring.VERSION))
        {
            repairEstimates(leaderboard, noteTimes);
            return;
        }

        float[][] replays = [.. scores.Select(score => score.ScoringVersion < Scoring.VERSION ? readReplay(score) : null)];
        int notes = noteTimes?.Length > 0 ? noteTimes.Length : replays.FirstOrDefault(replay => replay != null)?.Length ?? 0;

        if (notes == 0)
        {
            return;
        }

        Dictionary<string, ulong> originals = backUp(leaderboard);

        for (int i = 0; i < scores.Count; i++)
        {
            Leaderboard.Score score = scores[i];

            if (score.ScoringVersion >= Scoring.VERSION)
            {
                continue;
            }

            // An older version of the game drops the mark of converted scores when it saves; the backup still has the original
            score.OldValue = originals.TryGetValue(score.AttemptID, out ulong original) ? original : score.Value;

            ScoreCounter counter = replays[i]?.Length == notes ? fromReplay(score, replays[i]) : null;
            score.Estimated = counter == null;

            if (counter != null)
            {
                score.Value = counter.Score;
                score.Grade = score.Qualifies ? counter.Grade() : "F";
            }
            else
            {
                (score.Value, score.Grade) = Estimate(score, notes, noteTimes);
            }

            score.ScoringVersion = Scoring.VERSION;
            scores[i] = score;
        }

        scores.Sort(new Leaderboard.ScoreComparer());
        leaderboard.Save();
    }

    /// <summary>
    /// Estimates again what was estimated as if the bonus of its modifiers had been counted, which gave too little.
    /// The same score always gets the same estimate, so this only changes a leaderboard once.
    /// </summary>
    private static void repairEstimates(Leaderboard leaderboard, int[] noteTimes)
    {
        List<Leaderboard.Score> scores = leaderboard.Scores;
        bool changed = false;

        for (int i = 0; i < scores.Count && noteTimes?.Length > 0; i++)
        {
            Leaderboard.Score score = scores[i];

            if (!score.Estimated || score.OldValue == 0 || score.Time >= modifiers_counted_since || modifierBonus(score) == 1)
            {
                continue;
            }

            (ulong value, string grade) = Estimate(score, noteTimes.Length, noteTimes);

            if (value == score.Value && grade == score.Grade)
            {
                continue;
            }

            (score.Value, score.Grade) = (value, grade);
            scores[i] = score;
            changed = true;
        }

        if (changed)
        {
            scores.Sort(new Leaderboard.ScoreComparer());
            leaderboard.Save();
        }
    }

    /// <summary>
    /// Keeps the file as it was and returns the original scores by attempt
    /// </summary>
    private static Dictionary<string, ulong> backUp(Leaderboard leaderboard)
    {
        string backup = $"{BackupFolder}/{leaderboard.MapID}";
        Dictionary<string, ulong> originals = [];

        Directory.CreateDirectory(BackupFolder);

        if (!File.Exists(backup))
        {
            File.Copy(leaderboard.Path, backup);
            return originals;
        }

        foreach (Leaderboard.Score score in new Leaderboard(leaderboard.MapID, backup).Scores.Where(score => score.ScoringVersion < Scoring.VERSION))
        {
            originals[score.AttemptID] = score.Value;
        }

        return originals;
    }

    private static ScoreCounter counterFor(Leaderboard.Score score, int notes) =>
        new(notes, Scoring.MultiplierIncrement(notes), modifierBonus(score) * Scoring.SpeedBonus(score.Speed));

    private static double modifierBonus(Leaderboard.Score score) =>
        Rhythia
            .Modifiers.Where(modifier => score.Modifiers.GetValueOrDefault(modifier.Name))
            .Aggregate(1.0, (bonus, mod) => bonus * mod.ScoreMultiplier);

    /// <summary>
    /// Counts a replay's hits and misses again. Returns null if they aren't the ones the score was saved with.
    /// </summary>
    private static ScoreCounter fromReplay(Leaderboard.Score score, float[] timings)
    {
        ScoreCounter counter = counterFor(score, timings.Length);

        foreach (float timing in timings)
        {
            if (float.IsNaN(timing))
            {
                break;
            }

            if (timing < 0)
            {
                counter.Miss();
            }
            else
            {
                counter.Hit(Scoring.Judge(timing));
            }
        }

        return Math.Abs(counter.Accuracy - score.Accuracy) < 1 ? counter : null;
    }

    /// <summary>
    /// How late each note of the map was hit in the score's replay: -1 for a miss, NaN after the last judged note.
    /// Null without a usable replay. Only reads what the score needs; <see cref="Replay"/> also sets up playback.
    /// </summary>
    private static float[] readReplay(Leaderboard.Score score)
    {
        string path = $"{Constants.USER_FOLDER}/replays/{score.AttemptID}.phxr";

        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            byte[] bytes = File.ReadAllBytes(path);

            // A replay the game never finished writing has no hash
            if (bytes.Length < 32 || !SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32)).AsSpan().SequenceEqual(bytes.AsSpan(bytes.Length - 32)))
            {
                return null;
            }

            FileParser file = new(bytes);

            if (file.GetString(4) != "phxr")
            {
                return null;
            }

            int version = file.GetUInt8();

            if (version is not (1 or 2))
            {
                return null;
            }

            file.Skip(5 * 8 + 2 + 4 * 8 + 1); // settings and status
            file.Skip((int)file.GetUInt32()); // modifiers
            file.Skip((int)file.GetUInt32()); // map

            ulong notes = file.GetUInt64();
            file.Skip((int)file.GetUInt32()); // player
            file.Skip(checked((int)file.GetUInt64() * 12)); // cursor positions

            ulong first = file.GetUInt64();
            ulong count = file.GetUInt64();

            if (first != 0 || count > notes || notes > int.MaxValue)
            {
                return null;
            }

            byte[] stored = file.Get((int)count);
            float scale = version == 1 ? 4 : Scoring.REPLAY_TIMING_SCALE;
            float[] timings = new float[notes];
            Array.Fill(timings, float.NaN);

            for (int i = 0; i < stored.Length; i++)
            {
                timings[i] = stored[i] == 255 ? -1 : stored[i] / scale;
            }

            return timings;
        }
        catch (Exception exception)
        {
            Logger.Error(exception);
            return null;
        }
    }

    /// <summary>
    /// Estimates a score from <see cref="Leaderboard.Score.OldValue"/> and the accuracy: finds plays that would have given
    /// both, and averages what they are worth now
    /// </summary>
    public static (ulong value, string grade) Estimate(Leaderboard.Score score, int notes, int[] noteTimes)
    {
        int judged = judgedNotes(score, notes, noteTimes);

        if (judged == 0)
        {
            return (0, "F");
        }

        // The saved accuracy was rounded down, so only a play without misses has 100
        int hits = Math.Clamp((int)Math.Ceiling(judged * score.Accuracy / 100 - 0.001), 0, score.Accuracy >= 100 ? judged : judged - 1);
        int misses = judged - hits;
        int layouts = misses == 0 ? 1 : estimate_layouts;
        double value = 0;

        for (int layout = 0; layout < layouts; layout++)
        {
            value += estimate(score, notes, judged, misses, layout) / layouts;
        }

        return ((ulong)Math.Round(value), score.Qualifies ? Scoring.Grade((double)hits / judged, value / Scoring.MAX_SCORE, misses > 0) : "F");
    }

    private static double estimate(Leaderboard.Score score, int notes, int judged, int misses, int layout)
    {
        double bonus = (score.Time < modifiers_counted_since ? 1 : modifierBonus(score)) * Scoring.SpeedBonus(score.Speed);
        int groups = (int)Math.Ceiling(misses * groups_per_miss);

        // The more groups, the more the misses cost. Use fewer if the old score was too high for this many.
        if (oldScore(placeMisses(judged, misses, groups, layout), notes, bonus) < score.OldValue)
        {
            int low = 0;

            while (groups - low > 1)
            {
                int middle = (low + groups) / 2;

                if (oldScore(placeMisses(judged, misses, middle, layout), notes, bonus) < score.OldValue)
                {
                    groups = middle;
                }
                else
                {
                    low = middle;
                }
            }

            groups = low;
        }

        bool[] missed = placeMisses(judged, misses, groups, layout);

        // What is still missing from the old score was lost to late hits
        double possible = oldScore(missed, notes, bonus);
        double oldTiming = possible > 0 ? Math.Min(1, score.OldValue / possible) : 1;
        double timing = Math.Max(Scoring.Factor(HitTiming.Bad), 1 - (1 - oldTiming) * timing_loss_change);
        ScoreCounter counter = counterFor(score, notes);

        foreach (bool miss in missed)
        {
            if (miss)
            {
                counter.Miss();
            }
            else
            {
                counter.Hit(timing);
            }
        }

        return counter.ExactScore;
    }

    private static int judgedNotes(Leaderboard.Score score, int notes, int[] noteTimes)
    {
        if (score.Qualifies || score.Progress >= score.MapLength)
        {
            return notes;
        }

        return noteTimes?.Length == notes
            ? noteTimes.Count(time => time <= score.Progress)
            : (int)Math.Clamp(notes * score.Progress / Math.Max(1, score.MapLength), 0, notes);
    }

    /// <summary>
    /// Which notes are missed when the misses come in this many groups at random places, 0 for all of them at the end
    /// </summary>
    private static bool[] placeMisses(int judged, int misses, int groups, int seed)
    {
        bool[] missed = new bool[judged];

        if (groups == 0)
        {
            Array.Fill(missed, true, judged - misses, misses);
            return missed;
        }

        // The same seed gives the same places, so a score always converts to the same value
        Random random = new(seed);
        int[] hitsBefore = new int[groups];

        for (int group = 0; group < groups; group++)
        {
            hitsBefore[group] = random.Next(judged - misses + 1);
        }

        Array.Sort(hitsBefore);
        int placed = 0;

        for (int group = 0; group < groups; group++)
        {
            int size = misses / groups + (group < misses % groups ? 1 : 0);
            Array.Fill(missed, true, hitsBefore[group] + placed, size);
            placed += size;
        }

        return missed;
    }

    /// <summary>
    /// The first scoring, for hits without any timing loss
    /// </summary>
    private static double oldScore(bool[] missed, int notes, double bonus)
    {
        uint increment = Scoring.MultiplierIncrement(notes);
        uint multiplier = 1;
        uint progress = 0;
        ulong score = 0;

        foreach (bool miss in missed)
        {
            if (miss)
            {
                multiplier = Math.Max(1, multiplier - 1);
                progress = 0;
                continue;
            }

            score += (ulong)(100 * multiplier * bonus);

            if (++progress == increment && multiplier < old_max_multiplier)
            {
                multiplier++;
                progress = 0;
            }
        }

        return score;
    }
}

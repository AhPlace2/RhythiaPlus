using System;
using System.IO;
using System.Security.Cryptography;
using Godot;
using Godot.Collections;
using SQLite;

#nullable enable

public class Stats
{
    private const string id = "_STATS";

    public static Stats Instance { get; private set; } = new();

    public static void Initialize()
    {
        DatabaseService.Connection.CreateTable<Stats>();
        SQLiteConnection connection = DatabaseService.Connection;

        Stats? result = connection.Find<Stats>(id);

        if (result == null)
        {
            result = new() { ScoringVersion = Scoring.VERSION };
            connection.Insert(result);
        }

        Instance = result;
    }

    [PrimaryKey]
    public string Id { get; set; } = id;

    public ulong GamePlaytime { get; set; }
    public ulong TotalPlaytime { get; set; }
    public ulong GamesOpened { get; set; }
    public ulong TotalDistance { get; set; }
    public ulong NotesHit { get; set; }
    public ulong NotesMissed { get; set; }
    public ulong HighestCombo { get; set; }
    public ulong Attempts { get; set; }
    public ulong Passes { get; set; }
    public ulong FullCombos { get; set; }
    public ulong HighestScore { get; set; }
    public ulong TotalScore { get; set; }
    public ulong RageQuits { get; set; }
    public double AverageAccuracy { get; set; }

    /// <summary>
    /// The <see cref="Scoring.VERSION"/> of <see cref="HighestScore"/> and <see cref="TotalScore"/>, 0 from before it was saved
    /// </summary>
    public int ScoringVersion { get; set; }

    // Scores from this run of the game, which are never in older scoring
    private ulong newHighest;
    private ulong newTotal;

    public event Action<Stats>? StatsUpdated;

    /// <summary>
    /// Forces a sync for stats
    /// </summary>
    public void ForceUpdate() => StatsUpdated?.Invoke(this);

    /// <summary>
    /// Counts the score of a pass
    /// </summary>
    public void AddScore(ulong score)
    {
        TotalScore += score;
        HighestScore = Math.Max(HighestScore, score);
        newTotal += score;
        newHighest = Math.Max(newHighest, score);
    }

    /// <summary>
    /// Brings <see cref="HighestScore"/> and <see cref="TotalScore"/> to the current scoring
    /// </summary>
    /// <param name="highest">The highest saved score after conversion, 0 if there is none</param>
    /// <param name="ratio">How much the saved scores changed on average</param>
    public void ConvertScores(ulong highest, double ratio)
    {
        // Without a saved score to go by, the old highest can at least not stay out of reach
        ulong converted = highest > 0 ? highest : Math.Min(HighestScore, (ulong)Scoring.MAX_SCORE);

        HighestScore = Math.Max(converted, newHighest);
        TotalScore = (ulong)Math.Round((TotalScore - newTotal) * ratio) + newTotal;
        ScoringVersion = Scoring.VERSION;
        ForceUpdate();
    }

    // Playtime is counted up to here
    private static ulong countedUntil = Constants.STARTED;

    public static void Save()
    {
        ulong seconds = (Time.GetTicksUsec() - countedUntil) / 1000000;
        countedUntil += seconds * 1000000;
        Instance.TotalPlaytime += seconds;

        SQLiteConnection connection = DatabaseService.Connection;
        connection.InsertOrReplace(Instance);
        Logger.Log("Saved stats");
    }
}

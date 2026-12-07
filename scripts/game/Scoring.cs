using System;
using Godot;

/// <summary>
/// How well a hit was timed
/// </summary>
public enum HitTiming
{
    Perfect,
    Great,
    Okay,
    Bad,
}

/// <summary>
/// The score rules. A full combo of perfect hits is worth <see cref="MAX_SCORE"/> on every map, times the bonus of the
/// modifiers and speed. The game, its popups, replays, the HUD preview and <see cref="ScoreConverter"/> all count with
/// <see cref="ScoreCounter"/>, so they can't disagree.
/// </summary>
public static class Scoring
{
    /// <summary>
    /// Saved with every score. 1 was 100 points per note times a multiplier of up to 8, so long maps gave higher scores.
    /// </summary>
    public const int VERSION = 2;

    public const double MAX_SCORE = 1_000_000;
    public const uint MAX_MULTIPLIER = 6;

    /// <summary>
    /// Replays store how late a hit was as a byte over the 55 ms hit window; 255 is a miss
    /// </summary>
    public const float REPLAY_TIMING_SCALE = 254f / 55f;

    // The latest byte that still counts as each timing: about 32, 42.5 and 53 ms
    private const byte perfect_limit = 148;
    private const byte great_limit = 196;
    private const byte okay_limit = 244;

    /// <summary>
    /// The latest a hit can be for this timing, in milliseconds
    /// </summary>
    public static float Limit(HitTiming timing) =>
        timing switch
        {
            HitTiming.Perfect => (perfect_limit + 1) / REPLAY_TIMING_SCALE,
            HitTiming.Great => (great_limit + 1) / REPLAY_TIMING_SCALE,
            HitTiming.Okay => (okay_limit + 1) / REPLAY_TIMING_SCALE,
            _ => (float)Constants.HIT_WINDOW,
        };

    public static Color TimingColor(HitTiming timing) =>
        timing switch
        {
            HitTiming.Perfect => Colors.White,
            HitTiming.Great => new(0x7be37bff),
            HitTiming.Okay => new(0xffd166ff),
            _ => new(0xff8c42ff),
        };

    /// <summary>
    /// How late a hit was as replays store it. Hits are judged by this value, so a replay always scores like the game it recorded.
    /// </summary>
    public static byte ReplayTiming(float lateness) =>
        // The small extra keeps a value that was read from a replay from dropping to the next lower byte
        (byte)Math.Clamp(lateness * REPLAY_TIMING_SCALE + 0.01f, 0, 254);

    public static HitTiming Judge(float lateness) =>
        ReplayTiming(lateness) switch
        {
            <= perfect_limit => HitTiming.Perfect,
            <= great_limit => HitTiming.Great,
            <= okay_limit => HitTiming.Okay,
            _ => HitTiming.Bad,
        };

    /// <summary>
    /// The part of a note's points a hit with this timing gets
    /// </summary>
    public static double Factor(HitTiming timing) =>
        timing switch
        {
            HitTiming.Perfect => 1,
            HitTiming.Great => 0.8,
            HitTiming.Okay => 0.7,
            _ => 0.6,
        };

    /// <summary>
    /// The score bonus for playing faster, below 1 for playing slower
    /// </summary>
    public static double SpeedBonus(double speed) => (speed - 1) / 2.5 + 1;

    /// <summary>
    /// Hits in a row needed for the next multiplier
    /// </summary>
    public static uint MultiplierIncrement(int mapNotes) => (uint)Math.Max(2, mapNotes / 200);

    /// <summary>
    /// The multipliers of a full combo of this many notes added up
    /// </summary>
    public static double ComboWeight(long notes, uint increment)
    {
        double weight = 0;

        for (uint multiplier = 1; multiplier < MAX_MULTIPLIER && notes > 0; multiplier++)
        {
            long step = Math.Min(notes, increment);
            weight += step * multiplier;
            notes -= step;
        }

        return weight + notes * (double)MAX_MULTIPLIER;
    }

    /// <summary>
    /// The grade for a share of notes hit and a share of the score, both from 0 to 1
    /// </summary>
    public static string Grade(double accuracy, double scoreShare, bool missed)
    {
        // Sums of fractions can end up a hair below a limit they reach exactly
        string grade = (accuracy * Math.Clamp(scoreShare, 0, 1) + 1e-9) switch
        {
            >= 0.95 => "S",
            >= 0.9 => "A",
            >= 0.8 => "B",
            >= 0.7 => "C",
            >= 0.6 => "D",
            _ => "F",
        };

        return missed || grade == "F" ? grade : grade + "+";
    }
}

/// <summary>
/// Counts one play by the rules in <see cref="Scoring"/>
/// </summary>
public class ScoreCounter
{
    private readonly int notes;
    private readonly double unitScore;
    private readonly int[] timings = new int[4];

    public uint Hits { get; private set; }
    public uint Misses { get; private set; }
    public uint Combo { get; private set; }
    public uint Multiplier { get; private set; } = 1;
    public uint MultiplierProgress { get; private set; }
    public uint MultiplierIncrement { get; }

    /// <summary>
    /// The score before rounding
    /// </summary>
    public double ExactScore { get; private set; }
    public ulong Score => (ulong)Math.Round(ExactScore);

    public uint Judged => Hits + Misses;

    /// <summary>
    /// Hits out of judged notes in percent, rounded down so only a play without misses shows 100
    /// </summary>
    public double Accuracy => Judged == 0 ? 100 : Hits * 10000UL / Judged / 100.0;

    /// <param name="notes">Notes of the whole play</param>
    /// <param name="multiplierIncrement">Hits in a row needed for the next multiplier</param>
    /// <param name="bonus">The bonus of the modifiers and speed</param>
    public ScoreCounter(int notes, uint multiplierIncrement, double bonus = 1)
    {
        this.notes = Math.Max(1, notes);
        MultiplierIncrement = Math.Max(1, multiplierIncrement);
        unitScore = Scoring.MAX_SCORE * bonus / Scoring.ComboWeight(this.notes, MultiplierIncrement);
    }

    public int Count(HitTiming timing) => timings[(int)timing];

    /// <summary>
    /// Counts a hit and returns its points
    /// </summary>
    public double Hit(HitTiming timing)
    {
        timings[(int)timing]++;

        return Hit(Scoring.Factor(timing));
    }

    /// <summary>
    /// Counts a hit that gets this part of the note's points, for plays whose timing is only known on average
    /// </summary>
    public double Hit(double factor)
    {
        double points = unitScore * Multiplier * factor;

        Hits++;
        Combo++;
        ExactScore += points;

        if (Multiplier < Scoring.MAX_MULTIPLIER && ++MultiplierProgress >= MultiplierIncrement)
        {
            Multiplier++;
            // The ring stays full at the highest multiplier
            MultiplierProgress = Multiplier == Scoring.MAX_MULTIPLIER ? MultiplierIncrement : 0;
        }

        return points;
    }

    /// <summary>
    /// Counts a miss, which halves the multiplier (rounded up)
    /// </summary>
    public void Miss()
    {
        Misses++;
        Combo = 0;
        Multiplier -= Multiplier / 2;
        MultiplierProgress = 0;
    }

    /// <summary>
    /// The grade so far, measured against the best score possible up to now. Once every note is judged it is the final grade.
    /// </summary>
    public string Grade()
    {
        if (Judged == 0)
        {
            return Scoring.Grade(1, 1, false);
        }

        double possible = Scoring.MAX_SCORE * Scoring.ComboWeight(Judged, MultiplierIncrement) / Scoring.ComboWeight(notes, MultiplierIncrement);

        return Scoring.Grade((double)Hits / Judged, ExactScore / possible, Misses > 0);
    }

    public void Reset()
    {
        Hits = 0;
        Misses = 0;
        Combo = 0;
        Multiplier = 1;
        MultiplierProgress = 0;
        ExactScore = 0;
        Array.Clear(timings);
    }
}

using System;
using Godot;

/// <summary>
/// Fails the attempt once it can't end with <see cref="SettingsProfile.PerfectionAccuracy"/> any more
/// </summary>
public class PerfectionModifier : Modifier
{
    public override string Name => "Perfection";

    public override Color Color => new(0xffd24aff);

    public override bool Rankable => true;

    public override Type[] IncompatibleMods => [typeof(NoFailModifier), typeof(SuddenDeathModifier)];

    /// <summary>
    /// Whether the misses so far already cost too much accuracy. Replays end where they were recorded to end, whatever
    /// the setting is now.
    /// </summary>
    public static bool IsLost(Attempt attempt)
    {
        int notes = attempt.Map.Notes.Length - (int)attempt.FirstNote;
        double best = 100.0 * (notes - attempt.Misses) / Math.Max(1, notes);

        return !attempt.IsReplay && best < attempt.Settings.PerfectionAccuracy - 1e-9;
    }
}

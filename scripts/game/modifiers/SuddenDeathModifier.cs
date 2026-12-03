using System;
using Godot;

/// <summary>
/// Fails the attempt on the first miss
/// </summary>
public class SuddenDeathModifier : Modifier
{
    public override string Name => "SuddenDeath";

    public override Color Color => new(0xe0303aff);

    public override bool Rankable => true;

    public override double ScoreMultiplier => 1.05;

    public override Type[] IncompatibleMods => [typeof(NoFailModifier)];
}

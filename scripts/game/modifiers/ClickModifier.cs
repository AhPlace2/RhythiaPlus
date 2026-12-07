using Godot;

/// <summary>
/// Notes have to be clicked, not only touched (see <see cref="Runner.Click"/>)
/// </summary>
public class ClickModifier : Modifier, IMapModifier
{
    public override string Name => "Click";

    public override Color Color => new(0xff9c40ff);

    public override bool Rankable => true;

    public override double ScoreMultiplier => 1.1;

    public void ModifyMap(Map map, Attempt attempt)
    {
        foreach (Note note in map.Notes)
        {
            note.NeedsClick = true;
        }
    }
}

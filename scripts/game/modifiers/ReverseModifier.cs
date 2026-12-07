using Godot;

/// <summary>
/// Plays the map's patterns back to front, on the same rhythm: the first note comes where the last one was
/// </summary>
public class ReverseModifier : Modifier, IMapModifier
{
    public override string Name => "Reverse";

    public override Color Color => new(0x4ad7ffff);

    public override bool Rankable => true;

    public void ModifyMap(Map map, Attempt attempt)
    {
        for (int i = 0, j = map.Notes.Length - 1; i < j; i++, j--)
        {
            (Note first, Note last) = (map.Notes[i], map.Notes[j]);

            (first.X, last.X) = (last.X, first.X);
            (first.Y, last.Y) = (last.Y, first.Y);
        }
    }
}

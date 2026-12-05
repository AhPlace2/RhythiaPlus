using System;
using Godot;

public partial class ImportDialog : FileDialog
{
    public override void _Ready()
    {
        FilesSelected += (paths) =>
        {
            _ = MapLinkImport.ImportFiles(paths);
        };
    }
}

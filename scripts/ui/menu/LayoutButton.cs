using System;
using Godot;

public partial class LayoutButton : Button
{
    public override void _Ready()
    {
        // The layout can also change from the right-click menu
        MapList.Instance.LayoutChanged += layout =>
        {
            SkinProfile skin = SkinManager.Instance.Skin;

            Icon = layout == MapList.ListLayout.List ? skin.LayoutListButtonImage : skin.LayoutGridButtonImage;
            TooltipText = layout switch
            {
                MapList.ListLayout.List => "List",
                MapList.ListLayout.Grid => "Grid",
                _ => "Wide grid",
            };
        };
    }

    public override void _Pressed()
    {
        MapList.Instance.UpdateLayout(
            MapList.Instance.Layout switch
            {
                MapList.ListLayout.List => MapList.ListLayout.Grid,
                MapList.ListLayout.Grid => MapList.ListLayout.WideGrid,
                _ => MapList.ListLayout.List,
            }
        );
    }
}

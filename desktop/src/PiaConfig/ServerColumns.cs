using System.Windows;
using System.Windows.Controls;

namespace PiaConfig;

/// <summary>
/// Single source of truth for the server list column widths. The flat header and both server row
/// templates apply these same definitions so headers stay exactly above their columns; tree rows add
/// the fixed IP column before the shared latency, speed and actions columns.
/// </summary>
public static class ServerColumns
{
    public const double Gap = 5;
    public const double IpContentWidth = 96;
    public const double LatencyContentWidth = 66;
    public const double SpeedContentWidth = 60;
    public const double ActionsContentWidth = 96;
    public const double IpWidth = IpContentWidth + Gap;
    public const double LatencyWidth = LatencyContentWidth + Gap;
    public const double SpeedWidth = SpeedContentWidth + Gap;
    public const double ActionsWidth = ActionsContentWidth + Gap;

    public static readonly GridLength Name = new(1, GridUnitType.Star);
    public static readonly GridLength Ip = new(IpWidth, GridUnitType.Pixel);
    public static readonly GridLength Latency = new(LatencyWidth, GridUnitType.Pixel);
    public static readonly GridLength Speed = new(SpeedWidth, GridUnitType.Pixel);
    public static readonly GridLength Actions = new(ActionsWidth, GridUnitType.Pixel);

    public static void Apply(Grid? grid)
    {
        if (grid is null || grid.ColumnDefinitions.Count < 4) return;
        ApplyWidth(grid.ColumnDefinitions[0], Name);
        ApplyWidth(grid.ColumnDefinitions[1], Latency);
        ApplyWidth(grid.ColumnDefinitions[2], Speed);
        ApplyWidth(grid.ColumnDefinitions[3], Actions);
    }

    private static void ApplyWidth(ColumnDefinition definition, GridLength width)
    {
        if (definition.Width.GridUnitType == width.GridUnitType && Math.Abs(definition.Width.Value - width.Value) < 0.0001)
        {
            return;
        }
        definition.Width = width;
    }
}

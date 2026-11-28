using System;
using Server.Mobiles;

namespace Server.Engines.BritanniaQuests;

public static class QuestCompassHelper
{
    public static string GetBearing(Point3D from, Point3D to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;

        if (dx == 0 && dy == 0)
        {
            return "HERE";
        }

        var angle = Math.Atan2(dy, dx) * (180.0 / Math.PI);
        if (angle < 0)
        {
            angle += 360.0;
        }

        return angle switch
        {
            >= 337.5 or < 22.5  => "E",
            >= 22.5 and < 67.5  => "SE",
            >= 67.5 and < 112.5 => "S",
            >= 112.5 and < 157.5 => "SW",
            >= 157.5 and < 202.5 => "W",
            >= 202.5 and < 247.5 => "NW",
            >= 247.5 and < 292.5 => "N",
            _                    => "NE"
        };
    }

    public static int GetDistanceTiles(Point3D from, Point3D to)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        return (int)Math.Round(Math.Sqrt(dx * (double)dx + dy * (double)dy));
    }

    public static string FormatDetailedCompass(PlayerMobile pm, QuestWaypoint waypoint)
    {
        if (pm == null)
        {
            return waypoint.Label ?? string.Empty;
        }

        var regionLabel = !string.IsNullOrWhiteSpace(waypoint.RegionName)
            ? waypoint.RegionName
            : waypoint.Label;
        var mapName = waypoint.Map?.Name ?? "Britannia";

        if (waypoint.Map != null && pm.Map != waypoint.Map)
        {
            return $"Cross-facet: {regionLabel} ({mapName}) [{waypoint.Location.X}, {waypoint.Location.Y}]";
        }

        var dist = GetDistanceTiles(pm.Location, waypoint.Location);
        var bearing = GetBearing(pm.Location, waypoint.Location);
        return $"{dist} tiles {bearing} - {regionLabel} ({mapName}) [{waypoint.Location.X}, {waypoint.Location.Y}]";
    }

    public static string FormatCompactCompass(PlayerMobile pm, QuestWaypoint waypoint)
    {
        if (pm == null)
        {
            return string.Empty;
        }

        if (waypoint.Map != null && pm.Map != waypoint.Map)
        {
            return $"Facet: {waypoint.Map.Name}";
        }

        var dist = GetDistanceTiles(pm.Location, waypoint.Location);
        var bearing = GetBearing(pm.Location, waypoint.Location);
        return $"{dist}t {bearing}";
    }
}

public sealed class BritanniaQuestArrow : QuestArrow
{
    public BritanniaQuestArrow(PlayerMobile m, int x, int y) : base(m, m, x, y)
    {
    }

    public override void OnClick(bool rightClick)
    {
        if (rightClick)
        {
            Stop();
            Mobile.SendMessage(0x59, "Quest arrow cleared.");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace DisPreset.Windows;

internal static class LayoutPlacement
{
    internal static void CloseGaps(DisplayMode[] modes, List<DisplayInfo> displays)
    {
        var sources = displays.Select(d => d.Path.SourceMode).Distinct().ToArray();
        var bounds = sources.ToDictionary(i => i, i =>
            new Rectangle(modes[i].X, modes[i].Y, modes[i].Width, modes[i].Height));
        var primary = sources.OrderByDescending(i => bounds[i].Location == Point.Empty).First();

        var groups = ConnectedGroups(sources, bounds);
        var placed = groups.First(group => group.Contains(primary));
        groups.Remove(placed);
        while (groups.Count > 0)
        {
            var move = (from cluster in groups
                        from anchor in placed
                        from member in cluster
                        from offset in TouchingOffsets(bounds[anchor], bounds[member])
                        orderby (long)offset.X * offset.X + (long)offset.Y * offset.Y
                        select (Group: cluster, Offset: offset))
                .First(candidate => Fits(candidate.Group, candidate.Offset, placed, bounds));

            foreach (var index in move.Group)
            {
                var rect = bounds[index];
                rect.Offset(move.Offset);
                bounds[index] = rect;
            }

            placed.AddRange(move.Group);
            groups.Remove(move.Group);
        }

        var origin = bounds[primary].Location;
        foreach (var index in sources)
        {
            modes[index].X = bounds[index].X - origin.X;
            modes[index].Y = bounds[index].Y - origin.Y;
        }
    }

    // 辺が接している画面を一緒に移動し、複製先も同じ座標に保つ。
    private static List<List<int>> ConnectedGroups(int[] sources, Dictionary<int, Rectangle> bounds)
    {
        var groups = new List<List<int>>();
        foreach (var index in sources)
        {
            var group = new List<int> { index };
            var neighbors = groups.FindAll(g => g.Exists(i => Touches(bounds[i], bounds[index])));
            foreach (var neighbor in neighbors)
            {
                group.AddRange(neighbor);
                groups.Remove(neighbor);
            }

            groups.Add(group);
        }

        return groups;
    }

    private static bool Touches(Rectangle a, Rectangle b)
    {
        var shared = Rectangle.Intersect(a, b);
        return shared.Width > 0 || shared.Height > 0;
    }

    private static bool Fits(List<int> group, Point offset, List<int> placed, Dictionary<int, Rectangle> bounds)
    {
        foreach (var index in group)
        {
            var rect = bounds[index];
            rect.Offset(offset);
            if (placed.Exists(i => bounds[i].IntersectsWith(rect)))
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<Point> TouchingOffsets(Rectangle anchor, Rectangle moving)
    {
        // 共通の辺が確保できる軸はそのまま、斜めに離れた画面は端を揃える。
        var dx = Align(anchor.Left, anchor.Right, moving.Left, moving.Right);
        var dy = Align(anchor.Top, anchor.Bottom, moving.Top, moving.Bottom);
        yield return new Point(anchor.Right - moving.Left, dy);
        yield return new Point(anchor.Left - moving.Right, dy);
        yield return new Point(dx, anchor.Bottom - moving.Top);
        yield return new Point(dx, anchor.Top - moving.Bottom);
    }

    private static int Align(int start, int end, int otherStart, int otherEnd)
    {
        if (otherEnd <= start)
        {
            return start - otherStart;
        }

        return otherStart >= end ? end - otherEnd : 0;
    }
}

namespace ROROROblox.Core.WindowGrid;

/// <summary>How "Arrange windows" lays the Roblox windows out.</summary>
public enum GridMode
{
    SideBySide,
    Grid,
    MainPlusSmall,
}

/// <summary>A window position in physical screen pixels.</summary>
public readonly record struct GridRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

/// <summary>
/// Works out where windows go. Pure arithmetic: it never touches a window.
/// <para>
/// Roblox refuses to shrink below its own minimum size. When the windows do not fit, they keep that
/// size and overlap, each far enough from the last that its title stays readable.
/// </para>
/// </summary>
public static class GridLayout
{
    /// <summary>Least horizontal gap between overlapping windows: enough to read a title.</summary>
    public const int MinStepX = 160;

    /// <summary>Least vertical gap between overlapping windows: one title bar.</summary>
    public const int MinStepY = 40;

    /// <summary>Positions for <paramref name="count"/> windows. Index 0 is the main window.</summary>
    public static IReadOnlyList<GridRect> Arrange(GridMode mode, int count, GridRect area, int minWidth, int minHeight)
    {
        if (count <= 0 || area.Width <= 0 || area.Height <= 0)
        {
            return [];
        }

        minWidth = Math.Clamp(minWidth, 1, area.Width);
        minHeight = Math.Clamp(minHeight, 1, area.Height);

        if (count == 1)
        {
            return [area];
        }

        return mode switch
        {
            GridMode.SideBySide => Cells(count, count, area, minWidth, minHeight),
            GridMode.Grid => Cells(count, (int)Math.Ceiling(Math.Sqrt(count)), area, minWidth, minHeight),
            GridMode.MainPlusSmall => MainPlusSmall(count, area, minWidth, minHeight),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown grid mode."),
        } ?? Cascade(count, area, minWidth, minHeight);
    }

    private static List<GridRect>? Cells(int count, int columns, GridRect area, int minWidth, int minHeight)
    {
        var rows = (count + columns - 1) / columns;
        if (!TrySpread(rows, area.Y, area.Height, minHeight, MinStepY, out var ys))
        {
            return null;
        }

        var result = new List<GridRect>(count);
        for (var row = 0; row < rows; row++)
        {
            // The last row may hold fewer windows; they share its whole width.
            var inRow = Math.Min(columns, count - (row * columns));
            if (!TrySpread(inRow, area.X, area.Width, minWidth, MinStepX, out var xs))
            {
                return null;
            }

            foreach (var (x, width) in xs)
            {
                result.Add(new GridRect(x, ys[row].Start, width, ys[row].Size));
            }
        }

        return result;
    }

    private static List<GridRect>? MainPlusSmall(int count, GridRect area, int minWidth, int minHeight)
    {
        var smallWidth = Math.Max(area.Width / 3, minWidth);
        var mainWidth = Math.Max(area.Width - smallWidth, minWidth);
        if (area.Width - smallWidth < MinStepX
            || !TrySpread(count - 1, area.Y, area.Height, minHeight, MinStepY, out var ys))
        {
            return null;
        }

        var result = new List<GridRect>(count) { new(area.X, area.Y, mainWidth, area.Height) };
        result.AddRange(ys.Select(y => new GridRect(area.Right - smallWidth, y.Start, smallWidth, y.Size)));
        return result;
    }

    /// <summary>
    /// Splits a length into <paramref name="count"/> parts with no gaps, or, when the minimum does not
    /// fit, spaces minimum-size parts evenly. False when even overlapping would hide a title.
    /// </summary>
    private static bool TrySpread(int count, int start, int length, int min, int minStep, out List<(int Start, int Size)> parts)
    {
        parts = new List<(int, int)>(count);
        if (length / count >= min)
        {
            for (var i = 0; i < count; i++)
            {
                var from = (int)((long)length * i / count);
                var to = (int)((long)length * (i + 1) / count);
                parts.Add((start + from, to - from));
            }

            return true;
        }

        var room = length - min;
        if (room / (count - 1) < minStep)
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            parts.Add((start + (int)((long)room * i / (count - 1)), min));
        }

        return true;
    }

    /// <summary>Last resort: a diagonal stack. Every title bar starts on screen, though a lower edge may not.</summary>
    private static List<GridRect> Cascade(int count, GridRect area, int minWidth, int minHeight)
    {
        var stepX = Math.Min(MinStepY, Math.Max(0, area.Width - MinStepX) / (count - 1));
        var stepY = Math.Min(MinStepY, Math.Max(0, area.Height - MinStepY) / (count - 1));
        return Enumerable.Range(0, count)
            .Select(i => new GridRect(area.X + (i * stepX), area.Y + (i * stepY), minWidth, minHeight))
            .ToList();
    }
}

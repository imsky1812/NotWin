namespace NotWin.Core.Launcher;

public enum HomeMove { Left, Right, Up, Down }

/// <summary>The arrow keys on Start: the pinned apps in rows, and under them the recent files in wider ones. Both count as one list, pins first.</summary>
public static class HomeGrid
{
    public static int Move(int at, HomeMove move, int pins, int pinColumns, int recents, int recentColumns)
    {
        var all = pins + recents;
        if (all == 0) return -1;
        if (at < 0) return 0;
        at = Math.Min(at, all - 1);
        if (move is HomeMove.Left or HomeMove.Right) return Math.Clamp(at + (move == HomeMove.Left ? -1 : 1), 0, all - 1);

        var low = at >= pins;
        var (start, count, columns) = low ? (pins, recents, recentColumns) : (0, pins, pinColumns);
        var (row, column) = ((at - start) / columns, (at - start) % columns);
        var last = (count - 1) / columns;
        if (move == HomeMove.Down)
        {
            if (row < last) return start + Math.Min(at - start + columns, count - 1);
            return low || recents == 0 ? at : pins + Math.Min(column * recentColumns / pinColumns, recents - 1);
        }
        if (row > 0) return at - columns;
        if (!low || pins == 0) return at;
        var foot = (pins - 1) / pinColumns * pinColumns;
        return Math.Min(foot + column * pinColumns / recentColumns, pins - 1);
    }
}

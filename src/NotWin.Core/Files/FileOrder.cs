namespace NotWin.Core.Files;

public enum FileSort { Name, Date, Type, Size }

/// <summary>Sorting and grouping. Folders always come first.</summary>
public static class FileOrder
{
    public static List<FileEntry> Sort(IEnumerable<FileEntry> entries, FileSort by, bool descending)
    {
        var list = entries.ToList();
        list.Sort((a, b) =>
        {
            if (a.IsFolder != b.IsFolder) return a.IsFolder ? -1 : 1;
            var c = by switch
            {
                FileSort.Date => a.Modified.CompareTo(b.Modified),
                FileSort.Size when !a.IsFolder => a.Size.CompareTo(b.Size),
                FileSort.Type when !a.IsFolder => string.Compare(a.Type, b.Type, StringComparison.OrdinalIgnoreCase),
                _ => 0,
            };
            if (c == 0)
            {
                c = Natural(a.Name, b.Name);
                if (by != FileSort.Name) return c; // the name settles a tie, always A to Z
            }
            return descending ? -c : c;
        });
        return list;
    }

    /// <summary>As Explorer: digits compare as numbers, so "2" comes before "10". Ignores case.</summary>
    public static int Natural(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                var x = a.AsSpan(si, i - si).TrimStart('0');
                var y = b.AsSpan(sj, j - sj).TrimStart('0');
                if (x.Length != y.Length) return x.Length - y.Length;
                var d = x.SequenceCompareTo(y);
                if (d != 0) return d;
                continue;
            }
            var c = string.Compare(a, i, b, j, 1, StringComparison.CurrentCultureIgnoreCase);
            if (c != 0) return c;
            i++; j++;
        }
        var rest = (a.Length - i) - (b.Length - j);
        return rest != 0 ? rest : string.CompareOrdinal(a, b);
    }

    /// <summary>The heading a file sits under when sorted by date.</summary>
    public static string Group(DateTime t, DateTime now)
    {
        var days = (now.Date - t.Date).Days;
        if (days < 0) return "Later";
        if (days == 0) return "Today";
        if (days == 1) return "Yesterday";
        if (days < 7) return "Earlier this week";
        if (t.Year == now.Year && t.Month == now.Month) return "Earlier this month";
        var last = now.AddMonths(-1);
        if (t.Year == last.Year && t.Month == last.Month) return "Last month";
        return t.Year == now.Year ? "Earlier this year" : t.Year < 1980 ? "No date" : t.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

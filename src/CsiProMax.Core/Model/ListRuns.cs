namespace CsiProMax.Model;

/// <summary>
/// Where two versions of one list differ, in order: each run takes <see cref="Gone"/> items out at <see cref="WasAt"/> of the
/// older one and puts <see cref="Put"/> items in at <see cref="NowAt"/> of the newer one. The undo steps (ModelHistory) and what the view is sent
/// after an edit (LiveView) are made of these.
/// </summary>
public readonly record struct ListRun(int WasAt, int Gone, int NowAt, int Put);

public static class ListRuns
{
    /// <summary>What differs, in order. Items taken out or put in are found by looking a little ahead for where the lists agree again.</summary>
    public static List<ListRun> Of<T>(IReadOnlyList<T> was, IReadOnlyList<T> now, Func<T, T, bool> same)
    {
        var runs = new List<ListRun>();
        if (ReferenceEquals(was, now)) return runs;
        int i = 0, j = 0, endI = was.Count, endJ = now.Count;
        while (i < endI && j < endJ && same(was[i], now[j])) { i++; j++; }
        while (endI > i && endJ > j && same(was[endI - 1], now[endJ - 1])) { endI--; endJ--; }
        long looks = 4_000_000; // then the rest is one run
        while (i < endI || j < endJ)
        {
            if (i < endI && j < endJ && same(was[i], now[j])) { i++; j++; continue; }
            int stepI = -1, stepJ = -1, leftI = endI - i, leftJ = endJ - j;
            if (leftI == 0 || leftJ == 0) (stepI, stepJ) = (leftI, leftJ);
            else if (leftI == leftJ) (stepI, stepJ) = (1, 1);
            else
            {
                var most = Math.Abs(leftI - leftJ);
                for (var k = 1; k <= most && looks > 0; k++, looks--)
                    if (leftI > leftJ ? k < leftI && same(was[i + k], now[j]) : k < leftJ && same(was[i], now[j + k])) { (stepI, stepJ) = leftI > leftJ ? (k, 0) : (0, k); break; }
                if (stepI < 0) (stepI, stepJ) = looks <= 0 ? (leftI, leftJ) : (1, 1);
            }
            if (runs.Count > 0 && runs[^1] is var last && last.WasAt + last.Gone == i && last.NowAt + last.Put == j)
                runs[^1] = new(last.WasAt, last.Gone + stepI, last.NowAt, last.Put + stepJ);
            else runs.Add(new(i, stepI, j, stepJ));
            i += stepI; j += stepJ;
        }
        return runs;
    }
}

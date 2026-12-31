namespace CsiProMax.Model;

/// <summary>
/// Finds an item of one of the model's lists by its name without going through the whole list each time. On a tower of
/// 51,240 frames a form that asked for each picked frame in turn went through the list 51,240 times (9 to 15 s for one
/// section put on every frame, 2026-12-31). It looks at the list itself and never trusts what it remembers: an item found is
/// checked to still have that name, and one not found is looked for the long way before it is said not to be there. So the
/// lists may be changed by anyone, in any way, without telling it.
/// </summary>
internal sealed class NameIndex<T>(Func<T, string> name, Func<T, string>? story = null) where T : class
{
    private readonly Dictionary<(string, string), int> _at = [];
    private List<T>? _list;
    private int _count, _slow;

    public T? Find(List<T> list, string wanted, string on = "")
    {
        if (list.Count < 32) return Slow(list, wanted, on);
        lock (_at)
        {
            // Renamed or moved items are found the long way; after sixteen of those the names are learnt again. Not at the
            // first: a loop that deletes and looks in turn would learn the whole list again for every item it deletes.
            if (!ReferenceEquals(_list, list) || _slow >= 16) { _at.Clear(); _count = 0; _list = list; _slow = 0; }
            if (list.Count < _count) _count = list.Count;
            for (; _count < list.Count; _count++) _at.TryAdd(Key(list[_count]), _count);
            if (_at.TryGetValue((wanted, on), out var i) && i < list.Count && Key(list[i]) == (wanted, on)) return list[i];
            var found = Slow(list, wanted, on);
            if (found is not null) _slow++;
            return found;
        }
    }

    private (string, string) Key(T x) => (name(x), story is null ? "" : story(x));
    private T? Slow(List<T> list, string wanted, string on) => list.Find(x => name(x) == wanted && (story is null || story(x) == on));
}

using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CsiProMax.Model;

/// <summary>
/// Compares and copies the parts of a model in memory, for the undo steps (<see cref="ModelHistory"/>). A whole copy as text
/// (<see cref="ModelFile.ToJson(StructuralModel)"/>) takes 0.3 to 0.5 s and 68 MB on a tower of 51,240 frames, and there was one
/// for every edit and every step kept (Ahmed 2026-12-31: undo at once). The work is made from the classes' own fields, so
/// a field added to the model later is compared and copied too; a kind of field it does not know stops the tests.
/// </summary>
internal static class Part<T>
{
    /// <summary>True when the two say the same, all the way down.</summary>
    public static readonly Func<T, T, bool> Same;
    /// <summary>A copy that shares nothing that can change with the first. What is the same in the second (a copy kept
    /// already, which nobody changes) is taken from there instead of being copied again.</summary>
    public static readonly Func<T, T?, T> Copy;

    static Part() => (Same, Copy) = ((Func<T, T, bool>, Func<T, T?, T>))PartMaker.Make(typeof(T));
}

internal static class PartMaker
{
    private static readonly MethodInfo[] Own = typeof(PartMaker).GetMethods(BindingFlags.NonPublic | BindingFlags.Static);
    private static object Call(string name, params Type[] types) => Own.Single(m => m.Name == name).MakeGenericMethod(types).Invoke(null, null)!;

    /// <summary>A value that never changes once made: kept as it is.</summary>
    internal static bool Fixed(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime) || t == typeof(Guid) || t == typeof(Type)
        || Nullable.GetUnderlyingType(t) is { } n && Fixed(n);

    public static object Make(Type t)
    {
        if (t == typeof(double)) return ((Func<double, double, bool>)((a, b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b)), (Func<double, double, double>)((a, _) => a));
        if (t == typeof(string)) return ((Func<string?, string?, bool>)((a, b) => (object?)a == b || string.Equals(a, b)), (Func<string?, string?, string?>)((a, _) => a));
        if (Fixed(t)) return Call(nameof(FixedPart), t);
        if (typeof(JsonNode).IsAssignableFrom(t)) return Call(nameof(NodePart), t);
        if (t.IsArray && t.GetArrayRank() == 1) return Call(nameof(ArrayPart), t.GetElementType()!);
        if (t.IsGenericType)
        {
            var g = t.GetGenericTypeDefinition(); var a = t.GetGenericArguments();
            if (g == typeof(List<>)) return Call(nameof(ListPart), a);
            if (g == typeof(Dictionary<,>)) return Call(nameof(MapPart), a);
            if (g == typeof(HashSet<>)) return Call(nameof(SetPart), a);
        }
        if (typeof(Delegate).IsAssignableFrom(t) || t.IsInterface || t.IsAbstract || t.Namespace?.StartsWith("System", StringComparison.Ordinal) == true && !t.FullName!.StartsWith("System.ValueTuple", StringComparison.Ordinal))
            throw new NotSupportedException($"The undo steps do not know a field of type {t} (ModelParts.cs).");
        return Call(nameof(ObjectPart), t);
    }

    private static object FixedPart<T>() => ((Func<T, T, bool>)EqualityComparer<T>.Default.Equals!, (Func<T, T?, T>)((a, _) => a));

    private static object NodePart<T>() where T : JsonNode => ((Func<T?, T?, bool>)((a, b) => JsonNode.DeepEquals(a, b)), (Func<T?, T?, T?>)((a, _) => (T?)a?.DeepClone()));

    private static object ArrayPart<E>()
    {
        bool Same(E[]? a, E[]? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a is null || b is null || a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++) if (!Part<E>.Same(a[i], b[i])) return false;
            return true;
        }
        return ((Func<E[]?, E[]?, bool>)Same, (Func<E[]?, E[]?, E[]?>)((a, like) => a is null ? null : Same(a, like) ? like : Array.ConvertAll(a, x => Part<E>.Copy(x, default))));
    }

    private static object ListPart<E>()
    {
        bool Same(List<E>? a, List<E>? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a is null || b is null || a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++) if (!Part<E>.Same(a[i], b[i])) return false;
            return true;
        }
        List<E>? Copy(List<E>? a, List<E>? like)
        {
            if (a is null) return null;
            if (like is null || like.Count == 0) { var fresh = new List<E>(a.Count); foreach (var x in a) fresh.Add(Part<E>.Copy(x, default)); return fresh; }
            if (Same(a, like)) return like;
            // Rows before and after the change are the same ones: shared.
            int n = Math.Min(a.Count, like.Count), head = 0, tail = 0;
            while (head < n && Part<E>.Same(a[head], like[head])) head++;
            while (tail < n - head && Part<E>.Same(a[^(tail + 1)], like[^(tail + 1)])) tail++;
            var to = new List<E>(a.Count);
            for (var i = 0; i < a.Count; i++)
                to.Add(i < head ? like[i] : i >= a.Count - tail ? like[like.Count - (a.Count - i)] : Part<E>.Copy(a[i], a.Count == like.Count ? like[i] : default));
            return to;
        }
        return ((Func<List<E>?, List<E>?, bool>)Same, (Func<List<E>?, List<E>?, List<E>?>)Copy);
    }

    // The order of the entries counts: the model's file writes them in it.
    private static object MapPart<K, V>() where K : notnull
    {
        bool Same(Dictionary<K, V>? a, Dictionary<K, V>? b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a is null || b is null || a.Count != b.Count) return false;
            using var y = b.GetEnumerator();
            foreach (var x in a)
                if (!y.MoveNext() || !Part<K>.Same(x.Key, y.Current.Key) || !Part<V>.Same(x.Value, y.Current.Value)) return false;
            return true;
        }
        Dictionary<K, V>? Copy(Dictionary<K, V>? a, Dictionary<K, V>? like)
        {
            if (a is null) return null;
            if (like is not null && Same(a, like)) return like;
            var to = new Dictionary<K, V>(a.Count, a.Comparer);
            foreach (var (k, v) in a) to.Add(k, Part<V>.Copy(v, like is not null && like.TryGetValue(k, out var had) ? had : default));
            return to;
        }
        return ((Func<Dictionary<K, V>?, Dictionary<K, V>?, bool>)Same, (Func<Dictionary<K, V>?, Dictionary<K, V>?, Dictionary<K, V>?>)Copy);
    }

    private static object SetPart<E>() =>
        ((Func<HashSet<E>?, HashSet<E>?, bool>)((a, b) => ReferenceEquals(a, b) || a is not null && b is not null && a.SetEquals(b)), (Func<HashSet<E>?, HashSet<E>?, HashSet<E>?>)((a, _) => a is null ? null : new(a, a.Comparer)));

    /// <summary>The fields of a class or tuple, its bases' too. A look-up the class keeps for itself is none of the model.</summary>
    internal static List<FieldInfo> Fields(Type t)
    {
        var all = new List<FieldInfo>();
        for (var c = t; c is not null && c != typeof(object) && c != typeof(ValueType); c = c.BaseType)
            all.AddRange(c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        return all.Where(f => !(f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(NameIndex<>))).ToList();
    }

    /// <summary>A property the model's file leaves out holds what was read beside the model (texts for an export): it goes along
    /// as it is, never compared inside.</summary>
    internal static bool Beside(FieldInfo f) =>
        f.Name.StartsWith('<') && f.DeclaringType!.GetProperty(f.Name[1..f.Name.IndexOf('>')], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)?.IsDefined(typeof(JsonIgnoreAttribute)) == true;

    private static object ObjectPart<T>()
    {
        if (typeof(T) is { IsValueType: false } && typeof(T).Assembly.GetTypes().Any(x => x.IsSubclassOf(typeof(T))))
            throw new NotSupportedException($"The undo steps would copy only a part of a {typeof(T).Name}: other classes are made from it (ModelParts.cs).");
        ParameterExpression a = Expression.Parameter(typeof(T)), b = Expression.Parameter(typeof(T)), to = Expression.Variable(typeof(T));
        var same = (Expression)Expression.Constant(true);
        var copy = new List<Expression>();
        var fields = Fields(typeof(T));
        var clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;
        copy.Add(Expression.Assign(to, typeof(T).IsValueType ? a : Expression.Convert(Expression.Call(a, clone), typeof(T))));
        // The cheap ones first: most objects that differ do so in a name or a section.
        foreach (var f in fields.OrderBy(f => Fixed(f.FieldType) ? 0 : 1))
        {
            Expression x = Expression.Field(a, f), y = Expression.Field(b, f);
            if (Beside(f)) { same = Expression.AndAlso(same, typeof(object).IsAssignableFrom(f.FieldType) && !f.FieldType.IsValueType ? Expression.ReferenceEqual(x, y) : Expression.Constant(true)); continue; }
            var part = typeof(Part<>).MakeGenericType(f.FieldType);
            same = Expression.AndAlso(same, f.FieldType.IsPrimitive && f.FieldType != typeof(double) && f.FieldType != typeof(float) || f.FieldType.IsEnum ? Expression.Equal(x, y)
                : Expression.Invoke(Expression.Field(null, part, "Same"), x, y));
            if (Fixed(f.FieldType)) continue;
            Expression from = Expression.Invoke(Expression.Field(null, part, "Copy"), x, typeof(T).IsValueType ? y : Expression.Condition(Expression.ReferenceEqual(b, Expression.Constant(null)), Expression.Default(f.FieldType), y));
            copy.Add(f.IsInitOnly
                ? Expression.Call(Expression.Constant(f), typeof(FieldInfo).GetMethod(nameof(FieldInfo.SetValue), [typeof(object), typeof(object)])!, Expression.Convert(to, typeof(object)), Expression.Convert(from, typeof(object)))
                : Expression.Assign(Expression.Field(to, f), from));
        }
        if (typeof(T).IsValueType && fields.Exists(f => f.IsInitOnly && !Fixed(f.FieldType))) throw new NotSupportedException($"The undo steps do not know a {typeof(T)} (ModelParts.cs).");
        copy.Add(to);
        var sameBody = Expression.Lambda<Func<T, T, bool>>(same, a, b).Compile();
        var copyBody = Expression.Lambda<Func<T, T?, T>>(Expression.Block([to], copy), a, b).Compile();
        if (typeof(T).IsValueType) return (sameBody, copyBody);
        bool Same(T? x, T? y) => ReferenceEquals(x, y) || x is not null && y is not null && sameBody(x, y);
        return ((Func<T, T, bool>)Same!, (Func<T, T?, T>)((x, like) => x is null ? x! : like is not null && Same(x, like) ? like : copyBody(x, like)));
    }
}

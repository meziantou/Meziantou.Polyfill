using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Meziantou.Polyfill.Tests;

public class SystemLinqTests
{
    [Fact]
    public void Enumerable_Reverse_Array()
    {
        var array = new[] { 1, 2, 3 };
        IEnumerable<int> result = array.Reverse();
        Assert.Equal([3, 2, 1], result);
        Assert.Equal([1, 2, 3], array);
    }

    [Fact]
    public void Enumerable_InfiniteSequence()
    {
        Assert.Equal([2, 5, 8, 11], Enumerable.InfiniteSequence(2, 3).Take(4));
        Assert.Equal([2L, 5L, 8L, 11L], Enumerable.InfiniteSequence(2L, 3L).Take(4));
        Assert.Equal([2.5m, 3.0m, 3.5m], Enumerable.InfiniteSequence(2.5m, 0.5m).Take(3));
    }

    [Fact]
    public void Enumerable_Sequence()
    {
        Assert.Equal([1, 3, 5], Enumerable.Sequence(1, 5, 2));
        Assert.Equal([5, 3, 1], Enumerable.Sequence(5, 1, -2));
        Assert.Equal([4], Enumerable.Sequence(4, 4, 0));
        Assert.Equal([1UL, 3UL, 5UL], Enumerable.Sequence(1UL, 5UL, 2UL));
        Assert.Equal([1.5m, 2.0m, 2.5m], Enumerable.Sequence(1.5m, 2.5m, 0.5m));
        Assert.Equal([int.MaxValue - 1], Enumerable.Sequence(int.MaxValue - 1, int.MaxValue, 2));
        Assert.Equal([int.MinValue + 1], Enumerable.Sequence(int.MinValue + 1, int.MinValue, -2));

        Assert.Throws<ArgumentOutOfRangeException>(() => Enumerable.Sequence(5, 1, 2).ToList());
        Assert.Throws<ArgumentOutOfRangeException>(() => Enumerable.Sequence(1, 5, -2).ToList());
        Assert.Throws<ArgumentOutOfRangeException>(() => Enumerable.Sequence(1, 5, 0).ToList());
        Assert.Throws<ArgumentOutOfRangeException>(() => Enumerable.Sequence(double.NaN, 5, 1).ToList());
    }

    [Fact]
    public void Enumerable_Order()
    {
        Assert.Equal([1, 2, 3], new[] { 2, 1, 3 }.Order());
        Assert.Equal([1, 2, 3], new[] { 2, 1, 3 }.Order(Comparer<int>.Default));
    }

    [Fact]
    public void Enumerable_OrderDescending()
    {
        Assert.Equal([3, 2, 1], new[] { 2, 1, 3 }.OrderDescending());
        Assert.Equal([3, 2, 1], new[] { 2, 1, 3 }.OrderDescending(Comparer<int>.Default));
    }

    [Fact]
    public void Enumerable_DistinctBy()
    {
        Assert.Equal([2, 1], new[] { 2, 1, 1 }.DistinctBy(_ => _));
        Assert.Equal([2, 1], new[] { 2, 1, 1 }.DistinctBy(_ => _, EqualityComparer<int>.Default));
    }

    [Fact]
    public void Enumerable_Zip()
    {
        Assert.Equal(new[] { ('a', 'b') }, "a".Zip("b"));
    }

    [Fact]
    public void Enumerable_CountBy()
    {
        var collection = new[] { 1, 1, 2, 3, 4, 3, 3 };
        var expected = new[] {
            new KeyValuePair<int, int>(1, 2),
            new KeyValuePair<int, int>(2, 1),
            new KeyValuePair<int, int>(3, 3),
            new KeyValuePair<int, int>(4, 1),
        };
        Assert.Equal(expected, collection.CountBy(item => item));
    }

    [Fact]
    public void Enumerable_AggregateBy_Seed()
    {
        var collection = new[] { 1, 2, 2, 3 };
        var expected = new[] {
            new KeyValuePair<int, int>(1, 1),
            new KeyValuePair<int, int>(2, 4),
            new KeyValuePair<int, int>(3, 3),
        };
        Assert.Equal(expected, collection.AggregateBy(item => item, seed: 0, (acc, item) => acc + item));
    }

    [Fact]
    public void Enumerable_AggregateBy_SeedSelector()
    {
        var collection = new[] { 1, 2, 2, 3 };
        var expected = new[] {
            new KeyValuePair<int, int>(1, 2),
            new KeyValuePair<int, int>(2, 5),
            new KeyValuePair<int, int>(3, 4),
        };
        Assert.Equal(expected, collection.AggregateBy(item => item, seedSelector: item => 1, (acc, item) => acc + item));
    }

    [Fact]
    public void Enumerable_MaxBy()
    {
        Assert.Equal("ab", new[] { "a", "ab", "b" }.MaxBy(a => a.Length));
        Assert.Equal("ab", new[] { "a", "ab", "b" }.MaxBy(a => a.Length, Comparer<int>.Default));
    }

    [Fact]
    public void Enumerable_MinBy()
    {
        Assert.Equal("a", new[] { "a", "ab", "b" }.MinBy(a => a.Length));
        Assert.Equal("a", new[] { "a", "ab", "b" }.MinBy(a => a.Length, Comparer<int>.Default));
    }

    [Fact]
    public void Enumerable_ToDictionary()
    {
        Dictionary<string, int> dict = new() { ["a"] = 1, ["b"] = 2 };

        var copied = (Dictionary<string, int>)((IEnumerable<KeyValuePair<string, int>>)dict).ToDictionary();
        Assert.Equal(dict, copied);
        Assert.Equal(dict.Comparer, copied.Comparer);

        var caseInsensitive = (Dictionary<string, int>)((IEnumerable<KeyValuePair<string, int>>)dict).ToDictionary(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(dict, caseInsensitive);
        Assert.Equal(StringComparer.OrdinalIgnoreCase, caseInsensitive.Comparer);
    }

    [Fact]
    public void Enumerable_ToHashSet()
    {
        Assert.Equal(new[] { "a", "b" }, new[] { "a", "b", "a" }.ToHashSet());
        Assert.Equal(new[] { "a", "b" }, new[] { "a", "b", "A" }.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Enumerable_Chunk()
    {
        var result = new[] { 1, 2, 3, 4, 5 }.Chunk(2).ToList();
        Assert.Equal(3, result.Count);
        Assert.Equal([1, 2], result[0]);
        Assert.Equal([3, 4], result[1]);
        Assert.Equal([5], result[2]);
    }

    [Fact]
    public void Enumerable_Chunk_SizeEqualToLength()
    {
        var result = new[] { 1, 2, 3 }.Chunk(3).ToList();
        Assert.Single(result);
        Assert.Equal([1, 2, 3], result[0]);
    }

    [Fact]
    public void Enumerable_Chunk_SizeLargerThanLength()
    {
        var result = new[] { 1, 2 }.Chunk(10).ToList();
        Assert.Single(result);
        Assert.Equal([1, 2], result[0]);
    }

    [Fact]
    public void Enumerable_Chunk_EmptySource()
    {
        var result = Array.Empty<int>().Chunk(2).ToList();
        Assert.Empty(result);
    }

    [Fact]
    public void Enumerable_Chunk_InvalidArguments()
    {
        Assert.Throws<ArgumentNullException>(() => ((IEnumerable<int>)null!).Chunk(2).ToList());
        Assert.Throws<ArgumentOutOfRangeException>(() => new[] { 1, 2 }.Chunk(0).ToList());
        Assert.Throws<ArgumentOutOfRangeException>(() => new[] { 1, 2 }.Chunk(-1).ToList());
    }

    [Fact]
    public void Enumerable_Index()
    {
        Assert.Equal([(0, "a"), (1, "b")], (new string[] { "a", "b" }).Index());
    }

    [Fact]
    public void IEnumerable_IntersectBy()
    {
        IEnumerable<int> a = [1, 2, 3];
        IEnumerable<int> b = [2, 3, 4];
        var result = a.IntersectBy(b, i => i);
        Assert.Equal([2, 3], result);
    }

    [Fact]
    public void IEnumerable_IntersectBy_Comparer()
    {
        IEnumerable<int> a = [1, 2, 3];
        IEnumerable<int> b = [2, 3, 4];
        var result = a.IntersectBy(b, i => i, EqualityComparer<int>.Default);
        Assert.Equal([2, 3], result);
    }

    [Fact]
    public void IEnumerable_ExceptBy()
    {
        IEnumerable<(int Id, string Name)> a = [(1, "a"), (2, "b"), (3, "c"), (1, "d"), (4, "e")];
        IEnumerable<int> b = [2, 3];
        var result = a.ExceptBy(b, i => i.Id);
        Assert.Equal([(1, "a"), (4, "e")], result);
    }

    [Fact]
    public void IEnumerable_ExceptBy_Comparer()
    {
        IEnumerable<string> a = ["a", "B", "c", "A", "d"];
        IEnumerable<string> b = ["b", "C"];
        var result = a.ExceptBy(b, i => i, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(["a", "d"], result);
    }

    [Fact]
    public void IEnumerable_ExceptBy_ValidatesArgumentsEagerly()
    {
        IEnumerable<int> a = [1];
        Assert.Throws<ArgumentNullException>(() => ((IEnumerable<int>)null!).ExceptBy(a, i => i));
        Assert.Throws<ArgumentNullException>(() => a.ExceptBy((IEnumerable<int>)null!, i => i));
        Assert.Throws<ArgumentNullException>(() => a.ExceptBy(a, (Func<int, int>)null!));
    }

    [Fact]
    public void IEnumerable_FirstOrDefault_DefaultValue()
    {
        Assert.Equal(1, new[] { 1, 2 }.FirstOrDefault(42));
        Assert.Equal(1, Enumerable.Range(1, 2).FirstOrDefault(42));
        Assert.Equal(42, Array.Empty<int>().FirstOrDefault(42));
        Assert.Null(new string?[] { null, "a" }.FirstOrDefault("default"));
        Assert.Throws<ArgumentNullException>(() => ((IEnumerable<int>)null!).FirstOrDefault(42));
    }

    [Fact]
    public void IEnumerable_FirstOrDefault_Predicate_DefaultValue()
    {
        Assert.Equal(2, new[] { 1, 2, 3 }.FirstOrDefault(i => i > 1, 42));
        Assert.Equal(42, new[] { 1, 2, 3 }.FirstOrDefault(i => i > 3, 42));
        Assert.Equal(42, Array.Empty<int>().FirstOrDefault(i => true, 42));
        Assert.Throws<ArgumentNullException>(() => ((IEnumerable<int>)null!).FirstOrDefault(i => true, 42));
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.FirstOrDefault((Func<int, bool>)null!, 42));
    }

    [Fact]
    public void IEnumerable_UnionBy()
    {
        IEnumerable<int> a = [1, 2, 3];
        IEnumerable<int> b = [2, 3, 4];
        var result = a.UnionBy(b, i => i);
        Assert.Equal([1, 2, 3, 4], result);
    }

    [Fact]
    public void IEnumerable_UnionBy_Comparer()
    {
        IEnumerable<int> a = [1, 2, 3];
        IEnumerable<int> b = [2, 3, 4];
        var result = a.UnionBy(b, i => i, EqualityComparer<int>.Default);
        Assert.Equal([1, 2, 3, 4], result);
    }

    [Fact]
    public void Enumerable_LeftJoin()
    {
        var outer = new[]
        {
            new { Id = 1, Name = "a1" },
            new { Id = 1, Name = "a2" },
            new { Id = 2, Name = "b" },
        };

        var inner = new[]
        {
            new { Id = 1, Value = "x" },
            new { Id = 3, Value = "z" },
            new { Id = 1, Value = "y" },
        };

        var result = outer.LeftJoin(inner, o => o.Id, i => i.Id, (o, i) => (o.Name, Value: i?.Value ?? "none"));
        Assert.Equal([("a1", "x"), ("a1", "y"), ("a2", "x"), ("a2", "y"), ("b", "none")], result);
    }

    [Fact]
    public void Enumerable_LeftJoin_Comparer()
    {
        var result = new[] { "A", "b" }.LeftJoin(new[] { "a" }, outer => outer, inner => inner, (outer, inner) => (outer, Inner: inner ?? "none"), StringComparer.OrdinalIgnoreCase);
        Assert.Equal([("A", "a"), ("b", "none")], result);
    }

    [Fact]
    public void Enumerable_RightJoin()
    {
        var outer = new[]
        {
            new { Id = 1, Name = "a1" },
            new { Id = 1, Name = "a2" },
            new { Id = 2, Name = "b" },
        };

        var inner = new[]
        {
            new { Id = 1, Value = "x" },
            new { Id = 3, Value = "z" },
            new { Id = 1, Value = "y" },
        };

        var result = outer.RightJoin(inner, o => o.Id, i => i.Id, (o, i) => (Name: o?.Name ?? "none", i.Value));
        Assert.Equal([("a1", "x"), ("a2", "x"), ("none", "z"), ("a1", "y"), ("a2", "y")], result);
    }

    [Fact]
    public void Enumerable_RightJoin_Comparer()
    {
        var result = new[] { "a" }.RightJoin(new[] { "A", "b" }, outer => outer, inner => inner, (outer, inner) => (Outer: outer ?? "none", inner), StringComparer.OrdinalIgnoreCase);
        Assert.Equal([("a", "A"), ("none", "b")], result);
    }

    [Fact]
    public void Enumerable_FullJoin()
    {
        var result = new[] { "a1", "a2", "b" }.FullJoin(new[] { "a3", "c1", "c2" }, value => value[0], value => value[0]);

        Assert.Equal([("a1", "a3"), ("a2", "a3"), ("b", null), (null, "c1"), (null, "c2")], result);
    }

    [Fact]
    public void Enumerable_FullJoin_ResultSelector_Comparer()
    {
        var result = new[] { "A", "b" }.FullJoin(new[] { "a", "C" }, outer => outer, inner => inner, (outer, inner) => $"{outer ?? "none"}:{inner ?? "none"}", StringComparer.OrdinalIgnoreCase);

        Assert.Equal(["A:a", "b:none", "none:C"], result);
    }

    [Fact]
    public void Enumerable_FullJoin_NullKeysDoNotMatch()
    {
        var result = new string?[] { null }.FullJoin(new string?[] { null }, value => value, value => value);

        Assert.Equal([(null, null), (null, null)], result);
    }

    [Fact]
    public void Enumerable_GroupJoin_TupleJoin()
    {
        var result = new[] { "a1", "a2", "b" }.GroupJoin(new[] { "a3", "c" }, value => value[0], value => value[0]);

        Assert.Equal(["a1", "a2", "b"], result.Select(group => group.Key));
        Assert.Equal([["a3"], ["a3"], []], result.Select(group => group.ToArray()));
    }

    [Fact]
    public void Enumerable_Join_TupleJoin()
    {
        var result = new[] { "a1", "a2", "b" }.Join(new[] { "a3", "c" }, value => value[0], value => value[0]);

        Assert.Equal([("a1", "a3"), ("a2", "a3")], result);
    }

    [Fact]
    public void Enumerable_LeftJoin_TupleJoin()
    {
        var result = new[] { "a", "b" }.LeftJoin(new[] { "A" }, outer => outer, inner => inner, comparer: StringComparer.OrdinalIgnoreCase);

        Assert.Equal([("a", "A"), ("b", null)], result);
    }

    [Fact]
    public void Enumerable_RightJoin_TupleJoin()
    {
        var result = new[] { "a" }.RightJoin(new[] { "A", "b" }, outer => outer, inner => inner, comparer: StringComparer.OrdinalIgnoreCase);

        Assert.Equal([("a", "A"), (null, "b")], result);
    }

}

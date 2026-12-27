#pragma warning disable CA1859 // Use concrete types when possible for improved performance

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

public class SystemCollectionsGenericTests
{
    [Fact]
    public void EqualityComparer_Create()
    {
        var comparer = EqualityComparer<string>.Create(
            (left, right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase),
            value => StringComparer.OrdinalIgnoreCase.GetHashCode(value));

        Assert.True(comparer.Equals("test", "TEST"));
        Assert.Equal(comparer.GetHashCode("test"), comparer.GetHashCode("TEST"));
        Assert.Throws<ArgumentNullException>(() => EqualityComparer<string>.Create(null!));

        var comparerWithoutHashCode = EqualityComparer<string>.Create((left, right) => left == right);
        Assert.Throws<NotSupportedException>(() => comparerWithoutHashCode.GetHashCode("test"));
    }

    [Fact]
    public void EqualityComparer_Create_KeySelector()
    {
        var comparer = EqualityComparer<string>.Create(value => value?.Length);

        Assert.True(comparer.Equals("test", "TEST"));
        Assert.False(comparer.Equals("test", "other"));
        Assert.Equal(comparer.GetHashCode("test"), comparer.GetHashCode("TEST"));
        Assert.Equal(0, comparer.GetHashCode(null!));
        Assert.Throws<ArgumentNullException>(() => EqualityComparer<string>.Create((Func<string?, int?>)null!));
    }

    [Fact]
    public void System_Collections_Generic_KeyValuePair_2_Deconstruct()
    {
        var data = new KeyValuePair<string, object>("test", 2);
        var (key, value) = data;
        Assert.Equal("test", key);
        Assert.Equal(2, value);
    }

    [Fact]
    public void System_Collections_Generic_KeyValuePair_Create()
    {
        var kvp = KeyValuePair.Create("key", 42);
        Assert.Equal("key", kvp.Key);
        Assert.Equal(42, kvp.Value);
        Assert.IsType<KeyValuePair<string, int>>(kvp);
    }

    [Fact]
    public void System_Collections_Generic_Queue_1_TryDequeue()
    {
        var queue = new Queue<int>();
        Assert.False(queue.TryDequeue(out _));

        queue.Enqueue(1);
        queue.Enqueue(2);
        Assert.True(queue.TryDequeue(out var item1));
        Assert.True(queue.TryDequeue(out var item2));
        Assert.False(queue.TryDequeue(out _));

        Assert.Equal(1, item1);
        Assert.Equal(2, item2);
    }

    [Fact]
    public void System_Collections_Generic_Stack_1_TryPeek()
    {
        var stack = new Stack<int>();
        Assert.False(stack.TryPeek(out _));

        stack.Push(1);
        stack.Push(2);
        Assert.True(stack.TryPeek(out var item1));
        Assert.Equal(2, item1);
        Assert.True(stack.TryPeek(out var item2));
        Assert.Equal(2, item2); // TryPeek should not remove the item
        Assert.Equal(2, stack.Count);
    }

    [Fact]
    public void System_Collections_Generic_Stack_1_TryPop()
    {
        var stack = new Stack<int>();
        Assert.False(stack.TryPop(out _));

        stack.Push(1);
        stack.Push(2);
        Assert.True(stack.TryPop(out var item1));
        Assert.True(stack.TryPop(out var item2));
        Assert.False(stack.TryPop(out _));

        Assert.Equal(2, item1);
        Assert.Equal(1, item2);
    }

    [Fact]
    public void PriorityQueueTests()
    {
        var queue = new PriorityQueue<string, int>();
        queue.Enqueue("1", 1);
        queue.Enqueue("0", 0);
        queue.Enqueue("2", 2);

        Assert.Equal("0", queue.Dequeue());
        Assert.Equal("1", queue.Dequeue());
        Assert.Equal("2", queue.Dequeue());
    }

    [Fact]
    public void ReferenceEqualityComparerTests()
    {
        Assert.False(ReferenceEqualityComparer.Instance.Equals(new object(), new object()));
        Assert.NotEqual(ReferenceEqualityComparer.Instance.GetHashCode(new object()), ReferenceEqualityComparer.Instance.GetHashCode(new object()));

        var obj = new object();
        Assert.True(ReferenceEqualityComparer.Instance.Equals(obj, obj));
        Assert.Equal(ReferenceEqualityComparer.Instance.GetHashCode(obj), ReferenceEqualityComparer.Instance.GetHashCode(obj));
    }

    [Fact]
    public void Dictionary_Remove()
    {
        var dict = new Dictionary<int, int>();
        Assert.False(dict.Remove(1, out _));

        dict.Add(1, 2);
        Assert.True(dict.Remove(1, out var value));
        Assert.Equal(2, value);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    public void List_AddRange_ReadOnlySpan(int capacity)
    {
        var list = new List<int>(capacity) { 1, 2 };
        list.AddRange((ReadOnlySpan<int>)[3, 4, 5]);
        Assert.Equal([1, 2, 3, 4, 5], list);
    }

    [Fact]
    public void List_AddRange_ReadOnlySpan_Empty()
    {
        var list = new List<int> { 1, 2 };
        list.AddRange(ReadOnlySpan<int>.Empty);
        Assert.Equal([1, 2], list);
    }

    [Fact]
    public void List_AddRange_ReadOnlySpan_EmptyList()
    {
        var list = new List<int>();
        list.AddRange((ReadOnlySpan<int>)[1, 2, 3]);
        Assert.Equal([1, 2, 3], list);
    }

    [Fact]
    public void List_AddRange_ReadOnlySpan_Null()
    {
        List<int> list = null!;
        Assert.Throws<ArgumentNullException>(() => list.AddRange((ReadOnlySpan<int>)[1, 2, 3]));
    }

    [Fact]
    public void CollectionsMarshal_AsSpan_List()
    {
        var list = new List<int>(capacity: 8) { 1, 2, 3 };

        Span<int> span = CollectionsMarshal.AsSpan(list);

        Assert.Equal(list.Count, span.Length);
        Assert.Equal([1, 2, 3], span.ToArray());

        span[1] = 42;
        Assert.Equal(42, list[1]);
    }

    [Fact]
    public void CollectionsMarshal_AsSpan_NullList()
    {
        List<int>? list = null;

        Span<int> span = CollectionsMarshal.AsSpan(list);

        Assert.True(span.IsEmpty);
    }

    [Fact]
    public void Dictionary_TryAdd_KeyDoesNotExist()
    {
        var dict = new Dictionary<string, int>();
        Assert.True(dict.TryAdd("key1", 100));
        Assert.Equal(100, dict["key1"]);
    }

    [Fact]
    public void Dictionary_TryAdd_KeyAlreadyExists()
    {
        var dict = new Dictionary<string, int>
        {
            ["key1"] = 100
        };

        Assert.False(dict.TryAdd("key1", 200));
        Assert.Equal(100, dict["key1"]);
    }

    [Fact]
    public void Dictionary_TryAdd_NullDictionary()
    {
        Dictionary<string, int> dict = null!;
        Assert.Throws<NullReferenceException>(() => dict.TryAdd("key1", 100));
    }

    [Fact]
    public void Dictionary_TryAdd_MultipleOperations()
    {
        var dict = new Dictionary<int, string>();

        Assert.True(dict.TryAdd(1, "one"));
        Assert.True(dict.TryAdd(2, "two"));
        Assert.False(dict.TryAdd(1, "uno"));
        Assert.True(dict.TryAdd(3, "three"));

        Assert.Equal(3, dict.Count);
        Assert.Equal("one", dict[1]);
        Assert.Equal("two", dict[2]);
        Assert.Equal("three", dict[3]);
    }

    [Fact]
    public void IDictionary_Remove_KeyExists()
    {
        IDictionary<int, string> dict = new Dictionary<int, string>
        {
            [1] = "one",
            [2] = "two"
        };

        Assert.True(dict.Remove(1, out var value));
        Assert.Equal("one", value);
        Assert.False(dict.ContainsKey(1));
        Assert.Single(dict);
    }

    [Fact]
    public void IDictionary_Remove_KeyDoesNotExist()
    {
        IDictionary<string, int> dict = new Dictionary<string, int>
        {
            ["key1"] = 100
        };

        Assert.False(dict.Remove("key2", out var value));
        Assert.Equal(0, value);
        Assert.Single(dict);
    }

    [Fact]
    public void IDictionary_Remove_NullDictionary()
    {
        IDictionary<string, int> dict = null!;
        Assert.Throws<ArgumentNullException>(() => dict.Remove("key1", out _));
    }

    [Fact]
    public void IDictionary_TryAdd_KeyDoesNotExist()
    {
        IDictionary<string, int> dict = new Dictionary<string, int>();
        Assert.True(dict.TryAdd("key1", 100));
        Assert.Equal(100, dict["key1"]);
    }

    [Fact]
    public void IDictionary_TryAdd_KeyAlreadyExists()
    {
        IDictionary<string, int> dict = new Dictionary<string, int>
        {
            ["key1"] = 100
        };

        Assert.False(dict.TryAdd("key1", 200));
        Assert.Equal(100, dict["key1"]);
    }

    [Fact]
    public void IDictionary_TryAdd_NullDictionary()
    {
        IDictionary<string, int> dict = null!;
        Assert.Throws<ArgumentNullException>(() => dict.TryAdd("key1", 100));
    }

    [Fact]
    public void IDictionary_TryAdd_MultipleOperations()
    {
        IDictionary<int, string> dict = new Dictionary<int, string>();

        Assert.True(dict.TryAdd(1, "one"));
        Assert.True(dict.TryAdd(2, "two"));
        Assert.False(dict.TryAdd(1, "uno"));
        Assert.True(dict.TryAdd(3, "three"));

        Assert.Equal(3, dict.Count);
        Assert.Equal("one", dict[1]);
        Assert.Equal("two", dict[2]);
        Assert.Equal("three", dict[3]);
    }

    [Fact]
    public void IDictionary_AsReadOnly()
    {
        IDictionary<string, int> dict = new Dictionary<string, int>
        {
            ["key1"] = 100,
            ["key2"] = 200
        };

        var readOnlyDict = dict.AsReadOnly();

        Assert.Equal(2, readOnlyDict.Count);
        Assert.Equal(100, readOnlyDict["key1"]);
        Assert.Equal(200, readOnlyDict["key2"]);

        dict["key1"] = 150;
        Assert.Equal(150, readOnlyDict["key1"]);
    }

    [Fact]
    public void IDictionary_AsReadOnly_NullDictionary()
    {
        IDictionary<string, int> dict = null!;
        Assert.Throws<ArgumentNullException>(() => dict.AsReadOnly());
    }

    [Fact]
    public void SortedList_GetKeyAtIndex()
    {
        var sortedList = new SortedList<int, string>
        {
            { 3, "three" },
            { 1, "one" },
            { 2, "two" }
        };

        Assert.Equal(1, sortedList.GetKeyAtIndex(0));
        Assert.Equal(2, sortedList.GetKeyAtIndex(1));
        Assert.Equal(3, sortedList.GetKeyAtIndex(2));
    }

    [Fact]
    public void SortedList_GetValueAtIndex()
    {
        var sortedList = new SortedList<int, string>
        {
            { 3, "three" },
            { 1, "one" },
            { 2, "two" }
        };

        Assert.Equal("one", sortedList.GetValueAtIndex(0));
        Assert.Equal("two", sortedList.GetValueAtIndex(1));
        Assert.Equal("three", sortedList.GetValueAtIndex(2));
    }

    [Fact]
    public void DictionaryEntry_Deconstruct()
    {
        var entry = new DictionaryEntry("key", "value");
        var (key, value) = entry;
        Assert.Equal("key", key);
        Assert.Equal("value", value);
    }

    [Fact]
    public void DictionaryEntry_Deconstruct_NullValue()
    {
        var entry = new DictionaryEntry("key", null);
        var (key, value) = entry;
        Assert.Equal("key", key);
        Assert.Null(value);
    }

    [Fact]
    public void List_Slice()
    {
        var list = new List<int> { 1, 2, 3, 4, 5 };
        var result = list.Slice(1, 3);
        Assert.Equal(new List<int> { 2, 3, 4 }, result);
    }

    [Fact]
    public void List_Slice_EmptyRange()
    {
        var list = new List<int> { 1, 2, 3 };
        var result = list.Slice(0, 0);
        Assert.Empty(result);
    }

    [Fact]
    public void CollectionExtensions_NewMembers()
    {
        var list = new List<int> { 1, 4 };
        list.InsertRange(1, [2, 3]);
        Assert.Equal([1, 2, 3, 4], list);

        Span<int> destination = stackalloc int[4];
        list.CopyTo(destination);
        Assert.True(destination.SequenceEqual([1, 2, 3, 4]));

        ISet<int> set = new HashSet<int> { 1, 2 };
        Assert.Equal(2, set.AsReadOnly().Count);
    }

    [Fact]
    public void Collection_CapacityAndPriorityQueueMembers()
    {
        var dictionary = new Dictionary<int, string> { [1] = "one" };
        dictionary.TrimExcess();
        dictionary.TrimExcess(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => dictionary.TrimExcess(0));

        var set = new HashSet<int> { 1 };
        set.TrimExcess(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => set.TrimExcess(0));

        var queue = new Queue<int>();
        queue.Enqueue(1);
        queue.TrimExcess(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => queue.TrimExcess(0));

        var priorityQueue = new PriorityQueue<string, int>();
        priorityQueue.Enqueue("one", 1);
        priorityQueue.Enqueue("two", 2);
        Assert.True(priorityQueue.Remove("one", out var removed, out var priority));
        Assert.Equal("one", removed);
        Assert.Equal(1, priority);
        Assert.Equal("two", priorityQueue.Dequeue());
    }

    [Fact]
    public void Span_KeyValueSort()
    {
        Span<int> keys = [3, 1, 2];
        Span<string> values = ["three", "one", "two"];

        keys.Sort(values);

        Assert.True(keys.SequenceEqual([1, 2, 3]));
        Assert.True(values.SequenceEqual(["one", "two", "three"]));
    }
}

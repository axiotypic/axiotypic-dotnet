// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Testing;
using Microsoft.Extensions.Primitives;

namespace Axiotypic.Collections.Memory;

#pragma warning disable AXIOTYPIC001 // These tests exercise the experimental builder itself.

public class ArrayBuilderTests
{
    [Fact]
    public void AddRange_KeepsItemsReadBeforeEnumerationFailed()
    {
        using var builder = new ArrayBuilder<string>(capacity: 0, rentFromPool: true);
        try
        {
            builder.AddRange(Items());
            Assert.Fail("The sequence should throw.");
        }
        catch (FormatException)
        {
            Assert.Equal(["first"], builder.WrittenSpan.ToArray());
        }

        static IEnumerable<string> Items()
        {
            yield return "first";
            throw new FormatException();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WrittenSpan_OnlyExposesWrittenItemsBeforeAndAfterGrowth(bool rentFromPool)
    {
        Span<int> initial = stackalloc int[] { 41, 42 };
        using var builder = new ArrayBuilder<int>(initial, rentFromPool);
        Assert.True(builder.WrittenSpan.IsEmpty);
        builder.Add(1);
        Assert.Equal([1], builder.WrittenSpan.ToArray());

        builder.Add(2);
        builder.Add(3);
        Assert.True(builder.Capacity > builder.Count);
        Assert.Equal([1, 2, 3], builder.WrittenSpan.ToArray());
    }

    [Fact]
    public void InitializeOwned()
    {
        using var builder = new ArrayBuilder<int>();
        Assert.Equal(0, builder.Count);
        Assert.Equal(256, builder.Capacity);
    }

    [Fact]
    public void InitializeWithBuffer()
    {
        Span<int> buffer = stackalloc int[6];

        using var builder = new ArrayBuilder<int>(buffer);

        Assert.Equal(0, builder.Count);
        Assert.Equal(6, builder.Capacity);
    }

    [Fact]
    public void EnsureCapacityGrowsPooledBufferToAccommodateItems()
    {
        using var builder = new ArrayBuilder<int>(capacity: 4, rentFromPool: true);

        const int ItemCount = 2048;

        for (var i = 0; i < ItemCount; i++)
        {
            builder.Add(i);
        }

        Assert.Equal(ItemCount, builder.Count);
        Assert.True(builder.Capacity >= ItemCount);

        var result = builder.ToArray();
        for (var i = 0; i < ItemCount; i++)
        {
            Assert.Equal(i, result[i]);
        }
    }

    [Fact]
    public void EnsureCapacityGrowsOwnedBufferToAccommodateItems()
    {
        using var builder = new ArrayBuilder<int>(capacity: 4, rentFromPool: false);

        const int ItemCount = 2048;

        for (var i = 0; i < ItemCount; i++)
        {
            builder.Add(i);
        }

        Assert.Equal(ItemCount, builder.Count);
        Assert.True(builder.Capacity >= ItemCount);
        Assert.Equal(Enumerable.Range(0, ItemCount), builder.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddRange_AddsEachItem(bool rentFromPool)
    {
        using var builder = new ArrayBuilder<int>(capacity: 2, rentFromPool);

        builder.AddRange([]);
        builder.AddRange(Enumerable.Range(0, 1000));
        builder.AddRange([1000, 1001]);

        Assert.Equal(Enumerable.Range(0, 1002), builder.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddRange_CopiesArraysAndLists(bool rentFromPool)
    {
        Span<int> initial = stackalloc int[4];
        using var builder = new ArrayBuilder<int>(initial, rentFromPool);

        builder.AddRange(Enumerable.Range(1, 2).ToArray());
        builder.AddRange(new List<int> { 3, 4 });
        Assert.True(builder.WrittenSpan.Overlaps(initial));

        builder.AddRange(Array.Empty<int>());
        builder.AddRange(new List<int>());
        Assert.True(builder.WrittenSpan.Overlaps(initial));

        builder.AddRange(Enumerable.Range(5, 3000).ToArray());
        builder.AddRange(Enumerable.Range(3005, 5000).ToList());

        Assert.Equal(Enumerable.Range(1, 8004), builder.ToArray());
    }

    [Fact]
    public void AddRange_KeepsTheItemsThatTheSequenceEnumerates()
    {
        using var builder = new ArrayBuilder<object>(capacity: 1);

        string[] covariant = ["a", "b"];
        builder.AddRange(covariant);
        builder.AddRange(new ProjectedList { "hidden" });

        Assert.Equal(["a", "b", "visible"], builder.ToArray());
    }

    private sealed class ProjectedList : List<object>, IEnumerable<object>
    {
        IEnumerator<object> IEnumerable<object>.GetEnumerator()
        {
            yield return "visible";
        }
    }

    [Fact]
    public void AddRange_RejectsNull()
    {
        // A lambda cannot capture a ref struct.
        static void Act()
        {
            using var builder = new ArrayBuilder<int>();
            builder.AddRange(null!);
        }

        static void AddArray()
        {
            using var builder = new ArrayBuilder<int>();
            int[] items = null!;
            builder.AddRange(items);
        }

        static void AddDerivedArray()
        {
            using var builder = new ArrayBuilder<object>();
            string[] items = null!;
            builder.AddRange(items);
        }

        static void AddSequence()
        {
            using var builder = new ArrayBuilder<int>();
            IEnumerable<int> items = null!;
            builder.AddRange(items);
        }

        _ = Assert.Throws<ArgumentNullException>("items", Act);
        _ = Assert.Throws<ArgumentNullException>("items", AddArray);
        _ = Assert.Throws<ArgumentNullException>("items", AddDerivedArray);
        _ = Assert.Throws<ArgumentNullException>("items", AddSequence);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dispose_LeavesAnEmptyBuilderThatCanBeUsedAgain(bool rentFromPool)
    {
        var builder = new ArrayBuilder<string>(capacity: 4, rentFromPool);
        builder.Add("a");

        builder.Dispose();
        builder.Dispose();

        Assert.Equal(0, builder.Count);
        Assert.Equal(0, builder.Capacity);
        Assert.Empty(builder.ToArray());

        builder.Add("b");
        Assert.Equal(["b"], builder.ToArray());
        builder.Dispose();
    }

    [Fact]
    public void ZeroCapacityPooledBuffer_GrowsOnTheFirstItem()
    {
        using var builder = new ArrayBuilder<int>(capacity: 0, rentFromPool: true);
        Assert.Equal(0, builder.Capacity);

        builder.Add(1);

        Assert.Equal([1], builder.ToArray());
    }

    private static readonly string[] _storageKinds =
        ["default", "zero owned", "zero rented", "owned", "rented", "caller then owned", "caller then rented"];

    /// <summary>Each kind of storage, with counts that fit in it and a count that makes it grow.</summary>
    public static TheoryData<string, int> StorageAndCount
    {
        get
        {
            var data = new TheoryData<string, int>();
            foreach (var storage in _storageKinds)
            {
                data.Add(storage, 0);
                data.Add(storage, 3);
                data.Add(storage, 3000);
            }

            return data;
        }
    }

    private static ArrayBuilder<string> Create(string storage, int count)
    {
        var builder = storage switch
        {
            "default" => default,
            "zero owned" => new ArrayBuilder<string>(0),
            "zero rented" => new ArrayBuilder<string>(0, rentFromPool: true),
            "owned" => new ArrayBuilder<string>(4),
            "rented" => new ArrayBuilder<string>(4, rentFromPool: true),
            "caller then owned" => new ArrayBuilder<string>(new string[4].AsSpan()),
            "caller then rented" => new ArrayBuilder<string>(new string[4].AsSpan(), rentFromPool: true),
            _ => throw new ArgumentOutOfRangeException(nameof(storage)),
        };
        foreach (var item in Items(count))
        {
            builder.Add(item);
        }

        return builder;
    }

    private static string[] Items(int count) => [.. Enumerable.Range(0, count).Select(i => $"item {i}")];

    [Theory]
    [MemberData(nameof(StorageAndCount))]
    public void ToArray_CopiesTheItemsForEveryStorage(string storage, int count)
    {
        var expected = Items(count);
        var builder = Create(storage, count);
        var changed = builder.ToArray();
        var kept = builder.ToArray();

        Assert.False(builder.WrittenSpan.Overlaps(changed));
        Array.Fill(changed, "changed");
        Assert.Equal(expected, builder.WrittenSpan.ToArray());

        builder.Add("later");
        builder.Dispose();
        Assert.Equal(expected, kept);
    }

    [Theory]
    [MemberData(nameof(StorageAndCount))]
    public void DrainToMemory_HandsOverTheItemsAndEmptiesTheBuilder(string storage, int count)
    {
        var builder = Create(storage, count);

        var memory = builder.DrainToMemory();

        Assert.Equal(Items(count), memory.ToArray());
        Assert.Equal(0, builder.Count);
        Assert.Equal(0, builder.Capacity);
        Assert.True(builder.WrittenSpan.IsEmpty);
        Assert.True(builder.DrainToMemory().IsEmpty);

        builder.Add("later");
        Assert.False(builder.WrittenSpan.Overlaps(memory.Span));
        memory.Span.Fill("changed");
        Assert.Equal(["later"], builder.ToArray());

        builder.Dispose();
        Assert.All(memory.ToArray(), item => Assert.Equal("changed", item));
    }

    [Theory]
    [InlineData("default", 3, true)]
    [InlineData("zero owned", 3, true)]
    [InlineData("owned", 3, true)]
    [InlineData("owned", 3000, true)]
    [InlineData("caller then owned", 3000, true)]
    [InlineData("zero rented", 3, false)]
    [InlineData("rented", 3, false)]
    [InlineData("rented", 3000, false)]
    [InlineData("caller then owned", 3, false)]
    [InlineData("caller then rented", 3, false)]
    [InlineData("caller then rented", 3000, false)]
    public void DrainToMemory_OnlyReusesAnArrayThatTheBuilderOwns(string storage, int count, bool reuses)
    {
        var builder = Create(storage, count);
        ref readonly var first = ref builder.WrittenSpan[0];

        var memory = builder.DrainToMemory();

        Assert.Equal(reuses, Unsafe.AreSame(in first, in memory.Span[0]));

        // Later items use a new array of the kind that the builder would have grown into.
        builder.Add("later");
        ref readonly var later = ref builder.WrittenSpan[0];
        memory = builder.DrainToMemory();
        Assert.Equal(!storage.EndsWith("rented", StringComparison.Ordinal), Unsafe.AreSame(in later, in memory.Span[0]));
        builder.Dispose();
    }

    [Fact]
    public void DrainToMemory_AllocatesNothingForAnOwnedArray()
    {
        using var builder = new ArrayBuilder<int>(capacity: 4);
        builder.Add(1);

        var before = AllocationCounter.Start();
        var memory = builder.DrainToMemory();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal([1], memory.ToArray());
    }

    [Theory]
    [MemberData(nameof(StorageAndCount))]
    public void AddRange_CopiesTheBuildersOwnItems(string storage, int count)
    {
        var items = Items(count);
        var builder = Create(storage, count);

        // Each call doubles the items, so the storage that holds the input has to grow.
        builder.AddRange(builder.WrittenSpan);
        builder.AddRange(builder.WrittenSpan);

        Assert.Equal([.. items, .. items, .. items, .. items], builder.ToArray());
        builder.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddRange_CopiesItemsThatOverlapTheirDestination(bool rentFromPool)
    {
        int[] source = [1, 2, 3, 4];
        using var builder = new ArrayBuilder<int>(source.AsSpan(), rentFromPool);

        // The first two calls move items within the caller's array. The last one grows out of it.
        builder.AddRange(source.AsSpan(1, 2));
        Assert.Equal([2, 3], builder.ToArray());
        builder.AddRange(source.AsSpan(1, 2));
        Assert.Equal([2, 3, 3, 3], builder.ToArray());
        builder.AddRange(source.AsSpan(0, 3));

        Assert.Equal([2, 3, 3, 3, 2, 3, 3], builder.ToArray());
        Assert.Equal([2, 3, 3, 3], source);
    }

    [Fact]
    public void AddRange_AcceptsEachKindOfInput()
    {
        // Each call must compile without a cast. The stack spans also need the parameter to be scoped.
        using var builder = new ArrayBuilder<int>(capacity: 1);
        int[] array = [1, 2];
        List<int> list = [3, 4];
        Span<int> span = stackalloc int[] { 5, 6 };
        ReadOnlySpan<int> readOnlySpan = stackalloc int[] { 7, 8 };
        var next = 9;

        builder.AddRange(array);
        builder.AddRange(list);
        builder.AddRange(span);
        builder.AddRange(readOnlySpan);
        builder.AddRange([next, 10]);
        builder.AddRange([.. Enumerable.Range(11, 2)]);
        builder.AddRange([]);
        builder.AddRange(array.Where(item => item > 1));
        builder.AddRange(items: array);
        builder.AddRange(new ArraySegment<int>(array, 1, 1));

        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 2, 1, 2, 2], builder.ToArray());
    }

    [Fact]
    public void AddRange_AcceptsItemsOfAMoreDerivedType()
    {
        using var builder = new ArrayBuilder<object>(capacity: 1);
        string[] array = ["a", "b"];
        List<string> list = ["c"];
        var next = "d";

        builder.AddRange(array);
        builder.AddRange(list);
        builder.AddRange([next, "e"]);
        builder.AddRange([next, 1]);
        builder.AddRange(array.AsSpan());
        builder.AddRange(new ArraySegment<string>(array, 1, 1));

        Assert.Equal(["a", "b", "c", "d", "e", "d", 1, "a", "b", "b"], builder.ToArray());
    }

    [Fact]
    public void AddRange_AddsNothingForAnEmptySequenceThatConvertsToANullArray()
    {
        using var builder = new ArrayBuilder<string?>(capacity: 1);
        StringValues missing = default;
        StringValues two = new(["a", "b"]);

        // Without the cast, C# converts the values to an array, which is null when there are none.
        builder.AddRange((IEnumerable<string?>)missing);
        builder.AddRange((IEnumerable<string?>)two);
        Assert.Equal(["a", "b"], builder.ToArray());

        static void AddWithoutCast()
        {
            using var builder = new ArrayBuilder<string?>(capacity: 1);
#pragma warning disable CS8604 // The test checks what this null does.
            builder.AddRange(default(StringValues));
#pragma warning restore CS8604
        }

        _ = Assert.Throws<ArgumentNullException>("items", AddWithoutCast);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheReplacementForBufferAllocated_TellsWhetherTheItemsLeftTheCallersSpan(bool rentFromPool)
    {
        // The README gives this expression to callers of the property that 0.27.0 had.
        static bool LeftSpan(in ArrayBuilder<int> builder, ReadOnlySpan<int> span) =>
            builder.Count > 0 && !builder.WrittenSpan.Overlaps(span);

        int[] initial = [0, 0];
        var builder = new ArrayBuilder<int>(initial.AsSpan(), rentFromPool);
        Assert.False(LeftSpan(in builder, initial));
        builder.AddRange([1, 2]);
        Assert.False(LeftSpan(in builder, initial));
        builder.Add(3);
        Assert.True(LeftSpan(in builder, initial));
        builder.Dispose();
    }

    [Fact]
    public void AddRange_TreatsAStringAsASpanOfCharacters()
    {
        using var builder = new ArrayBuilder<char>(capacity: 1);
        string? missing = null;

        builder.AddRange("text");
        builder.AddRange(missing);

        Assert.Equal("text", builder.WrittenSpan.ToString());
    }

    [Fact]
    public void AddRange_AllocatesNothingForACollectionExpression()
    {
        using var builder = new ArrayBuilder<int>(capacity: 16);
        var value = builder.Count;
        builder.AddRange([value, 1, 2]);

        var before = AllocationCounter.Start();
        builder.AddRange([value, 1, 2]);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal([0, 1, 2, 0, 1, 2], builder.ToArray());
    }
}

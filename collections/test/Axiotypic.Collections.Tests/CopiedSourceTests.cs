// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using Axiotypic.Testing;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Copies from sources that keep the array they receive in <see cref="ICollection{T}.CopyTo"/>.
/// </summary>
public sealed class CopiedSourceTests
{
    public static TheoryData<string> ListCopies => new(
        "ReadOnlyValueList constructor",
        "ReadOnlyValueList.CreateRange",
        "ToReadOnlyValueList",
        "ReadOnlyListCollection constructor",
        "ReadOnlyListCollection.CreateRange");

    [Theory]
    [MemberData(nameof(ListCopies))]
    public void AListThatKeepsTheArrayCannotChangeTheCopy(string name)
    {
        var source = new KeepingList { "a", "b" };
        CheckIndependent(name, source, source);
    }

    [Theory]
    [MemberData(nameof(ListCopies))]
    public void ACollectionThatKeepsTheArrayCannotChangeTheCopy(string name)
    {
        var source = new KeepingCollection(["a", "b"]);
        CheckIndependent(name, source, source);
    }

    [Theory]
    [MemberData(nameof(ListCopies))]
    public void AWrapperCannotPassTheArrayToItsList(string name)
    {
        var source = new KeepingCollection(["a", "b"]);
        CheckIndependent(name, source, new ReadOnlyCollection<string>(source));
        CheckIndependent(name, source, new Collection<string>(source));
    }

    [Theory]
    [MemberData(nameof(ListCopies))]
    public void AQueryCannotPassTheArrayToItsSources(string name)
    {
        var source = new KeepingCollection(["a"]);
        CheckIndependent(name, source, source.Concat(["b"]));
    }

    [Theory]
    [MemberData(nameof(ListCopies))]
    public void CopiesKeepTheItemsAndTheirOrder(string name)
    {
        CheckSources(name, []);
        CheckSources(name, ["b", "a", "c"]);
    }

    private static void CheckSources(string name, string[] expected)
    {
        IEnumerable<string>[] sources =
        [
            expected,
            new List<string>(expected),
            new HashSet<string>(expected),
            new ReadOnlyValueList<string>(expected),
            new ReadOnlyListCollection<string>(expected),
            new ListCollection<string>(expected),
            new ValueList<string>(expected),
            new LinkedList<string>(expected),
            expected.Select(item => item),
            expected.Where(item => item.Length == 1),
        ];

        foreach (var source in sources)
        {
            var items = Copy(name, source);
            Assert.True(expected.SequenceEqual(items), $"{name} from {source.GetType()}");
            Assert.Equal(expected.Length, items.Count);
        }
    }

    [Theory]
    [MemberData(nameof(ListCopies))]
    public void AnArrayOfADerivedTypeNeedsNoTemporaryArray(string name)
    {
        var strings = Enumerable.Repeat("a", 1_000).ToArray();
        object[] objects = [.. strings];

        Assert.Equal(strings, Copy<object>(name, strings));
        Assert.Equal(Allocated(objects), Allocated(strings));

        long Allocated(IEnumerable<object> items) => AllocationCounter.Allocated(() => Copy(name, items));
    }

    [Theory]
    [MemberData(nameof(ListCopies))]
    public void ACollectionThatOwnsSuchAListCannotPassTheArrayToIt(string name)
    {
        var source = new KeepingList { "a", "b" };
        CheckIndependent(name, source, ReadOnlyValueList.CreateUnsafe(source));
    }

    [Fact]
    public void ACopyUsedAsAKeyStaysInItsDictionary()
    {
        var source = new KeepingList { "a" };
        var value = new ReadOnlyValueList<string>((IEnumerable<string>)source);
        var map = new Dictionary<ReadOnlyValueList<string>, int> { [value] = 1 };

        source.Overwrite();

        Assert.True(map.ContainsKey(value));
    }

    [Fact]
    public void SetsDoNotPassAnArrayToTheirSource()
    {
        Check(items => new ReadOnlyValueSet<string>(items));
        Check(items => items.ToReadOnlyValueSet());
        Check(items => new ReadOnlyWrappedSet<string>(items));

        static void Check(Func<IEnumerable<string>, IEnumerable<string>> copy)
        {
            var source = new KeepingCollection(["a", "b"]);
            var items = copy(source);
            source.Overwrite();
            Assert.Equal(["a", "b"], items.Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public void DictionariesDoNotPassAnArrayToTheirSource()
    {
        Check(items => new ReadOnlyValueDictionary<string, string>(items));
        Check(items => new ReadOnlySortedValueDictionary<string, string>(items, StringComparer.Ordinal));

        static void Check(Func<IEnumerable<KeyValuePair<string, string>>, IReadOnlyDictionary<string, string>> copy)
        {
            var source = new KeepingCollection<KeyValuePair<string, string>>([new("a", "1"), new("b", "2")]);
            var items = copy(source);
            source.Overwrite();
            Assert.Equal("1", items["a"]);
            Assert.Equal("2", items["b"]);
        }
    }

    [Fact]
    public void KeyedCollectionsDoNotPassAnArrayToTheirSource()
    {
        Check(items => new DerivedKeys(items));
        Check(items => new SelectedKeys(items));

        static void Check(Func<IEnumerable<string>, ReadOnlyKeyedValueCollection<string, string>> copy)
        {
            var source = new KeepingCollection(["a", "b"]);
            var items = copy(source);
            source.Overwrite();
            Assert.Equal(["a", "b"], items);
        }
    }

    private static void CheckIndependent(string name, IKeepsArrays source, IEnumerable<string> items)
    {
        var result = Copy(name, items);
        source.Overwrite();
        Assert.Equal(["a", "b"], result);
    }

    // The tests can see the internal constructors that take over a List<T>. IEnumerable<T> selects the public ones.
    private static IReadOnlyList<T> Copy<T>(string name, IEnumerable<T> items) => name switch
    {
        "ReadOnlyValueList constructor" => new ReadOnlyValueList<T>(items),
        "ReadOnlyValueList.CreateRange" => ReadOnlyValueList.CreateRange(items),
        "ToReadOnlyValueList" => items.ToReadOnlyValueList(),
        "ReadOnlyListCollection constructor" => new ReadOnlyListCollection<T>(items),
        "ReadOnlyListCollection.CreateRange" => ReadOnlyListCollection.CreateRange(items),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null)
    };

    private interface IKeepsArrays
    {
        void Overwrite();
    }

    private sealed class KeepingList : List<string>, ICollection<string>, IKeepsArrays
    {
        private readonly List<string[]> _arrays = [];

        void ICollection<string>.CopyTo(string[] array, int arrayIndex)
        {
            _arrays.Add(array);
            CopyTo(array, arrayIndex);
        }

        public void Overwrite() => _arrays.ForEach(array => Array.Fill(array, "changed"));
    }

    private sealed class KeepingCollection(string[] items) : KeepingCollection<string>(items);

    private class KeepingCollection<T>(T[] items) : IList<T>, IKeepsArrays
    {
        private readonly List<T[]> _arrays = [];

        public int Count => items.Length;

        public bool IsReadOnly => true;

        public T this[int index]
        {
            get => items[index];
            set => throw new NotSupportedException();
        }

        public void CopyTo(T[] array, int arrayIndex)
        {
            _arrays.Add(array);
            items.CopyTo(array, arrayIndex);
        }

        public void Overwrite() => _arrays.ForEach(Array.Clear);

        public bool Contains(T item) => items.Contains(item);

        public int IndexOf(T item) => items.IndexOf(item);

        public IEnumerator<T> GetEnumerator() => items.AsEnumerable().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void Add(T item) => throw new NotSupportedException();

        public void Clear() => throw new NotSupportedException();

        public void Insert(int index, T item) => throw new NotSupportedException();

        public bool Remove(T item) => throw new NotSupportedException();

        public void RemoveAt(int index) => throw new NotSupportedException();
    }

    private sealed class DerivedKeys(IEnumerable<string> items) : ReadOnlyKeyedValueCollection<string, string>(items)
    {
        protected override string GetKeyForItem(string item) => item;
    }

    private sealed class SelectedKeys(IEnumerable<string> items)
        : ReadOnlyKeyedValueCollection<string, string>(items, item => item)
    {
        protected override string GetKeyForItem(string item) => item;
    }
}

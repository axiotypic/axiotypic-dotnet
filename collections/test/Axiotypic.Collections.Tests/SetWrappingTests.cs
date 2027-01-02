// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// The name of the method decides whether a set is shared or copied. The declared type of the argument does not.
/// </summary>
public sealed class SetWrappingTests
{
    private static readonly StringComparer s_ignoreCase = StringComparer.OrdinalIgnoreCase;

    // Each holds "a" and ignores case. The custom set implements only ISet<T>.
    public static TheoryData<string> MutableSources => new("HashSet", "SortedSet", "ValueSet", "WrappedSet", "CustomSet");

    [Theory]
    [MemberData(nameof(MutableSources))]
    public void AWrapperSharesItemsAndTheComparer(string name)
    {
        var source = CreateSource(name);
        var wrapper = WrappedSet.Wrap(source);
        var view = wrapper.AsReadOnly();

        Assert.True(source.Add("b"));
        Assert.True(wrapper.Add("c"));

        Assert.Equal(["a", "b", "c"], wrapper.Order(StringComparer.Ordinal));
        Assert.Equal(["a", "b", "c"], view.Order(StringComparer.Ordinal));
        Assert.Equal(["a", "b", "c"], source.Order(StringComparer.Ordinal));
        Assert.Contains("A", (IReadOnlySet<string>)wrapper);
        Assert.Contains("A", view);
        Assert.False(wrapper.IsReadOnly);
    }

    [Theory]
    [InlineData("HashSet")]
    [InlineData("SortedSet")]
    [InlineData("ValueSet")]
    [InlineData("WrappedSet")]
    public void AReadOnlyWrapperSharesItemsAndTheComparer(string name)
    {
        var source = CreateSource(name);
        var view = ReadOnlyWrappedSet.Wrap((IReadOnlySet<string>)source);

        // A view implements only IReadOnlySet<T>.
        var viewOfAView = ReadOnlyWrappedSet.Wrap(view);

        Assert.True(source.Add("b"));

        Assert.Equal(["a", "b"], view.Order(StringComparer.Ordinal));
        Assert.True(view.Contains("B"));
        Assert.True(viewOfAView.Contains("B"));
    }

    [Theory]
    [MemberData(nameof(MutableSources))]
    public void ACopyIsIndependentAndUsesOnlyTheGivenComparer(string name)
    {
        // The same object passed as a set and as a sequence.
        Func<ISet<string>, IEqualityComparer<string>?, (ISet<string>?, IReadOnlySet<string>)>[] copies =
        [
            (source, comparer) => Mutable(WrappedSet.CreateRange(source, comparer)),
            (source, comparer) => Mutable(WrappedSet.CreateRange(source.AsEnumerable(), comparer)),
            (source, comparer) => (null, ReadOnlyWrappedSet.CreateRange(source, comparer)),
            (source, comparer) => (null, ReadOnlyWrappedSet.CreateRange(source.AsEnumerable(), comparer)),
        ];

        foreach (var copy in copies)
        {
            foreach (var comparer in new[] { null, StringComparer.Ordinal, s_ignoreCase })
            {
                var source = CreateSource(name);
                var (editable, items) = copy(source, comparer);

                Assert.True(source.Add("b"));
                Assert.Equal(["a"], items);
                Assert.Equal(comparer == s_ignoreCase, items.Contains("A"));

                if (editable is not null)
                {
                    Assert.True(editable.Add("c"));
                    Assert.False(source.Contains("c"));
                }
            }
        }

        static (ISet<string>?, IReadOnlySet<string>) Mutable(WrappedSet<string> set) => (set, set);
    }

    [Fact]
    public void ACopyOfAnArrayKeepsTheFirstOfEachGroupOfEqualItems()
    {
        string[] source = ["a", "A", "b"];
        var ordinal = WrappedSet.CreateRange(source);
        var ignoringCase = WrappedSet.CreateRange(source, s_ignoreCase);
        var readOnly = ReadOnlyWrappedSet.CreateRange(source, s_ignoreCase);
        source[0] = "changed";

        Assert.Equal(["A", "a", "b"], ordinal.Order(StringComparer.Ordinal));
        Assert.Equal(["a", "b"], ignoringCase.Order(StringComparer.Ordinal));
        Assert.Equal(["a", "b"], readOnly.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AnEmptyMutableCopyKeepsItsComparer()
    {
        var set = WrappedSet.CreateRange([], s_ignoreCase);

        Assert.True(set.Add("a"));
        Assert.False(set.Add("A"));
        Assert.Same(ReadOnlyWrappedSet<string>.Empty, ReadOnlyWrappedSet.CreateRange([], s_ignoreCase));
    }

    [Fact]
    public void AWrapperAroundAReadOnlySetRejectsChanges()
    {
        ISet<string>[] sources =
        [
            new ReadOnlyValueSet<string>(["a"]),
            ReadOnlyValueSet<string>.Empty,
            new System.Collections.ObjectModel.ReadOnlySet<string>(new HashSet<string> { "a" }),
        ];

        Action<WrappedSet<string>>[] changes =
        [
            set => set.Add("b"),
            set => ((ICollection<string>)set).Add("b"),
            set => set.Remove("a"),
            set => set.Clear(),
            set => set.UnionWith(["b"]),
            set => set.ExceptWith(["a"]),
            set => set.IntersectWith(["b"]),
            set => set.SymmetricExceptWith(["a"]),
        ];

        foreach (var source in sources)
        {
            string[] items = [.. source];
            var wrapper = WrappedSet.Wrap(source);
            Assert.True(wrapper.IsReadOnly);
            Assert.All(changes, change => Assert.Throws<NotSupportedException>(() => change(wrapper)));
            Assert.Equal(items, source);

            var copy = WrappedSet.CreateRange(source);
            Assert.False(copy.IsReadOnly);
            Assert.True(copy.Add("b"));
            Assert.Equal(items, source);
        }
    }

    [Fact]
    public void AWrapperAroundAReadOnlySetRejectsBulkChangesBeforeItReadsTheItems()
    {
        ISet<int>[] sources =
        [
            new ReadOnlyValueSet<int>([1]),
            new System.Collections.ObjectModel.ReadOnlySet<int>(new HashSet<int> { 1 }),
            WrappedSet.Wrap(new ReadOnlyValueSet<int>([1])),
        ];

        Action<WrappedSet<int>, IEnumerable<int>>[] changes =
        [
            (set, other) => set.UnionWith(other),
            (set, other) => set.ExceptWith(other),
            (set, other) => set.IntersectWith(other),
            (set, other) => set.SymmetricExceptWith(other),
        ];

        foreach (var source in sources)
        {
            var wrapper = WrappedSet.Wrap(source);
            Assert.All(changes, change => Assert.Throws<NotSupportedException>(() => change(wrapper, Unreadable())));
        }

        static IEnumerable<int> Unreadable()
        {
            Assert.Fail("The set read the items.");
            yield return 1;
        }
    }

    [Fact]
    public void AReadOnlyViewUsesTheSameMembershipRulesAsTheWrapper()
    {
        // The subclasses replace members of ISet<T> only, and inherit those of IReadOnlySet<T>.
        ISet<int>[] sources = [new AnyValueSet { 1 }, new AnyWrappedSet { 1 }, new AnyHashSet { 1 }];

        foreach (var source in sources)
        {
            var wrapper = WrappedSet.Wrap(source);
            Assert.Contains(42, (IReadOnlySet<int>)wrapper);
            Assert.Contains(42, wrapper.AsReadOnly());
        }
    }

    [Fact]
    public void AWrapperNeverCopiesAReadOnlyValueSet()
    {
        // The subclass still changes the storage that it handed over, which only a shared set can show.
        var storage = new HashSet<string>(s_ignoreCase) { "a" };
        var source = new CustomReadOnlyValueSet(storage);
        var wrapper = WrappedSet.Wrap(source);
        var view = ReadOnlyWrappedSet.Wrap(source);
        var copy = WrappedSet.CreateRange(source);

        storage.Add("b");

        Assert.Contains("B", (IReadOnlySet<string>)wrapper);
        Assert.True(view.Contains("B"));
        Assert.Equal(["a"], copy);
        Assert.DoesNotContain("A", (IReadOnlySet<string>)copy);
    }

    [Fact]
    public void ADerivedSetCopiesAReadOnlyValueSetAndKeepsItsComparer()
    {
        var source = new CustomReadOnlyValueSet(new(s_ignoreCase) { "a" });
        var set = new DerivedSet(source);

        Assert.False(set.Add("A"));
        Assert.True(set.Add("b"));
        Assert.True(set.Remove("a"));
        Assert.Equal(["b"], set);
        Assert.Equal(["a"], source);
    }

    [Fact]
    public void ADerivedSetSharesAnyOtherSetAndCopiesASequence()
    {
        var source = new HashSet<string>(s_ignoreCase) { "a" };
        var shared = new DerivedSet(source);
        var copied = new DerivedSet(source.AsEnumerable());
        source.Add("b");

        Assert.Contains("B", (IReadOnlySet<string>)shared);
        Assert.Equal(["a"], copied);
        Assert.DoesNotContain("A", (IReadOnlySet<string>)copied);
    }

    [Fact]
    public void MutableSetsCanBePassedAsReadOnlySets()
    {
        ValueSet<int> values = [1, 2];
        WrappedSet<int> wrapped = [1, 2];

        Check(values, values);
        Check(wrapped, wrapped);

        static void Check(IReadOnlySet<int> set, ISet<int> source)
        {
            var view = ReadOnlyWrappedSet.Wrap(set);
            Assert.True(source.Add(3));
            Assert.Equal(3, set.Count);
            Assert.Equal(3, view.Count);
            Assert.True(set.Contains(3));
            Assert.True(set.SetEquals([3, 2, 1]));
            Assert.True(set.IsSubsetOf([1, 2, 3]));
            Assert.False(set.IsProperSubsetOf([1, 2, 3]));
            Assert.True(set.IsSupersetOf([1]));
            Assert.True(set.IsProperSupersetOf([1]));
            Assert.True(set.Overlaps([3, 4]));
        }
    }

    [Fact]
    public void MutableSetsReadAndWriteTheSameJson()
    {
        Check<ValueSet<int>>();
        Check<WrappedSet<int>>();

        static void Check<TSet>() where TSet : ISet<int>
        {
            var set = JsonSerializer.Deserialize<TSet>("[1,2,2]");
            Assert.NotNull(set);
            Assert.Equal("[1,2]", JsonSerializer.Serialize(set));
            Assert.True(set.Add(3));
        }
    }

    [Theory]
    // Calls that chose between sharing and copying by the declared type no longer compile.
    [InlineData("new WrappedSet<int>(hashSet)", "CS0122")]
    [InlineData("new WrappedSet<int>(sequence)", "CS0122")]
    [InlineData("new WrappedSet<int>(array)", "CS0122")]
    [InlineData("new WrappedSet<int>(readOnlyValues)", "CS0122")]
    [InlineData("new ReadOnlyWrappedSet<int>(hashSet)", "CS0122")]
    [InlineData("new ReadOnlyWrappedSet<int>(sequence)", "CS0122")]
    [InlineData("new ReadOnlyWrappedSet<int>(values)", "CS0122")]
    [InlineData("WrappedSet.Create(hashSet)", "CS0411")]
    [InlineData("WrappedSet.Create<int>(hashSet)", "CS1503")]
    [InlineData("ReadOnlyWrappedSet.Create(hashSet)", "CS0411")]
    [InlineData("ReadOnlyWrappedSet.Create<int>(hashSet)", "CS1503")]
    // A mutable set now has both interfaces, as HashSet<T> does.
    [InlineData("Overloaded(values)", "CS0121")]
    [InlineData("Overloaded(wrapped)", "CS0121")]
    // A sequence has no storage to share.
    [InlineData("WrappedSet.Wrap(sequence)", "CS0411")]
    [InlineData("ReadOnlyWrappedSet.Wrap(sequence)", "CS0411")]
    // The replacements, and the calls that stay.
    [InlineData("WrappedSet.Wrap(hashSet)", null)]
    [InlineData("WrappedSet.Wrap(readOnlyValues)", null)]
    [InlineData("WrappedSet.CreateRange(hashSet, hashSet.Comparer)", null)]
    [InlineData("WrappedSet.CreateRange(sequence)", null)]
    [InlineData("WrappedSet.CreateRange(array, null)", null)]
    [InlineData("WrappedSet.Create(array)", null)]
    [InlineData("ReadOnlyWrappedSet.Wrap(hashSet)", null)]
    [InlineData("ReadOnlyWrappedSet.Wrap(values)", null)]
    [InlineData("ReadOnlyWrappedSet.Wrap(wrapped)", null)]
    [InlineData("ReadOnlyWrappedSet.CreateRange(values)", null)]
    [InlineData("Overloaded((IReadOnlySet<int>)values)", null)]
    [InlineData("(WrappedSet<int>)[1, 2]", null)]
    [InlineData("(ReadOnlyWrappedSet<int>)[1, 2]", null)]
    public void TheCompilerRejectsCallsThatDoNotNameTheOperation(string call, string? expected)
    {
        var source = $$"""
            using System.Collections.Generic;
            using Axiotypic.Collections.Generic;

            static class Example
            {
                static object Call(HashSet<int> hashSet, IEnumerable<int> sequence, int[] array, ValueSet<int> values,
                    WrappedSet<int> wrapped, ReadOnlyValueSet<int> readOnlyValues) => {{call}};

                static int Overloaded(ISet<int> set) => 1;
                static int Overloaded(IReadOnlySet<int> set) => 2;
            }
            """;
        var compilation = CSharpCompilation.Create("Example", [CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)],
            s_references.Value, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.Id);
        Assert.Equal(expected is null ? [] : [expected], errors);
    }

    // The runtime's own assemblies and this project's references, which include Axiotypic.Collections.
    private static readonly Lazy<MetadataReference[]> s_references = new(() =>
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path))
    ]);

    private static ISet<string> CreateSource(string name) => name switch
    {
        "HashSet" => new HashSet<string>(s_ignoreCase) { "a" },
        "SortedSet" => new SortedSet<string>(s_ignoreCase) { "a" },
        "ValueSet" => new CustomValueSet(new(s_ignoreCase) { "a" }),
        "WrappedSet" => WrappedSet.CreateRange(["a"], s_ignoreCase),
        "CustomSet" => new CustomSet(new(s_ignoreCase) { "a" }),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null)
    };

    private sealed class CustomValueSet(HashSet<string> set) : ValueSet<string>(set, CollectionOwnership.Transfer);

    private sealed class CustomReadOnlyValueSet(HashSet<string> set)
        : ReadOnlyValueSet<string>(set, CollectionOwnership.Transfer);

    private sealed class AnyValueSet : ValueSet<int>, ISet<int>
    {
        bool ICollection<int>.Contains(int item) => true;
    }

    private sealed class AnyWrappedSet : WrappedSet<int>, ISet<int>
    {
        bool ICollection<int>.Contains(int item) => true;
    }

    private sealed class AnyHashSet : HashSet<int>, ISet<int>
    {
        bool ICollection<int>.Contains(int item) => true;
    }

    private sealed class DerivedSet : WrappedSet<string>
    {
        public DerivedSet(ISet<string> set) : base(set)
        {
        }

        public DerivedSet(IEnumerable<string> items) : base(items)
        {
        }
    }

    private sealed class CustomSet(HashSet<string> items) : ISet<string>
    {
        public int Count => items.Count;
        public bool IsReadOnly => false;
        public bool Add(string item) => items.Add(item);
        void ICollection<string>.Add(string item) => items.Add(item);
        public void Clear() => items.Clear();
        public bool Contains(string item) => items.Contains(item);
        public void CopyTo(string[] array, int arrayIndex) => items.CopyTo(array, arrayIndex);
        public bool Remove(string item) => items.Remove(item);
        public void ExceptWith(IEnumerable<string> other) => items.ExceptWith(other);
        public void IntersectWith(IEnumerable<string> other) => items.IntersectWith(other);
        public void SymmetricExceptWith(IEnumerable<string> other) => items.SymmetricExceptWith(other);
        public void UnionWith(IEnumerable<string> other) => items.UnionWith(other);
        public bool IsProperSubsetOf(IEnumerable<string> other) => items.IsProperSubsetOf(other);
        public bool IsProperSupersetOf(IEnumerable<string> other) => items.IsProperSupersetOf(other);
        public bool IsSubsetOf(IEnumerable<string> other) => items.IsSubsetOf(other);
        public bool IsSupersetOf(IEnumerable<string> other) => items.IsSupersetOf(other);
        public bool Overlaps(IEnumerable<string> other) => items.Overlaps(other);
        public bool SetEquals(IEnumerable<string> other) => items.SetEquals(other);
        public IEnumerator<string> GetEnumerator() => items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

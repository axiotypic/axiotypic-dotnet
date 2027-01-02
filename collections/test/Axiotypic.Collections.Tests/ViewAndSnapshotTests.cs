// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using Axiotypic.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Axiotypic.Collections.Tests;

public class ViewAndSnapshotTests
{
    private static readonly MetadataReference[] s_references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path))
    ];

    [Fact]
    public void AListViewFollowsTheListAndASnapshotDoesNot()
    {
        List<int> first = [1];
        List<int> second = [2];
        foreach (var list in new ListCollection<List<int>>[] { [first], new ValueList<List<int>> { first } })
        {
            var snapshot = list.CreateSnapshot();
            var view = new ReadOnlyCollection<List<int>>(list);
            var frameworkView = ((IList<List<int>>)list).AsReadOnly();

            list.Add(second);
            Assert.Equal([first], snapshot);
            Assert.Equal([first, second], view);
            Assert.Equal([first, second], frameworkView);

            list[0] = second;
            Assert.Same(first, snapshot[0]);
            Assert.Same(second, view[0]);
            Assert.Same(second, frameworkView[0]);

            list.Clear();
            _ = Assert.Single(snapshot);
            Assert.Empty(view);
            Assert.Empty(frameworkView);
        }
    }

    [Fact]
    public void ADictionaryViewFollowsTheDictionaryAndASnapshotDoesNot()
    {
        List<int> first = [1];
        List<int> second = [2];
        var dictionary = new ValueDictionary<string, List<int>> { ["a"] = first };
        var snapshot = dictionary.CreateSnapshot();
        var view = new ReadOnlyDictionary<string, List<int>>(dictionary);
        var frameworkView = ((IDictionary<string, List<int>>)dictionary).AsReadOnly();

        dictionary["a"] = second;
        dictionary["b"] = first;
        Assert.Same(first, Assert.Single(snapshot).Value);
        foreach (var live in new[] { view, frameworkView })
        {
            Assert.Equal(2, live.Count);
            Assert.Same(second, live["a"]);
            Assert.Same(first, live["b"]);
        }

        dictionary.Clear();
        _ = Assert.Single(snapshot);
        Assert.Empty(view);
        Assert.Empty(frameworkView);
    }

    [Fact]
    public void ASetViewFollowsTheSetAndACopyDoesNot()
    {
        List<int> first = [1];
        List<int> second = [2];
        var wrapped = new WrappedSet<List<int>> { first };
        var values = new ValueSet<List<int>> { first };
        (ISet<List<int>> Source, IReadOnlySet<List<int>> View)[] pairs =
        [
            (wrapped, wrapped.AsReadOnly()),
            (wrapped, ((ISet<List<int>>)wrapped).AsReadOnly()),
            (values, values.AsReadOnly()), // The extension method of .NET. ValueSet<T> has no AsReadOnly of its own.
            (values, ((ISet<List<int>>)values).AsReadOnly()),
        ];
        foreach (var (source, view) in pairs)
        {
            var copy = new ReadOnlyValueSet<List<int>>(source);

            _ = source.Add(second);
            Assert.Same(first, Assert.Single(copy));
            Assert.Equal(2, view.Count);
            Assert.Contains(second, view);

            _ = source.Remove(second);
            Assert.Same(first, Assert.Single(view));
        }
    }

    [Fact]
    public void ASetViewKeepsTheComparerAndACopyUsesTheDefault()
    {
        var first = new string('a', 1);
        var second = new string('a', 1);
        var byReference = new WrappedSet<string>(new HashSet<string>(ReferenceEqualityComparer.Instance) { first, second });
        Assert.Equal(2, byReference.AsReadOnly().Count);
        Assert.Equal(["a"], new ReadOnlyValueSet<string>(byReference));

        var ignoreCase = new WrappedSet<string>(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a" });
        Assert.Contains("A", ignoreCase.AsReadOnly());
        IReadOnlySet<string> copy = new ReadOnlyValueSet<string>(ignoreCase);
        Assert.DoesNotContain("A", copy);
    }

    [Fact]
    public void ViewsAndSnapshotsShareReferenceItems()
    {
        List<int> item = [1];
        ListCollection<List<int>> list = [item];
        var dictionary = new ValueDictionary<string, List<int>> { ["a"] = item };
        var set = new WrappedSet<List<int>> { item };
        List<int>[] seen =
        [
            list.CreateSnapshot()[0],
            new ReadOnlyCollection<List<int>>(list)[0],
            dictionary.CreateSnapshot()["a"],
            new ReadOnlyDictionary<string, List<int>>(dictionary)["a"],
            new ReadOnlyValueSet<List<int>>(set).Single(),
            set.AsReadOnly().Single(),
        ];

        item.Add(2);

        Assert.All(seen, shared => Assert.Equal([1, 2], shared));
    }

    [Fact]
    public void ListViewsAndSnapshotsRejectWritesThroughInterfaces()
    {
        ListCollection<int> list = [1];
        var snapshot = list.CreateSnapshot();
        var view = new ReadOnlyCollection<int>(list);
        var frameworkView = ((IList<int>)list).AsReadOnly();
        foreach (var items in new IList[] { snapshot, view, frameworkView })
        {
            Assert.True(items.IsReadOnly);
            _ = Assert.Throws<NotSupportedException>(() => items[0] = 2);
            _ = Assert.Throws<NotSupportedException>(() => items.Add(2));
            _ = Assert.Throws<NotSupportedException>(() => items.Insert(0, 2));
            _ = Assert.Throws<NotSupportedException>(() => items.Remove(1));
            _ = Assert.Throws<NotSupportedException>(() => items.RemoveAt(0));
            _ = Assert.Throws<NotSupportedException>(items.Clear);
        }

        foreach (var items in new ICollection<int>[] { snapshot, view, frameworkView })
        {
            Assert.True(items.IsReadOnly);
            _ = Assert.Throws<NotSupportedException>(() => items.Add(2));
            _ = Assert.Throws<NotSupportedException>(() => items.Remove(1));
            _ = Assert.Throws<NotSupportedException>(items.Clear);
        }

        foreach (var items in new IList<int>[] { view, frameworkView })
        {
            _ = Assert.Throws<NotSupportedException>(() => items[0] = 2);
            _ = Assert.Throws<NotSupportedException>(() => items.Insert(0, 2));
            _ = Assert.Throws<NotSupportedException>(() => items.RemoveAt(0));
        }

        Assert.Equal([1], snapshot);
        Assert.Equal([1], list);
    }

    [Fact]
    public void DictionaryViewsAndSnapshotsRejectWritesThroughInterfaces()
    {
        var dictionary = new ValueDictionary<string, int> { ["a"] = 1 };
        IDictionary<string, int>[] published =
        [
            dictionary.CreateSnapshot(),
            new ReadOnlyDictionary<string, int>(dictionary),
            ((IDictionary<string, int>)dictionary).AsReadOnly(),
        ];
        foreach (var items in published)
        {
            Assert.True(items.IsReadOnly);
            _ = Assert.Throws<NotSupportedException>(() => items["a"] = 2);
            _ = Assert.Throws<NotSupportedException>(() => items.Add("b", 2));
            _ = Assert.Throws<NotSupportedException>(() => items.Add(new KeyValuePair<string, int>("b", 2)));
            _ = Assert.Throws<NotSupportedException>(() => items.Remove("a"));
            _ = Assert.Throws<NotSupportedException>(items.Clear);
        }

        Assert.Equal([new("a", 1)], dictionary);
    }

    [Fact]
    public void SetViewsOfferNoWayToWrite()
    {
        var wrapped = new WrappedSet<int> { 1 };
        object view = wrapped.AsReadOnly();
        Assert.False(view is ICollection<int>); // ISet<T> derives from this interface, which holds the other writes.

        foreach (var source in new ISet<int>[] { wrapped, new ValueSet<int> { 1 } })
        {
            ISet<int> items = source.AsReadOnly();
            Assert.True(items.IsReadOnly);
            _ = Assert.Throws<NotSupportedException>(() => items.Add(2));
            _ = Assert.Throws<NotSupportedException>(() => items.Remove(1));
            _ = Assert.Throws<NotSupportedException>(() => items.UnionWith([2]));
            _ = Assert.Throws<NotSupportedException>(items.Clear);
            Assert.Equal([1], source);
        }
    }

    // A call on the type itself must stay a snapshot when its caller is compiled again. If the library removed the
    // method, the same source would compile without a warning and return the live view of CollectionExtensions.
    [Theory]
    [InlineData("ListCollection<int>", "ListCollection", "ReadOnlyListCollection", true)]
    [InlineData("ValueList<int>", "ListCollection", "ReadOnlyListCollection", true)]
    [InlineData("IList<int>", "CollectionExtensions", "ReadOnlyCollection", false)]
    [InlineData("ValueDictionary<string, int>", "ValueDictionary", "ReadOnlyValueDictionary", true)]
    [InlineData("IDictionary<string, int>", "CollectionExtensions", "ReadOnlyDictionary", false)]
    [InlineData("WrappedSet<int>", "WrappedSet", "ReadOnlyWrappedSet", false)]
    [InlineData("ValueSet<int>", "CollectionExtensions", "ReadOnlySet", false)]
    [InlineData("ISet<int>", "CollectionExtensions", "ReadOnlySet", false)]
    public void ARecompiledCallBindsByDeclaredType(string declaredType, string declaringType, string returnType, bool warns)
    {
        var token = TestContext.Current.CancellationToken;
        var tree = CSharpSyntaxTree.ParseText($$"""
            using System.Collections.Generic;
            using Axiotypic.Collections.Generic;

            public static class Client
            {
                public static object Publish({{declaredType}} items) => items.AsReadOnly();
            }
            """, cancellationToken: token);
        var compilation = CSharpCompilation.Create("Client", [tree], s_references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var call = tree.GetRoot(token).DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
        var method = Assert.IsType<IMethodSymbol>(
            compilation.GetSemanticModel(tree).GetSymbolInfo(call, token).Symbol, exactMatch: false);

        Assert.Equal(declaringType, method.ContainingType.Name);
        Assert.Equal(returnType, method.ReturnType.Name);
        var problems = compilation.GetDiagnostics(token).Where(static d => d.Severity >= DiagnosticSeverity.Warning).ToArray();
        if (warns)
        {
            var warning = Assert.Single(problems);
            Assert.Equal("CS0618", warning.Id);
            Assert.Contains("CreateSnapshot()", warning.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }
        else
        {
            Assert.Empty(problems);
        }
    }
}

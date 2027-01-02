// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Testing;

namespace Axiotypic.Causal;

public sealed class DagLookupTests
{
    [Fact]
    public void AnIdFindsTheDeclaredHandleAndRespectsCase()
    {
        var builder = new DagBuilder();
        var lower = builder.AddObservedVariable("x");
        var upper = builder.AddLatentVariable("X");
        var composed = builder.AddObservedVariable("\u00e9");
        var decomposed = builder.AddLatentVariable("e\u0301");
        builder.AddArrow(upper, lower);
        var graph = builder.Build();

        foreach (var variable in new[] { lower, upper, composed, decomposed })
        {
            // A new string shows that the text decides, and the second lookup returns the same handle.
            var id = new string(variable.Id.AsSpan());
            Assert.Same(variable, graph.GetVariable(id));
            Assert.Same(variable, graph.GetVariable(id));
            Assert.True(graph.TryGetVariable(id, out var found));
            Assert.Same(variable, found);
        }

        Assert.Equal([upper], graph.Parents(graph.GetVariable("x")));
    }

    [Theory]
    [InlineData("y")]
    [InlineData("x ")]
    [InlineData("")]
    [InlineData(" ")]
    public void AMissingOrBlankIdIsNotFound(string id)
    {
        var builder = new DagBuilder();
        builder.AddObservedVariable("x");
        foreach (var graph in new[] { builder.Build(), new DagBuilder().Build() })
        {
            Assert.Throws<KeyNotFoundException>(() => graph.GetVariable(id));
            Assert.False(graph.TryGetVariable(id, out var variable));
            Assert.Null(variable);
        }
    }

    [Fact]
    public void TheErrorForAMissingIdDoesNotRepeatTheId()
    {
        const string id = "missing\nvariable";
        var error = Assert.Throws<KeyNotFoundException>(() => new DagBuilder().Build().GetVariable(id));
        Assert.DoesNotContain(id, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANullIdIsAnArgumentErrorAsInTheBuilder()
    {
        var graph = new DagBuilder().Build();
        Assert.Throws<ArgumentNullException>("id", () => graph.GetVariable(null!));
        Assert.Throws<ArgumentNullException>("id", () => graph.TryGetVariable(null!, out _));
    }

    [Fact]
    public void EachSnapshotFindsOnlyItsOwnVariables()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var first = builder.Build();
        Assert.False(first.TryGetVariable("b", out _));

        var discarded = builder.AddObservedVariable("b");
        builder.DiscardChanges();
        var b = builder.AddLatentVariable("b");
        builder.AddArrow(a, b);
        var second = builder.Build();

        // Both snapshots share the first declaration. The later one has the second b, not the discarded one.
        Assert.Same(a, first.GetVariable("a"));
        Assert.Same(a, second.GetVariable("a"));
        Assert.False(first.TryGetVariable("b", out _));
        Assert.Same(b, second.GetVariable("b"));
        Assert.NotSame(discarded, second.GetVariable("b"));
        Assert.Equal([b], second.Children(first.GetVariable("a")));
        Assert.Throws<ArgumentException>(() => first.Parents(second.GetVariable("b")));
    }

    [Fact]
    public void AForeignGraphWithTheSameIdHasItsOwnHandle()
    {
        var graph = Dagitty.Read("dag { X -> Y }").Graph;
        var foreign = Dagitty.Read("dag { X -> Y }").Graph;
        var variable = foreign.GetVariable("X");

        Assert.NotSame(graph.GetVariable("X"), variable);
        Assert.Throws<ArgumentException>(() => graph.Children(variable));
        Assert.Equal([graph.GetVariable("Y")], graph.Children(graph.GetVariable("X")));
    }

    [Fact]
    public void AnImportedGraphFindsQuotedAndLatentNames()
    {
        var document = Dagitty.Read("""dag { "prior attainment" [latent] x [exposure] X [outcome] "prior attainment" -> {x X} x -> X }""");
        var graph = document.Graph;

        Assert.Same(document.Treatments[0], graph.GetVariable("x"));
        Assert.Same(document.Outcomes[0], graph.GetVariable("X"));
        Assert.True(graph.GetVariable("prior attainment").IsLatent);
        Assert.False(graph.TryGetVariable("\"prior attainment\"", out _));
    }

    [Fact]
    public void ALargeImportedGraphBuildsItsIndexOnce()
    {
        // The largest number of variables that the reader accepts.
        const int count = 10_000;
        var text = new StringBuilder("dag {\n");
        for (var i = 0; i < count; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"v{i}\n");
        }

        var graph = Dagitty.Read(text.Append('}').ToString()).Graph;
        string[] ids = [.. graph.Variables.Select(variable => variable.Id)];
        Assert.Same(graph.Variables[^1], graph.GetVariable(ids[^1]));

        var before = AllocationCounter.Start();
        var found = 0;
        for (var i = 0; i < ids.Length; i++)
        {
            found += graph.TryGetVariable(ids[i], out var variable) && variable == graph.Variables[i] ? 1 : 0;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(count, found);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void ManyThreadsCanMakeTheFirstLookup()
    {
        const int threads = 8;
        const int variables = 200;
        var graphs = new Dag[100];
        for (var i = 0; i < graphs.Length; i++)
        {
            var builder = new DagBuilder();
            for (var j = 0; j < variables; j++)
            {
                builder.AddObservedVariable(j.ToString(CultureInfo.InvariantCulture));
            }

            graphs[i] = builder.Build();
        }

        // Release the threads together for each graph. The last variable is missing from an index that another thread
        // is still filling.
        using var barrier = new Barrier(threads);
        var wrong = 0;
        var workers = Enumerable.Range(0, threads).Select(_ => new Thread(() =>
        {
            foreach (var graph in graphs)
            {
                var last = graph.Variables[^1];
                barrier.SignalAndWait();
                DagVariable? found = null;
                // An error that leaves a thread ends the test process.
                if (Record.Exception(() => graph.TryGetVariable(last.Id, out found)) is not null || found != last)
                {
                    Interlocked.Increment(ref wrong);
                }
            }
        })).ToArray();
        Array.ForEach(workers, worker => worker.Start());
        Array.ForEach(workers, worker => worker.Join());

        Assert.Equal(0, wrong);
    }
}

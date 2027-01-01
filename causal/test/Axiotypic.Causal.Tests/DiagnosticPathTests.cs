// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Testing;

namespace Axiotypic.Causal;

/// <summary>What a diagnostic keeps of its path and arrows, and how a report shortens a long path.</summary>
public sealed class DiagnosticPathTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(500)]
    public void ALoopByIndexAllocatesNothingAfterTheFirstRead(int count)
    {
        foreach (var (path, arrows) in Readers(count))
        {
            Assert.Equal(count, path().Count);
            Assert.Equal(count - 1, arrows().Count);

            var before = AllocationCounter.Start();
            var linked = 0;
            for (var i = 0; i < arrows().Count; i++)
            {
                linked += (arrows()[i].From == path()[i] && arrows()[i].To == path()[i + 1])
                    || (arrows()[i].From == path()[i + 1] && arrows()[i].To == path()[i]) ? 1 : 0;
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(count - 1, linked);
            Assert.Equal(0, allocated);
            Assert.Same(path(), path());
            Assert.Same(arrows(), arrows());
        }
    }

    [Fact]
    public void ArrowsOfALongTrailPointFromParentToChildOnBothSidesOfTheFork()
    {
        const int count = 101;
        const int turn = 50;
        var graph = Chain(count, turn);
        var finding = OpenBackDoor(graph);

        Assert.Equal(graph.Variables, finding.Path);
        for (var i = 0; i < count - 1; i++)
        {
            var (near, far) = (graph.Variables[i], graph.Variables[i + 1]);
            var (from, to) = finding.Arrows[i];
            Assert.Equal(i < turn ? (far, near) : (near, far), (from, to));
            Assert.Contains(to, graph.Children(from));
        }
    }

    [Fact]
    public void AFindingWithoutAPathHasEmptyLists()
    {
        var builder = new DagBuilder();
        var treatment = builder.Observed("treatment");
        var outcome = builder.Observed("outcome");
        var question = builder.Build().TotalEffect(treatment, outcome);

        var adjustment = Assert.Single(question.Report.Diagnostics);
        Assert.Empty(adjustment.Path);
        Assert.Empty(adjustment.Arrows);
        Assert.Empty(adjustment.Arrows);
        var frontDoor = Assert.Single(question.CheckFrontDoor().Report.Diagnostics);
        Assert.Empty(frontDoor.Path);
        Assert.Empty(frontDoor.Arrows);
        Assert.Empty(frontDoor.Arrows);
    }

    [Fact]
    public void ACallerCannotChangeTheListsThatADiagnosticKeeps()
    {
        foreach (var (path, arrows) in Readers(4))
        {
            Refuses(path());
            Refuses(arrows());
        }

        Refuses(Chain(4, turn: 0).Arrows);

        static void Refuses<T>(IReadOnlyList<T> list)
        {
            Assert.IsNotType<T[]>(list);
            Assert.IsNotType<List<T>>(list);
            var writable = Assert.IsType<IList<T>>(list, exactMatch: false);
            Assert.Throws<NotSupportedException>(() => writable[0] = writable[1]);

            // Some read-only wrappers give out the array behind them as the object to lock. A list can also refuse to give one.
            object? root = null;
            _ = Record.Exception(() => root = ((ICollection)list).SyncRoot);
            Assert.False(root is T[] or List<T>, "SyncRoot gives a caller storage that it can change.");
        }
    }

    [Fact]
    public void ManyThreadsCanMakeTheFirstRead()
    {
        const int threads = 8;
        const int count = 60;
        var graph = Chain(count, turn: 0);
        var question = graph.TotalEffect(graph.Variables[0], graph.Variables[^1]);
        DagArrow[] expected = [.. graph.Arrows];
        var adjustment = Enumerable.Range(0, 100)
            .Select(_ => Assert.Single(question.CheckAdjustment(graph.Variables[30]).Report.Diagnostics)).ToArray();
        var frontDoor = Enumerable.Range(0, 100)
            .Select(_ => Assert.Single(question.CheckFrontDoor().Report.Diagnostics)).ToArray();

        // Release the threads together for each finding, so that several can find that there is no list yet.
        using var barrier = new Barrier(threads);
        var wrong = 0;
        var workers = Enumerable.Range(0, threads).Select(_ => new Thread(() =>
        {
            for (var i = 0; i < adjustment.Length; i++)
            {
                barrier.SignalAndWait();
                // An error that leaves a thread ends the test process.
                var same = false;
                var error = Record.Exception(() => same = adjustment[i].Arrows.SequenceEqual(expected)
                    && adjustment[i].Path.SequenceEqual(graph.Variables) && frontDoor[i].Arrows.SequenceEqual(expected));
                if (error is not null || !same)
                {
                    Interlocked.Increment(ref wrong);
                }
            }
        })).ToArray();
        Array.ForEach(workers, worker => worker.Start());
        Array.ForEach(workers, worker => worker.Join());

        Assert.Equal(0, wrong);
    }

    [Fact]
    public void WritingAReportDoesNotMakeItsFindingsKeepTheirPaths()
    {
        const int count = 1_000;
        var graph = Chain(count, turn: 0);
        var question = graph.TotalEffect(graph.Variables[0], graph.Variables[^1]);

        // A list of this length needs at least one reference for each variable, and only the first read makes it.
        var first = AllocationCounter.Allocated(() => Written(), static finding => finding.Path);
        var second = AllocationCounter.Allocated(() => Read(Written()), static finding => finding.Path);
        Assert.InRange(first, count * IntPtr.Size, long.MaxValue);
        Assert.Equal(0, second);

        AdjustmentDiagnostic Written()
        {
            var report = question.CheckAdjustment(graph.Variables[count / 2]).Report;
            Assert.Contains("not shown", report.ToString(), StringComparison.Ordinal);
            return Assert.Single(report.Diagnostics);
        }

        static AdjustmentDiagnostic Read(AdjustmentDiagnostic finding)
        {
            Assert.NotEmpty(finding.Path);
            return finding;
        }
    }

    [Theory]
    [InlineData(4, 4, "0 <- 1 <- 2 -> 3")]
    [InlineData(5, 4, "0 <- 1 <- (1 more variable not shown) -> 3 -> 4")]
    [InlineData(9, 5, "0 <- 1 <- 2 <- (4 more variables not shown) -> 7 -> 8")]
    [InlineData(9, 2, "0 <- (7 more variables not shown) -> 8")]
    [InlineData(9, 1, "0 <- (7 more variables not shown) -> 8")]
    [InlineData(2_002, 2, "0 <- (2000 more variables not shown) -> 2001")]
    public void ALongPathShowsBothEndsAndCountsTheRest(int count, int limit, string expected)
    {
        var fork = Chain(count, count / 2);
        var report = fork.TotalEffect(fork.Variables[0], fork.Variables[^1]).CheckAdjustment().Report;
        var content = report.ToContent(ContentOptions.Default with { MaxRows = limit });

        Assert.EndsWith($" Path: {expected}.", Assert.Single(content.Blocks.Skip(2).Cast<CalloutBlock>()).Text.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AReportShowsUpToTwentyVariablesOfAPathUnlessTheLimitIsRemoved()
    {
        foreach (var (count, isWhole) in new[] { (20, true), (21, false) })
        {
            var graph = Chain(count, turn: 0);
            var whole = $"Path: {string.Join(" -> ", graph.Variables.Select(variable => variable.Id))}.";
            var question = graph.TotalEffect(graph.Variables[0], graph.Variables[^1]);
            foreach (IContentSource report in new IContentSource[] { question.CheckAdjustment(graph.Variables[5]).Report, question.CheckFrontDoor().Report })
            {
                Assert.Equal(isWhole, TextContentWriter.Render(report).Contains(whole, StringComparison.Ordinal));
                Assert.Equal(!isWhole, TextContentWriter.Render(report)
                    .Contains(" -> 9 -> (1 more variable not shown) -> 11 -> ", StringComparison.Ordinal));
                var all = report.ToContent(ContentOptions.Default with { MaxRows = null });
                Assert.Contains(whole, TextContentWriter.Render(all), StringComparison.Ordinal);
            }
        }
    }

    /// <summary>One finding of each kind that can have a path, as functions that read its lists.</summary>
    private static IEnumerable<(Func<IReadOnlyList<DagVariable>> Path, Func<IReadOnlyList<DagArrow>> Arrows)> Readers(int count)
    {
        var chain = Chain(count, turn: 0);
        var question = chain.TotalEffect(chain.Variables[0], chain.Variables[^1]);
        var directed = Assert.Single(question.CheckAdjustment(chain.Variables[1]).Report.Diagnostics);
        var trail = OpenBackDoor(Chain(count, count / 2));
        var frontDoor = Assert.Single(question.CheckFrontDoor().Report.Diagnostics);
        return [(() => directed.Path, () => directed.Arrows), (() => trail.Path, () => trail.Arrows), (() => frontDoor.Path, () => frontDoor.Arrows)];
    }

    private static AdjustmentDiagnostic OpenBackDoor(Dag fork) =>
        Assert.Single(fork.TotalEffect(fork.Variables[0], fork.Variables[^1]).CheckAdjustment().Report.Diagnostics,
            finding => finding.Code == AdjustmentCode.OpenBackDoor);

    // The arrows before the turn point backward, toward the first variable.
    private static Dag Chain(int count, int turn)
    {
        var builder = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, count)
            .Select(i => builder.Observed(i.ToString(CultureInfo.InvariantCulture)))];
        for (var i = 1; i < count; i++)
        {
            _ = i <= turn ? builder.Arrow(variables[i], variables[i - 1]) : builder.Arrow(variables[i - 1], variables[i]);
        }

        return builder.Build();
    }
}

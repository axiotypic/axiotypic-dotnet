// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Content.Tests;

/// <summary>A writer from outside the library can release what it owns, whatever fails at the end of the document.</summary>
#pragma warning disable CA2000 // Each test disposes of its writer, or shows what happens when that fails.
public sealed class WriterCleanupTests
{
    /// <summary>What happens at the end, in order. A step after a failure that depends on it does not happen.</summary>
    [Theory]
    [InlineData("", "block end flush release close", null)]
    [InlineData("block", "block release close", "block")]
    [InlineData("end", "block end release close", "end")]
    [InlineData("flush", "block end flush release close", "flush")]
    [InlineData("release", "block end flush release close", "release")]
    [InlineData("close", "block end flush release close", "close")]
    [InlineData("block release", "block release close", "block")]
    [InlineData("end release", "block end release close", "end")]
    [InlineData("flush release", "block end flush release close", "flush")]
    [InlineData("release close", "block end flush release close", "release")]
    [InlineData("block close", "block release close", "block")]
    [InlineData("block release close", "block release close", "block")]
    [InlineData("end release close", "block end release close", "end")]
    [InlineData("flush release close", "block end flush release close", "flush")]
    public void AWriterReleasesWhatItOwnsOnceAndTheFirstErrorReachesTheCaller(string failures, string steps, string? error)
    {
        ArgumentNullException.ThrowIfNull(failures);
        ArgumentNullException.ThrowIfNull(steps);
        foreach (var closesOutput in new[] { true, false })
        {
            var log = new Log(failures.Split(' '));
            var writer = new OwningWriter(log) { CloseOutput = closesOutput };
            writer.WriteLine("pending");

            // An output that stays open cannot fail to close.
            var expected = error is "close" && !closesOutput ? null : error;
            Assert.Equal(expected, Record.Exception(writer.Dispose)?.Message);
            var done = closesOutput ? steps : steps.Replace(" close", "", StringComparison.Ordinal);
            Assert.Equal(done, string.Join(' ', log.Steps));

            // Nothing happens twice, and nothing fails twice.
            writer.Dispose();
            writer.Dispose();
            Assert.Equal(done, string.Join(' ', log.Steps));
        }
    }

    [Fact]
    public void TheFirstErrorKeepsThePlaceWhereItHappened()
    {
        var writer = new OwningWriter(new Log("block", "release", "close")) { CloseOutput = true };
        writer.WriteLine("pending");

        Assert.Contains("PlainWriter.WriteCore", Assert.Throws<IOException>(writer.Dispose).StackTrace, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDocumentHasEndedWhenAWriterReleasesWhatItOwns()
    {
        var log = new Log();
        OwningWriter? writer = null;
        var releases = 0;
        writer = new(log)
        {
            OnRelease = () =>
            {
                // Without this, a second release would start a third, and so on until the stack is full.
                if (++releases > 1)
                {
                    return;
                }

                writer!.Dispose();
                Assert.Throws<ObjectDisposedException>(() => writer.Write("late"));
            },
        };
        writer.WriteLine("pending");
        writer.Dispose();

        Assert.Equal(1, releases);
        Assert.Equal(["block", "end", "flush", "release"], log.Steps);
    }

    /// <summary>A step that ends the document again must not start the steps again.</summary>
    [Theory]
    [InlineData("block")]
    [InlineData("end")]
    [InlineData("flush")]
    [InlineData("release")]
    [InlineData("close")]
    public void DisposingOfAWriterInAnyOfItsStepsDoesNothing(string step)
    {
        var log = new Log();
        var writer = new OwningWriter(log) { CloseOutput = true };
        log.OnStep = name =>
        {
            // One nested call is enough, and a second would never end.
            if (name == step && log.Steps.Count(done => done == step) is 1)
            {
                writer.Dispose();
            }
        };
        writer.WriteLine("pending");
        writer.Dispose();

        Assert.Equal(["block", "end", "flush", "release", "close"], log.Steps);
    }

    /// <summary>A footer from <c>WriteEnd</c> is still part of the document.</summary>
    [Fact]
    public void AWriterCanStillWriteABlockAtTheEnd()
    {
        var log = new Log();
        OwningWriter? writer = null;
        writer = new(log) { OnEnd = () => writer!.WriteBlock(new CodeBlock("footer")) };
        writer.WriteLine("pending");
        writer.Dispose();

        Assert.Equal(["block", "block", "end", "flush", "release"], log.Steps);
    }

    /// <summary>A writer that was written before the method existed.</summary>
    [Fact]
    public void AWriterThatOwnsNothingNeedsNoMethodForIt()
    {
        var log = new Log("block");
        var writer = new PlainWriter(log) { CloseOutput = true };
        writer.WriteLine("pending");

        Assert.Equal("block", Assert.Throws<IOException>(writer.Dispose).Message);
        writer.Dispose();
        Assert.Equal(["block", "close"], log.Steps);
    }

    /// <summary>After an error the finalizer still runs, as the documentation says, so a derived class must allow for both calls.</summary>
    [Theory]
    [InlineData("", "True")]
    [InlineData("block", "True False")]
    public void AFinalizerRunsOnlyIfTheWriterFailedToEnd(string failure, string calls)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var made = new List<string>();
        End(made, failure);
        GC.Collect();
        GC.WaitForPendingFinalizers();

        Assert.Equal(calls, string.Join(' ', made));

        // The writer must be out of reach before the collection, so no variable of the test can hold it.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void End(List<string> calls, string failure)
        {
            var writer = new FinalizedWriter(calls, new Log(failure));
            writer.WriteLine("pending");
            Assert.Equal(failure.Length > 0, Record.Exception(writer.Dispose) is IOException);
        }
    }

    /// <summary>A report never disposes of its live writer, and nor does a section of it.</summary>
    [Fact]
    public void ASectionLeavesTheLiveWriterToItsOwner()
    {
        var log = new Log();
        var live = new OwningWriter(log);
        var report = new ContentReport("Study", live);
        using (var section = report.AddSection("A"))
        {
            section.WriteLine("a1");
        }

        Assert.DoesNotContain("release", log.Steps);
        live.Dispose();
        Assert.Equal(1, log.Steps.Count(step => step is "release"));
        Assert.Equal("# Study\n\n## A\n\na1\n", MarkdownContentWriter.Render(report));
    }

    [Theory]
    [InlineData("")]
    [InlineData("block")]
    [InlineData("end")]
    [InlineData("flush")]
    [InlineData("release")]
    public void ASectionWritesNothingToALiveWriterThatHasReleasedWhatItOwns(string failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var log = new Log();

        // The text that this writer leaves in its last line is not part of the document, and must not turn up later.
        OwningWriter? live = null;
        live = new(log) { OnEnd = () => live!.Write("left over") };
        var report = new ContentReport("Study", live);
        var section = report.AddSection("A");
        section.WriteLine("a1");
        log.Failures = [failure];
        Assert.Equal(failure.Length is 0 ? null : failure, Record.Exception(live.Dispose)?.Message);
        var steps = log.Steps.ToArray();
        Assert.Equal("release", steps[^1]);

        section.WriteLine("a2");
        section.WriteBlock(new CodeBlock("x"));
        section.Dispose();
        report.AddSection("B").WriteLine("b");

        Assert.Equal("# Study\n\n## A\n\na1\\\na2\n\n```\nx\n```\n\n## B\n\nb\n", MarkdownContentWriter.Render(report));
        Assert.Equal(steps, log.Steps);
    }

    /// <summary>What happened, in order, and what fails.</summary>
    private sealed class Log(params string[] failures)
    {
        public string[] Failures { get; set; } = failures;

        public List<string> Steps { get; } = [];

        public Action<string> OnStep { get; set; } = _ => { };

        public void Add(string step)
        {
            Steps.Add(step);
            OnStep(step);
            if (Failures.Contains(step))
            {
                throw new IOException(step);
            }
        }
    }

    private class PlainWriter(Log log) : ContentWriter(new Output(log), null)
    {
        protected Log Log => log;

        protected override void WriteCore(Block block) => log.Add("block");
    }

    private sealed class OwningWriter(Log log) : PlainWriter(log)
    {
        private readonly Resource _resource = new(log);

        public Action OnEnd { get; init; } = () => { };

        public Action OnRelease { get; init; } = () => { };

        protected override void WriteEnd()
        {
            OnEnd();
            Log.Add("end");
        }

        protected override void Dispose(bool disposing)
        {
            Assert.True(disposing);
            OnRelease();
            _resource.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class FinalizedWriter(List<string> calls, Log log) : PlainWriter(log)
    {
        ~FinalizedWriter() => Dispose(false);

        protected override void Dispose(bool disposing)
        {
            calls.Add(disposing.ToString());
            base.Dispose(disposing);
        }
    }

    private sealed class Resource(Log log) : IDisposable
    {
        public void Dispose() => log.Add("release");
    }

    private sealed class Output(Log log) : StringWriter
    {
        public override void Flush() => log.Add("flush");

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            log.Add("close");
        }
    }
}

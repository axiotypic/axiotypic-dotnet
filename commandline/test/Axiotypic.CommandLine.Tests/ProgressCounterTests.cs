// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine.Tests;

public sealed class ProgressCounterTests
{
    [Fact]
    public void A_report_replaces_the_count_and_an_increment_adds_to_it()
    {
        var counter = new ProgressCounter("Files", 20);
        Assert.Equal(new ProgressStep("Files", 0, 20), counter.Read());

        counter.Report(10);
        counter.Report(10);
        Assert.Equal(10, counter.Read().Completed);
        counter.Increment(2);
        counter.Increment();
        Assert.Equal(13, counter.Read().Completed);
        counter.Report(15);
        Assert.Equal(15, counter.Read().Completed);

        // Work that starts again, and a batch that has to be done once more.
        counter.Report(4);
        counter.Increment(-1);
        Assert.Equal(new ProgressStep("Files", 3, 20), counter.Read());
    }

    [Fact]
    public void A_method_that_takes_progress_reports_the_whole_count_each_time()
    {
        var counter = new ProgressCounter("Bytes");

        Copy([4, 4, 2], counter);

        Assert.Equal(10, counter.Read().Completed);

        static void Copy(int[] blocks, IProgress<long> progress)
        {
            var copied = 0L;
            foreach (var block in blocks)
            {
                copied += block;
                progress.Report(copied);
            }
        }
    }

    [Fact]
    public void A_total_can_be_unknown_and_become_known_later()
    {
        var counter = new ProgressCounter("");
        counter.Report(5);
        Assert.Null(counter.Total);
        Assert.Equal(new ProgressStep("", 5), counter.Read());

        counter.Total = 4;
        Assert.Equal(4, counter.Total);
        Assert.Equal(new ProgressStep("", 5, 4), counter.Read());

        counter.Total = 0;
        Assert.Equal(new ProgressStep("", 5, 0), counter.Read());

        counter.Total = null;
        Assert.Equal(new ProgressStep("", 5), counter.Read());
    }

    [Fact]
    public void A_wrong_argument_is_refused_and_changes_nothing()
    {
        Assert.Throws<ArgumentNullException>("name", () => new ProgressCounter(null!));
        Assert.Throws<ArgumentOutOfRangeException>("total", () => new ProgressCounter("Files", -1));
        var counter = new ProgressCounter("Files", 3);
        Assert.Throws<ArgumentOutOfRangeException>("value", () => counter.Total = -1);
        Assert.Equal(new ProgressStep("Files", 0, 3), counter.Read());
    }

    [Fact]
    public void A_step_that_was_read_does_not_change()
    {
        var counter = new ProgressCounter("Files", 3);
        var step = counter.Read();

        counter.Increment();
        counter.Total = 4;

        Assert.Equal(new ProgressStep("Files", 0, 3), step);
    }

    [Fact]
    public void Increments_from_several_threads_are_all_counted()
    {
        var counter = new ProgressCounter("Rows");

        Race(_ =>
        {
            for (var i = 0; i < 50_000; i++)
            {
                counter.Increment();
                counter.Increment(2);
            }
        });

        Assert.Equal(4 * 50_000 * 3, counter.Read().Completed);
    }

    [Fact]
    public void After_reports_from_several_threads_the_count_is_the_last_one_of_some_thread()
    {
        // Neither half of these numbers is the same in two threads, so a count made of two reports would show.
        var counter = new ProgressCounter("Rows");

        Race(thread =>
        {
            for (var i = 1; i <= 50_000; i++)
            {
                counter.Report(Number(thread, i));
            }
        });

        Assert.Contains(counter.Read().Completed, Enumerable.Range(0, 4).Select(thread => Number(thread, 50_000)));

        static long Number(int thread, int i) => ((thread + 1L) << 32) | (uint)((thread * 100_000) + i);
    }

    private static void Race(Action<int> work)
    {
        using var start = new Barrier(4);
        var threads = Enumerable.Range(0, 4).Select(thread => new Thread(() =>
        {
            start.SignalAndWait();
            work(thread);
        })).ToArray();
        Array.ForEach(threads, thread => thread.Start());
        Array.ForEach(threads, thread => thread.Join());
    }
}

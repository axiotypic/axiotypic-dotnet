// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes.Tests;

/// <summary>A thread that reads ahead. Only a run on Windows uses it, but these tests run on every system.</summary>
public sealed class ReadThreadTests
{
    [Fact]
    public async Task Everything_is_passed_on_in_order()
    {
        // The pattern does not fit into what is read at a time, so a part in the wrong place shows.
        byte[] bytes = [.. Enumerable.Range(0, (3 * ReadThread.BufferSize) + 1).Select(number => (byte)(number % 251))];
        using var source = new MemoryStream(bytes);
        await using var thread = new ReadThread(source, () => { });
        using var copy = new MemoryStream();

        await thread.Output.CopyToAsync(copy, TestContext.Current.CancellationToken);

        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task What_was_read_is_there_before_the_stream_ends()
    {
        using var source = new WaitingStream([1, 2, 3]);
        await using var thread = new ReadThread(source, source.Interrupt);
        var buffer = new byte[10];

        Assert.Equal(3, await thread.Output.ReadAsync(buffer, TestContext.Current.CancellationToken).AsTask().InTime());
    }

    // Otherwise a program that nobody listens to could fill the memory.
    [Fact]
    public async Task The_thread_stops_when_it_holds_enough()
    {
        using var source = new EndlessStream();
        await using (new ReadThread(source, () => { }))
        {
            await source.WaitUntilAsync(ReadThread.BufferSize);
            // The wait is for something that must not happen. On a slow machine this can only pass too easily.
            await Task.Delay(200, TestContext.Current.CancellationToken);

            Assert.InRange(source.Count, ReadThread.BufferSize, ReadThread.BufferSize + ReadThread.ReadSize);
        }
    }

    // The run disposes of the thread while it waits for the program, for room, or for nothing.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_thread_has_ended_after_the_disposal(bool waitsForRoom)
    {
        using Stream source = waitsForRoom ? new EndlessStream() : new WaitingStream([]);
        var interrupts = 0;
#pragma warning disable CA2000 // The test disposes of it below, with a limit.
        var thread = new ReadThread(source, () =>
#pragma warning restore CA2000
        {
            interrupts++;
            // The first one comes too early to end anything.
            if (interrupts > 1)
            {
                (source as WaitingStream)?.Interrupt();
            }
        });
        if (source is EndlessStream endless)
        {
            await endless.WaitUntilAsync(ReadThread.BufferSize);
        }

        await Task.Run(async () =>
        {
            await thread.DisposeAsync();
            return true;
        }).InTime();

        Assert.True(waitsForRoom || interrupts > 1);
        Assert.True(source is not WaitingStream waiting || waiting.HasEnded);
    }

    [Fact]
    public async Task An_exception_from_the_stream_comes_after_what_was_read()
    {
        var expected = new IOException("The pipe is broken.");
        using var source = new WaitingStream([1, 2, 3]) { Failure = expected };
        await using var thread = new ReadThread(source, () => { });
        source.Interrupt();
        var buffer = new byte[3];
        await thread.Output.ReadExactlyAsync(buffer, TestContext.Current.CancellationToken);

        Assert.Equal([1, 2, 3], buffer);
        Assert.Same(expected, await Assert.ThrowsAsync<IOException>(() => thread.Output.ReadAsync(buffer, TestContext.Current.CancellationToken).AsTask().InTime()));
    }

    [Fact]
    public async Task A_wait_for_the_output_can_be_canceled()
    {
        using var cancellation = new CancellationTokenSource();
        using var source = new WaitingStream([]);
        await using var thread = new ReadThread(source, source.Interrupt);
        var reading = thread.Output.ReadAsync(new byte[1], cancellation.Token).AsTask();

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading.InTime());
    }

    /// <summary>Gives its bytes, and then waits until it is interrupted.</summary>
    private sealed class WaitingStream(byte[] bytes) : MemoryStream(bytes)
    {
        private readonly ManualResetEventSlim _interrupted = new();

        public Exception? Failure { get; init; }

        public bool HasEnded { get; private set; }

        public void Interrupt() => _interrupted.Set();

        public override int Read(Span<byte> buffer)
        {
            if (base.Read(buffer) is > 0 and var count)
            {
                return count;
            }

            _interrupted.Wait(TimeSpan.FromMinutes(1));
            HasEnded = true;
            throw Failure ?? new OperationCanceledException();
        }

        protected override void Dispose(bool disposing)
        {
            _interrupted.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class EndlessStream : MemoryStream
    {
        private long _count;

        public long Count => Interlocked.Read(ref _count);

        public override int Read(Span<byte> buffer)
        {
            Interlocked.Add(ref _count, buffer.Length);
            return buffer.Length;
        }

        public async Task WaitUntilAsync(long count)
        {
            for (var i = 0; Count < count; i++)
            {
                Assert.True(i < 3_000, "The thread did not read enough in time.");
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }
        }
    }
}

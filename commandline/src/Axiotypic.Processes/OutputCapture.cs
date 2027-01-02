// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics;

namespace Axiotypic.Processes;

/// <summary>What a run does with a program's output.</summary>
internal abstract class OutputCapture<TResult>
    where TResult : ProcessResult
{
    private volatile bool _isClosed;

    public virtual bool IsCaptured => true;

    /// <summary>
    /// Whether a run that was stopped must throw if some of the output is missing, even if the program had succeeded.
    /// </summary>
    public virtual bool MustBeComplete => false;

    /// <summary>Whether nothing more is kept or passed on. It changes only under <see cref="Gate"/>.</summary>
    protected bool IsClosed => _isClosed;

    /// <summary>Guards what is kept.</summary>
    protected Lock Gate { get; } = new();

    /// <summary>
    /// Starts to read until the program, and everything else that holds its output, has closed it. An exception from either
    /// stream, or from a function of the caller's, ends the reading of both.
    /// </summary>
    /// <returns>
    /// The reading, which fails with the first exception at once. And its end, which never fails, and can come later: the
    /// other stream may be waiting for a function of the caller's.
    /// </returns>
    public virtual (Task Reading, Task End) StartReading(Process process, CancellationToken cancellationToken)
    {
        var both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task[] streams = [StartAsync(process.StandardOutput, isError: false, both.Token), StartAsync(process.StandardError, isError: true, both.Token)];
        var reading = ReadAllAsync(streams);
        return (reading, EndAsync(reading, streams, both));
    }

    /// <summary>Tells the capture that the run is about to stop the program.</summary>
    public virtual void BeginStop(TimeSpan gracePeriod)
    {
    }

    /// <summary>Tells a function of the caller's that is still busy to give up, if it has not been told yet.</summary>
    /// <returns>How long ago it was told, or <see langword="null"/> if none is busy or none can be told.</returns>
    public virtual TimeSpan? EndStop() => null;

    /// <summary>Whether an exception ended the reading only because the run was being stopped.</summary>
    public virtual bool IsGivenUp(Exception exception) => false;

    /// <summary>
    /// Ends the capture. A reading that cannot be ended may go on after the run. It must then not change the result, or
    /// pass on another line.
    /// </summary>
    public virtual void Close()
    {
        lock (Gate)
        {
            _isClosed = true;
        }
    }

    public abstract TResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete);

    /// <summary>Reads one stream until everything that holds it has closed it.</summary>
    protected abstract Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken);

    private static async Task ReadAllAsync(Task[] streams)
    {
        await foreach (var ended in Task.WhenEach(streams).ConfigureAwait(false))
        {
            await ended.ConfigureAwait(false);
        }
    }

    private static async Task EndAsync(Task reading, Task[] streams, CancellationTokenSource both)
    {
        using (both)
        {
            await reading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            // With one stream unread, the program can wait for ever to write to it and leave the other open.
            await both.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(streams).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    // On another thread, so that a caller's function that never returns cannot hold up the stop.
    private Task StartAsync(StreamReader reader, bool isError, CancellationToken cancellationToken) => Task.Run(
        async () =>
        {
            if (!OperatingSystem.IsWindows())
            {
                await ReadAsync(reader, isError, cancellationToken).ConfigureAwait(false);
                return;
            }

            var thread = ReadThread.Start(reader);
            await using (thread.ConfigureAwait(false))
            {
                using var output = new StreamReader(thread.Output, reader.CurrentEncoding, detectEncodingFromByteOrderMarks: true);
                await ReadAsync(output, isError, cancellationToken).ConfigureAwait(false);
            }
        },
        CancellationToken.None);
}

/// <summary>Keeps lines, and passes each to the caller.</summary>
internal sealed class LineCapture(ProcessCommand command) : OutputCapture<ProcessTextResult>
{
    private readonly Lock _turn = new();
    private readonly List<ProcessOutputLine> _lines = [];

    public override ProcessTextResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode, _lines) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete };

    protected override async Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken)
    {
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } text)
        {
            // The streams take turns, so that no two calls to the caller overlap.
            lock (_turn)
            {
                if (!TryPass(new ProcessOutputLine(text, isError)))
                {
                    return;
                }
            }
        }
    }

    private bool TryPass(ProcessOutputLine line)
    {
        if (IsClosed)
        {
            return false;
        }

        try
        {
            var kept = command.Redact is { } redact ? new ProcessOutputLine(redact(line.Content), line.StandardError) : line;
            lock (Gate)
            {
                if (IsClosed)
                {
                    return false;
                }

                _lines.Add(kept);
            }

            command.OnLine?.Invoke(kept);
            return true;
        }
        catch
        {
            // The other stream can already have a line that waits for its turn.
            Close();
            throw;
        }
    }
}

/// <summary>Keeps bytes.</summary>
internal sealed class ByteCapture(ProcessCommand command) : OutputCapture<ProcessBytesResult>
{
    private const int SpareLength = 4096;

    private readonly ArrayBufferWriter<byte> _output = new();
    private readonly ArrayBufferWriter<byte> _error = new();

    public override ProcessBytesResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode, _output.WrittenMemory, _error.WrittenMemory) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete, ErrorEncoding = command.Encoding };

    protected override async Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken)
    {
        var kept = isError ? _error : _output;
        // To get more room, a writer doubles all that it has. So once it is full, find out whether there is more to keep.
        var spare = new byte[SpareLength];
        while (true)
        {
            var isFull = kept.FreeCapacity is 0;
            // A reading that goes on after the run writes past the end of what the result has.
            var count = await reader.BaseStream.ReadAsync(isFull ? spare : kept.GetMemory(), cancellationToken).ConfigureAwait(false);
            if (count is 0)
            {
                return;
            }

            lock (Gate)
            {
                if (IsClosed)
                {
                    return;
                }

                if (isFull)
                {
                    kept.Write(spare.AsSpan(0, count));
                }
                else
                {
                    kept.Advance(count);
                }
            }
        }
    }
}

/// <summary>Leaves the output to the terminal.</summary>
internal sealed class NoCapture(ProcessCommand command) : OutputCapture<ProcessResult>
{
    public override bool IsCaptured => false;

    public override (Task Reading, Task End) StartReading(Process process, CancellationToken cancellationToken) => (Task.CompletedTask, Task.CompletedTask);

    public override ProcessResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete };

    protected override Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken) => Task.CompletedTask;
}

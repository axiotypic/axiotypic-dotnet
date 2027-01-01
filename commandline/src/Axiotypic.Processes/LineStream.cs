// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;

namespace Axiotypic.Processes;

/// <summary>Passes each line to the caller, waits until the caller has dealt with it, and keeps none.</summary>
/// <param name="command">The command, for its encoding and for what removes secrets.</param>
/// <param name="onLine">The caller's function.</param>
/// <param name="cancellationToken">The token of the run, which the function may use in place of the one that it gets.</param>
/// <param name="maxLineLength">The most bytes in a line that is sure to be passed on.</param>
#pragma warning disable CA1001 // Nothing asks the two fields for a wait handle, and a function that outlives the run still has the token.
internal sealed class LineStream(
    ProcessCommand command, Func<ProcessOutputLine, CancellationToken, ValueTask> onLine, CancellationToken cancellationToken, int maxLineLength = LineStream.MaxLineLength)
    : OutputCapture<ProcessResult>
#pragma warning restore CA1001
{
    /// <summary>The limit for every run. The documentation of <see cref="IProcessRunner.RunForEachLineAsync"/> names it.</summary>
    public const int MaxLineLength = 16 * 1024 * 1024;

    // The size that .NET gives the readers of a process.
    private const int BufferSize = 4096;

    // The streams take turns, so that no two calls to the caller overlap.
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly CancellationTokenSource _giveUp = new();

    private volatile OperationCanceledException? _givenUp;

    public override bool MustBeComplete => true;

    /// <summary>Gives the caller's function until the end of the grace period to deal with what is left.</summary>
    public override void BeginStop(TimeSpan gracePeriod) => _ = GiveUpAfterAsync(gracePeriod);

    public override bool IsGivenUp(Exception exception) => ReferenceEquals(exception, _givenUp);

    public override void Close()
    {
        base.Close();
        GiveUp();
    }

    public override ProcessResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete };

    protected override async Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken)
    {
        // The other stream could not be read, or the run is over.
        using var ending = cancellationToken.UnsafeRegister(static capture => ((LineStream)capture!).GiveUp(), this);
        var limited = new LimitedStream(reader.BaseStream, maxLineLength + BufferSize, () => TooLong(isError));
        // Like the reader that it replaces, it can switch encodings at a byte order mark.
        using var lines = new StreamReader(limited, command.Encoding, detectEncodingFromByteOrderMarks: true, BufferSize);
        while (true)
        {
            limited.Restart();
            if (await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false) is not { } text)
            {
                return;
            }

            await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!await TryPassAsync(new ProcessOutputLine(text, isError)).ConfigureAwait(false))
                {
                    return;
                }
            }
            finally
            {
                _ = _turn.Release();
            }
        }
    }

    private async ValueTask<bool> TryPassAsync(ProcessOutputLine line)
    {
        // The call for the other stream has failed. That stream's exception is the one to report.
        if (IsClosed)
        {
            return false;
        }

        try
        {
            _giveUp.Token.ThrowIfCancellationRequested();
            var passed = command.Redact is { } redact ? new ProcessOutputLine(redact(line.Content), line.StandardError) : line;
            await onLine(passed, _giveUp.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            // This is the answer to a request to stop, and not a failure.
            if (exception is OperationCanceledException canceled && (_giveUp.IsCancellationRequested || cancellationToken.IsCancellationRequested))
            {
                _givenUp = canceled;
            }

            // The other stream can already have a line that waits for its turn.
            Close();
            throw;
        }
    }

    private async Task GiveUpAfterAsync(TimeSpan delay)
    {
        await Task.Delay(delay, _giveUp.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        GiveUp();
    }

    // Nothing waits for what the caller registered with the token. It could block or throw.
    private void GiveUp() => _ = _giveUp.CancelAsync();

    private InvalidDataException TooLong(bool isError) => new(string.Create(
        CultureInfo.InvariantCulture,
        $"'{command.Program}' wrote a line of more than {maxLineLength} bytes to its standard {(isError ? "error" : "output")}."));

    /// <summary>Refuses to read on when too much has been read since the last line. It leaves the inner stream open.</summary>
    private sealed class LimitedStream(Stream inner, int limit, Func<Exception> fail) : Stream
    {
        private long _count;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <summary>Starts to count from zero, for the next line.</summary>
        public void Restart() => _count = 0;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            // Had these bytes held the end of the line, the reader would not ask for more.
            if (_count > limit)
            {
                throw fail();
            }

            var count = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            _count += count;
            return count;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;

namespace Axiotypic.Processes;

/// <summary>Passes each line to the caller, waits until the caller has dealt with it, and keeps none.</summary>
/// <param name="command">The command, for its encoding and for what removes secrets.</param>
/// <param name="onLine">The caller's function.</param>
/// <param name="cancellationToken">The token of the run, which the function may use in place of the one that it gets.</param>
/// <param name="maxLineLength">The most characters in a line that is passed on.</param>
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

    // UTF-8 and UTF-16 need fewer bytes for a character, and UTF-32 needs this many.
    private const int MaxBytesPerCharacter = 4;

    // The streams take turns, so that no two calls to the caller overlap.
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly CancellationTokenSource _giveUp = new();

    private volatile OperationCanceledException? _givenUp;

    // When the function was told to give up, or zero.
    private long _toldAt;

    public override bool MustBeComplete => true;

    /// <summary>Gives the caller's function until the end of the grace period to deal with what is left.</summary>
    public override void BeginStop(TimeSpan gracePeriod) => _ = GiveUpAfterAsync(gracePeriod);

    public override TimeSpan? EndStop()
    {
        // This comes first, so that no call starts after the look.
        GiveUp();
        return _turn.CurrentCount is 0 ? Stopwatch.GetElapsedTime(Interlocked.Read(ref _toldAt)) : null;
    }

    public override bool IsGivenUp(Exception exception) => ReferenceEquals(exception, _givenUp);

    public override void Close()
    {
        base.Close();
        GiveUp();
    }

    public override ProcessResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete };

    /// <summary>Waits until no call is going on. Only a test needs this, to see what a call did after the run.</summary>
    internal Task WaitForTurnAsync(CancellationToken cancellationToken) => _turn.WaitAsync(cancellationToken);

    protected override async Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken)
    {
        // The other stream could not be read, or the run is over.
        using var ending = cancellationToken.UnsafeRegister(static capture => ((LineStream)capture!).GiveUp(), this);
        // This keeps a line that never ends from filling the memory. It counts bytes, so it cannot be exact.
        var limited = new LimitedStream(reader.BaseStream, ((long)maxLineLength * MaxBytesPerCharacter) + BufferSize, () => TooLong(isError));
        // Like the reader that it replaces, it can switch encodings at a byte order mark.
        using var lines = new StreamReader(limited, command.Encoding, detectEncodingFromByteOrderMarks: true, BufferSize);
        while (true)
        {
            limited.Restart();
            if (await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false) is not { } text)
            {
                return;
            }

            if (text.Length > maxLineLength)
            {
                throw TooLong(isError);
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
            // Removing a secret can take until after the run, when the caller expects no more calls.
            _giveUp.Token.ThrowIfCancellationRequested();
            await onLine(passed, _giveUp.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException canceled && IsAnswer(canceled))
            {
                _givenUp = canceled;
            }

            // The other stream can already have a line that waits for its turn.
            Close();
            throw;
        }
    }

    /// <summary>Whether an exception is the answer to a request to stop, and not a failure of the caller's own.</summary>
    /// <remarks>
    /// Once the function has been told to give up, any token will do, because it can have combined the one that it got with
    /// another. Before that, only the token of the run shows that the function stopped because of the run.
    /// </remarks>
    private bool IsAnswer(OperationCanceledException exception) =>
        _giveUp.IsCancellationRequested || (cancellationToken.IsCancellationRequested && exception.CancellationToken == cancellationToken);

    private async Task GiveUpAfterAsync(TimeSpan delay)
    {
        await Task.Delay(delay, _giveUp.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        GiveUp();
    }

    private void GiveUp()
    {
        _ = Interlocked.CompareExchange(ref _toldAt, Stopwatch.GetTimestamp(), 0);
        // Nothing waits for what the caller registered with the token. It could block or throw.
        _ = _giveUp.CancelAsync();
    }

    private InvalidDataException TooLong(bool isError) => new(string.Create(
        CultureInfo.InvariantCulture,
        $"'{command.Program}' wrote a line of more than {maxLineLength} characters to its standard {(isError ? "error" : "output")}."));

    /// <summary>Refuses to read on when too much has been read since the last line. It leaves the inner stream open.</summary>
    private sealed class LimitedStream(Stream inner, long limit, Func<Exception> fail) : Stream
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

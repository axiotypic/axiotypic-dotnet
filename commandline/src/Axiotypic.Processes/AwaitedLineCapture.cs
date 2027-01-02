// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes;

/// <summary>Keeps lines, passes each to the caller and waits until the caller has dealt with it.</summary>
/// <remarks>
/// <see cref="LineCapture"/> does the same for a synchronous function. It takes turns with a lock. A lock cannot be held
/// during an await, and waiting for a turn here takes several times as long when a program writes to both streams at once.
/// </remarks>
/// <param name="command">The command, for what removes secrets.</param>
/// <param name="onLineAsync">The caller's function.</param>
/// <param name="cancellationToken">The token of the run, which the function may use in place of the one that it gets.</param>
#pragma warning disable CA1001 // Nothing asks the field for a wait handle, and the function can give up after the run.
internal sealed class AwaitedLineCapture(
    ProcessCommand command, Func<ProcessOutputLine, CancellationToken, ValueTask> onLineAsync, CancellationToken cancellationToken)
    : AwaitedCapture<ProcessTextResult>(cancellationToken)
#pragma warning restore CA1001
{
    private readonly List<ProcessOutputLine> _lines = [];

    private readonly CancellationTokenSource _stop = new();

    private volatile bool _hasMissedLine;

    public override bool HasMissedLine => _hasMissedLine;

    public override CancellationToken StopToken => _stop.Token;

    public override ProcessTextResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode, _lines) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete };

    protected override async Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken)
    {
        // The other stream could not be read, or the run is over.
        using var ending = GiveUpWith(cancellationToken);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } text)
        {
            // This line has been read, so it is kept even if the other stream can no longer be read.
            await Turn.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (!await TryPassAsync(new ProcessOutputLine(text, isError)).ConfigureAwait(false))
                {
                    return;
                }
            }
            finally
            {
                _ = Turn.Release();
            }
        }
    }

    private async ValueTask<bool> TryPassAsync(ProcessOutputLine line)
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

            await PassAsync(kept).ConfigureAwait(false);
            return true;
        }
        catch
        {
            // The other stream can already have a line that waits for its turn.
            Close();
            throw;
        }
    }

    /// <summary>Waits for the function to deal with a line. Once it has given up, later lines are only kept.</summary>
    private async ValueTask PassAsync(ProcessOutputLine line)
    {
        if (GiveUpToken.IsCancellationRequested)
        {
            _hasMissedLine = true;
            return;
        }

        try
        {
            await CallAsync(onLineAsync, line).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (IsAnswer(exception, hasToken: true))
        {
            _hasMissedLine = true;
            // The function can have used the token of the run, and have given up before it was told. Something else that the
            // caller registered with that token can keep the run from hearing of the cancellation, so tell the run too.
            GiveUp();
            _ = _stop.CancelAsync();
        }
    }
}

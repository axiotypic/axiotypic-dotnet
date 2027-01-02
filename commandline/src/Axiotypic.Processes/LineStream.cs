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
internal sealed class LineStream(
    ProcessCommand command, Func<ProcessOutputLine, CancellationToken, ValueTask> onLine, CancellationToken cancellationToken, int maxLineLength = LineStream.MaxLineLength)
    : AwaitedCapture<ProcessResult>(cancellationToken)
{
    /// <summary>The limit for every run. The documentation of <see cref="IProcessRunner.RunForEachLineAsync"/> names it.</summary>
    public const int MaxLineLength = 16 * 1024 * 1024;

    private volatile OperationCanceledException? _givenUp;

    public override bool MustBeComplete => true;

    public override bool IsGivenUp(Exception exception) => ReferenceEquals(exception, _givenUp);

    public override ProcessResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete };

    /// <summary>Waits until no call is going on. Only a test needs this, to see what a call did after the run.</summary>
    internal Task WaitForTurnAsync(CancellationToken cancellationToken) => Turn.WaitAsync(cancellationToken);

    protected override async Task ReadAsync(StreamReader reader, bool isError, CancellationToken cancellationToken)
    {
        // The other stream could not be read, or the run is over.
        using var ending = GiveUpWith(cancellationToken);
        using var lines = new LineReader(reader.BaseStream, command.Encoding, maxLineLength, () => TooLong(isError));
        while (await lines.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } text)
        {
            await Turn.WaitAsync(cancellationToken).ConfigureAwait(false);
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
        // The call for the other stream has failed. That stream's exception is the one to report.
        if (IsClosed)
        {
            return false;
        }

        var hasToken = false;
        try
        {
            GiveUpToken.ThrowIfCancellationRequested();
            var passed = command.Redact is { } redact ? new ProcessOutputLine(redact(line.Content), line.StandardError) : line;
            // Removing a secret can take until after the run, when the caller expects no more calls.
            GiveUpToken.ThrowIfCancellationRequested();
            hasToken = true;
            await onLine(passed, GiveUpToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException canceled && IsAnswer(canceled, hasToken))
            {
                _givenUp = canceled;
            }

            // The other stream can already have a line that waits for its turn.
            Close();
            throw;
        }
    }

    private InvalidDataException TooLong(bool isError) => new(string.Create(
        CultureInfo.InvariantCulture,
        $"'{command.Program}' wrote a line of more than {maxLineLength} characters to its standard {(isError ? "error" : "output")}."));
}

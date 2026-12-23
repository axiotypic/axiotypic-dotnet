// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Processes;

/// <summary>What a run does with a program's output.</summary>
internal abstract class OutputCapture<TResult>
    where TResult : ProcessResult
{
    public virtual bool IsCaptured => true;

    /// <summary>Whether the reading waits for a function of the caller's.</summary>
    public virtual bool IsCallerBusy => false;

    /// <summary>Ends when a function of the caller's throws, and gives the exception.</summary>
    public virtual Task<Exception> CallerFailure { get; } = new TaskCompletionSource<Exception>().Task;

    /// <summary>Reads until the program, and everything else that holds its output, has closed it.</summary>
    public abstract Task ReadAsync(Process process, CancellationToken cancellationToken);

    /// <summary>
    /// Ends the capture. A reading that cannot be ended may go on after the run. It must then not change the result, or
    /// pass on another line.
    /// </summary>
    public abstract void Close();

    public abstract TResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete);
}

/// <summary>Keeps lines, and passes each to the caller.</summary>
internal sealed class LineCapture(ProcessCommand command) : OutputCapture<ProcessTextResult>
{
    private readonly Lock _gate = new();
    private readonly List<ProcessOutputLine> _lines = [];
    private readonly TaskCompletionSource<Exception> _callerFailure = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _isClosed;
    private volatile bool _isCallerBusy;

    public override bool IsCallerBusy => _isCallerBusy;

    public override Task<Exception> CallerFailure => _callerFailure.Task;

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The run throws whatever the caller's function threw.")]
    public override async Task ReadAsync(Process process, CancellationToken cancellationToken)
    {
        await foreach (var line in process.ReadAllLinesAsync(cancellationToken).ConfigureAwait(false))
        {
            // Read on without the caller, because only the end of the output shows that nothing holds it open.
            if (_callerFailure.Task.IsCompleted)
            {
                continue;
            }

            _isCallerBusy = true;
            try
            {
                var kept = command.Redact is { } redact ? new ProcessOutputLine(redact(line.Content), line.StandardError) : line;
                lock (_gate)
                {
                    if (_isClosed)
                    {
                        return;
                    }

                    _lines.Add(kept);
                }

                command.OnLine?.Invoke(kept);
                _isCallerBusy = false;
            }
            catch (Exception exception)
            {
                _isCallerBusy = false;
                _callerFailure.SetResult(exception);
            }
        }
    }

    public override void Close()
    {
        lock (_gate)
        {
            _isClosed = true;
        }
    }

    public override ProcessTextResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode, _lines) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete };
}

/// <summary>Keeps bytes.</summary>
internal sealed class ByteCapture(ProcessCommand command) : OutputCapture<ProcessBytesResult>
{
    private const int BufferSize = 81_920;

    private readonly Lock _gate = new();
    private readonly ArrayBufferWriter<byte> _output = new();
    private readonly ArrayBufferWriter<byte> _error = new();
    private bool _isClosed;

    public override Task ReadAsync(Process process, CancellationToken cancellationToken) => Task.WhenAll(
        CopyAsync(process.StandardOutput.BaseStream, _output, cancellationToken),
        CopyAsync(process.StandardError.BaseStream, _error, cancellationToken));

    public override void Close()
    {
        lock (_gate)
        {
            _isClosed = true;
        }
    }

    public override ProcessBytesResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode, _output.WrittenMemory, _error.WrittenMemory) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete, ErrorEncoding = command.Encoding };

    private async Task CopyAsync(Stream source, ArrayBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var buffer = new byte[BufferSize];
        while (await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) is > 0 and var count)
        {
            lock (_gate)
            {
                if (_isClosed)
                {
                    return;
                }

                destination.Write(buffer.AsSpan(0, count));
            }
        }
    }
}

/// <summary>Leaves the output to the terminal.</summary>
internal sealed class NoCapture(ProcessCommand command) : OutputCapture<ProcessResult>
{
    public override bool IsCaptured => false;

    public override Task ReadAsync(Process process, CancellationToken cancellationToken) => Task.CompletedTask;

    public override void Close()
    {
    }

    public override ProcessResult CreateResult(int exitCode, bool isStopIncomplete, bool isOutputIncomplete) =>
        new(command.Program, exitCode) { IsStopIncomplete = isStopIncomplete, IsOutputIncomplete = isOutputIncomplete };
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine.Tests;

/// <summary>
/// Blocks in the first write of a text that starts in a given way, as a console does while its reader has paused. Release it
/// even if the test fails. It also gives up by itself, so that a failure cannot leave a thread behind.
/// </summary>
internal sealed class BlockingWriter : StringWriter
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(60);
    private readonly Lock _gate = new();
    private readonly List<string> _lines = [];
    private volatile bool _isDisposed;
    private volatile bool _wasUsedAfterDisposal;

    /// <summary>How the text starts. Set it before the run.</summary>
    public string Blocks { get; set; } = "";

    /// <summary>Ends when the write has begun to block.</summary>
    public TaskCompletionSource Blocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets the write go on.</summary>
    public ManualResetEventSlim Release { get; } = new();

    /// <summary>Ends when the write that blocked has ended.</summary>
    public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether a write began after the writer was disposed.</summary>
    public bool WasUsedAfterDisposal => _wasUsedAfterDisposal;

    /// <summary>What each write was given, in order.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_gate)
            {
                return [.. _lines];
            }
        }
    }

    public override void Write(string? value) => Add(value);

    public override void WriteLine(string? value) => Add(value);

    public override void Write(ReadOnlySpan<char> buffer) => Add(buffer.ToString());

    public override void WriteLine(ReadOnlySpan<char> buffer) => Add(buffer.ToString());

    // The event stays usable, because the write that blocks can still be waiting for it.
    protected override void Dispose(bool disposing)
    {
        _isDisposed = true;
        base.Dispose(disposing);
    }

    private void Add(string? value)
    {
        _wasUsedAfterDisposal |= _isDisposed;
        lock (_gate)
        {
            _lines.Add(value ?? "");
        }

        if (value?.StartsWith(Blocks, StringComparison.Ordinal) == true && Blocked.TrySetResult())
        {
            Release.Wait(s_limit);
            Ended.SetResult();
        }
    }
}

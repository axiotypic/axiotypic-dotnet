// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;

namespace Axiotypic.CommandLine;

/// <summary>What one run is given, and what <see cref="ObservedAction"/> sees of it.</summary>
internal sealed class RunConfiguration : InvocationConfiguration
{
    // A result writer gets the output, not the parsed command. Keep the run with the action across awaits,
    // without wrapping Console.Out or changing how results detect a terminal.
    private static readonly AsyncLocal<RunConfiguration?> s_current = new();
    private readonly Lock _gate = new();
    private ProgressDisplay? _display;
    private bool _finished;

    /// <summary>
    /// The writer that the runner was given, behind the one that the command gets. Only this can be the console's own writer,
    /// so use it to look for a terminal. A display draws on it.
    /// </summary>
    public required TextWriter RawError
    {
        get;
        init
        {
            field = value;
#pragma warning disable CA2000 // It owns nothing. The writer behind it belongs to the caller.
            Error = TextWriter.Synchronized(new CommandErrorWriter(this, value));
#pragma warning restore CA2000
        }
    }

    /// <summary>How long the command has to end after a cancellation.</summary>
    public required TimeSpan CancellationTimeout { get; init; }

    /// <summary>The clock for the cancellation notice and the limit on waiting.</summary>
    public required TimeProvider Clock { get; init; }

    /// <summary>The token that the caller gave. A signal does not cancel it.</summary>
    public required CancellationToken CallerToken { get; init; }

    /// <summary>
    /// Ends when System.CommandLine has a task to wait for. If a signal came before that, a second one would end the
    /// process. The action then starts on another thread, because it can block, and the run has to go on.
    /// </summary>
    public TaskCompletionSource HasTask { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Whether a validator failed and the user asked for help, the version or completion. That still works, but no action of
    /// the tool may run before it.
    /// </summary>
    public bool SkipsPrecedingActions { get; set; }

    /// <summary>The token that the command got. A signal cancels it, and so does the caller's.</summary>
    public CancellationToken Token { get; set; }

    /// <summary>The command, unless its action is synchronous.</summary>
    public Task<int>? Command { get; set; }

    /// <summary>
    /// Ends when the command has ended, which gives <see langword="true"/>, or when it or an option before it has had its
    /// time after a cancellation, which gives <see langword="false"/>. Nothing else may decide that, because the action can
    /// still end at any moment.
    /// </summary>
    public TaskCompletionSource<bool> IsOver { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether a signal canceled the command, and not the caller.</summary>
    public bool HasSignal { get; set; }

    public Task<int> InvokeAsync(ParseResult parsed)
    {
        var previous = s_current.Value;
        try
        {
            s_current.Value = this;
            return parsed.InvokeAsync(this, CallerToken);
        }
        finally
        {
            s_current.Value = previous;
        }
    }

    public static void BeforeResult(TextWriter output)
    {
        if (s_current.Value is { } run && ReferenceEquals(run.Output, output))
        {
            run.StopProgress();
        }
    }

    /// <summary>Writes what a command sends to its standard error, above the counts if there are any.</summary>
    public void WriteError(string? text, bool endsLine)
    {
        ProgressDisplay? display;
        lock (_gate)
        {
            display = _display;
        }

        // Write outside the lock, so that a write that takes long does not hold up the end of the run.
        if (display is not null)
        {
            display.Write(text, endsLine);
        }
        else if (endsLine)
        {
            RawError.WriteLine(text);
        }
        else
        {
            RawError.Write(text);
        }
    }

    public void StartProgress(ProgressDisplay display)
    {
        lock (_gate)
        {
            if (_display is not null)
            {
                throw new InvalidOperationException("This command already has a progress display.");
            }

            if (!_finished)
            {
                _display = display;
                display.Begin();
            }
        }
    }

    public void StopProgress(ProgressDisplay? display = null, bool finished = false)
    {
        lock (_gate)
        {
            _finished |= finished;
            if (display is null || display == _display)
            {
                _display?.Stop();
                _display = null;
            }
        }
    }
}

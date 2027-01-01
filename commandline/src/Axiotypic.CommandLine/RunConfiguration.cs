// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>What one run is given, and what <see cref="ObservedAction"/> sees of it.</summary>
internal sealed class RunConfiguration : InvocationConfiguration
{
    // A result writer gets the output, not the parsed command. Keep the run with the action across awaits,
    // without wrapping Console.Out or changing how results detect a terminal.
    private static readonly AsyncLocal<RunConfiguration?> s_current = new();

    /// <summary>
    /// How long the last message has after a cancellation, once the thread that writes it runs. A writer that is only slow takes
    /// far less.
    /// </summary>
    private static readonly TimeSpan s_lastMessageLimit = TimeSpan.FromSeconds(1);

    private readonly Lock _gate = new();
    private readonly Queue<Task> _writes = new();
    private ProgressDisplay? _display;
    private bool _finished;

    // Ends when the thread that writes has begun to run. There is no such thread while this is null.
    private Task? _hasThread;
    private volatile bool _hasEnded;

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

    /// <summary>
    /// The reader that the host gave for the user's answers. It is <see langword="null"/> if there is none or it was
    /// <see cref="Console.In"/>, and the rules of the console then apply.
    /// </summary>
    public TextReader? Input { get; init; }

    /// <summary>How long the command has to end after a cancellation.</summary>
    public required TimeSpan CancellationTimeout { get; init; }

    /// <summary>The clock for the cancellation notice and the limit on waiting.</summary>
    public required TimeProvider Clock { get; init; }

    /// <summary>Starts the thread for the runner's own writes. A test can start it later, as a busy computer does.</summary>
    public required Action<Thread> StartThread { get; init; }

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

    /// <summary>
    /// Whether the run is over. The error writer is then the caller's again, who can dispose it, so the runner and its
    /// display start no more writes. A command that was left behind can still write.
    /// </summary>
    public bool HasEnded => _hasEnded;

    // The action's token is a source of its own, which the caller's cancels.
    private bool IsCanceled => Token.IsCancellationRequested || CallerToken.IsCancellationRequested;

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
            // The runner can still be clearing the last display then.
            if (_finished)
            {
                return;
            }

            if (_display is not null)
            {
                throw new InvalidOperationException("This command already has a progress display.");
            }

            _display = display;
            display.Begin();
        }
    }

    public void StopProgress(ProgressDisplay? display = null, bool finished = false)
    {
        ProgressDisplay? current;
        lock (_gate)
        {
            _finished |= finished;
            current = _display;
        }

        if (current is null || (display is not null && display != current))
        {
            return;
        }

        // Stop it outside the lock, because clearing it can block. It stays the current one until it is clear, so that anyone
        // else who stops it or writes an error waits for that too.
        current.Stop();
        lock (_gate)
        {
            if (_display == current)
            {
                _display = null;
            }
        }
    }

    /// <summary>Stops the display for good. After a cancellation this does not wait until it is clear.</summary>
    public void RequestStop()
    {
        if (IsCanceled)
        {
            _ = Enqueue(() => StopProgress(finished: true));
        }
        else
        {
            StopProgress(finished: true);
        }
    }

    /// <summary>Writes a notice after what is already waiting, unless it is out of date by then. Does not wait for it.</summary>
    public void RequestNotice(string message, Func<bool> isOutOfDate) => _ = Enqueue(() =>
    {
        try
        {
            if (_hasEnded || isOutOfDate())
            {
                return;
            }

            var text = Format(message);
            // The command's writer can make several calls for one of the command's. The notice must not come between them.
#pragma warning disable CA2002 // A synchronized writer locks itself for each call, and this has to take turns with those calls.
            lock (Error)
            {
                lock (RawError)
#pragma warning restore CA2002
                {
                    if (!_hasEnded && !isOutOfDate())
                    {
                        RawError.WriteLine(text);
                    }
                }
            }
        }
#pragma warning disable CA1031 // A caller's writer can refuse a write in any way. The run goes on without the notice.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    });

    /// <summary>
    /// Stops the display, writes the last message if there is one, and hands the error writer back to the caller. After a
    /// cancellation it gives up on a writer that blocks. A second call does nothing.
    /// </summary>
    public async Task EndAsync(string? message = null)
    {
        if (_hasEnded)
        {
            return;
        }

        if (!IsCanceled)
        {
            End(message);
            return;
        }

        var (end, hasThread) = Enqueue(() => End(message));
        // The limit is for the writer. A busy computer can take longer than that to run the thread, and must not lose the message.
        // The thread itself goes on here and sets the limit, just before it writes.
        await hasThread.ConfigureAwait(false);
        await end.WaitAsync(s_lastMessageLimit, Clock, CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (end.IsCompleted)
        {
            await end.ConfigureAwait(false);
            return;
        }

        // Whatever is still waiting for the writer sees this once it gets its turn, and writes nothing.
        _hasEnded = true;
        // The write in progress can fail later, for example because the caller has disposed the writer. Nobody is left to tell.
        _ = end.ContinueWith(static late => late.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void End(string? message)
    {
        try
        {
            StopProgress(finished: true);
            if (message is null || _hasEnded)
            {
                return;
            }

            var text = Format(message);
#pragma warning disable CA2002 // A synchronized writer locks itself for each call. Only that lock keeps the check and the write together.
            lock (RawError)
#pragma warning restore CA2002
            {
                if (!_hasEnded)
                {
                    RawError.WriteLine(text);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // There is nowhere left to say so, and the exit code still tells the caller.
        }
        finally
        {
            _hasEnded = true;
        }
    }

    // This reads the writer's encoding, which can block as a write can. So do it before the last look at whether the run has
    // ended, and only if it has not ended yet.
    private string Format(string message) => DisplayText.Message(RawError.Encoding, message);

    /// <summary>
    /// Runs the runner's own writes one after another. They have a thread of their own, because the writer can block it, and the
    /// thread pool may have no thread free.
    /// </summary>
    /// <returns>The write, and a task that ends when its thread has begun to run.</returns>
    private (Task Write, Task HasThread) Enqueue(Action action)
    {
        // Whoever waits for the write must not go on in the thread below, which has a higher priority.
        var write = new Task(action, TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _writes.Enqueue(write);
            if (_hasThread is null)
            {
                var hasThread = new TaskCompletionSource();
                // When every processor is busy, Windows makes a new thread of normal priority wait for its turn, which can take
                // a second. This thread does little, so let it go first.
                StartThread(new Thread(() => RunWrites(hasThread))
                {
                    IsBackground = true,
                    Name = "Command messages",
                    Priority = ThreadPriority.AboveNormal,
                });
                _hasThread = hasThread.Task;
            }

            return (write, _hasThread);
        }
    }

    private void RunWrites(TaskCompletionSource hasThread)
    {
        hasThread.SetResult();
        while (true)
        {
            Task? write;
            lock (_gate)
            {
                if (!_writes.TryDequeue(out write))
                {
                    _hasThread = null;
                    return;
                }
            }

            write.RunSynchronously(TaskScheduler.Default);
        }
    }
}

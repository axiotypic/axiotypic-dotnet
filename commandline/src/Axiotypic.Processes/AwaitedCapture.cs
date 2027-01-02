// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes;

/// <summary>Reads lines, and waits for an asynchronous function of the caller's to deal with each.</summary>
/// <param name="cancellationToken">The token of the run, which the function may use in place of the one that it gets.</param>
#pragma warning disable CA1001 // Nothing asks the two fields for a wait handle, and a function that outlives the run still has the token.
internal abstract class AwaitedCapture<TResult>(CancellationToken cancellationToken) : OutputCapture<TResult>
#pragma warning restore CA1001
    where TResult : ProcessResult
{
    private readonly CancellationTokenSource _giveUp = new();

    // When the function was told to give up, or zero.
    private long _toldAt;

    /// <summary>The streams take turns, so that no two calls to the caller overlap.</summary>
    protected SemaphoreSlim Turn { get; } = new(1, 1);

    /// <summary>The token that the function gets. It is canceled when the function must give up.</summary>
    protected CancellationToken GiveUpToken => _giveUp.Token;

    /// <summary>Gives the caller's function until the end of the grace period to deal with what is left.</summary>
    public override void BeginStop(TimeSpan gracePeriod) => _ = GiveUpAfterAsync(gracePeriod);

    public override TimeSpan? EndStop()
    {
        // This comes first, so that no call starts after the look.
        GiveUp();
        return Turn.CurrentCount is 0 ? Stopwatch.GetElapsedTime(Interlocked.Read(ref _toldAt)) : null;
    }

    public override void Close()
    {
        base.Close();
        GiveUp();
    }

    /// <summary>Tells the function to give up once the other stream could not be read, or the run is over.</summary>
    protected CancellationTokenRegistration GiveUpWith(CancellationToken ending) =>
        ending.UnsafeRegister(static capture => ((AwaitedCapture<TResult>)capture!).GiveUp(), this);

    /// <summary>Whether an exception is the answer to a request to stop, and not a failure of the caller's own.</summary>
    /// <remarks>
    /// Once the function has been told to give up, any token will do, because it can have combined the one that it got with
    /// another. Before that, only the token of the run shows that the function stopped because of the run. What removes
    /// secrets gets no token, so the exception must have one of these two.
    /// </remarks>
    protected bool IsAnswer(OperationCanceledException exception, bool hasToken) =>
        (_giveUp.IsCancellationRequested && (hasToken || exception.CancellationToken == _giveUp.Token))
        || (cancellationToken.IsCancellationRequested && exception.CancellationToken == cancellationToken);

    /// <summary>Calls the function, or each in turn if the delegate combines several, and waits for it.</summary>
    /// <remarks>
    /// A combined delegate returns only what its last function returns. The run could not wait for the others or see their
    /// exceptions.
    /// </remarks>
    protected async ValueTask CallAsync(Func<ProcessOutputLine, CancellationToken, ValueTask> onLine, ProcessOutputLine line)
    {
        if (onLine.HasSingleTarget)
        {
            await onLine(line, GiveUpToken).ConfigureAwait(false);
            return;
        }

        foreach (var function in Delegate.EnumerateInvocationList(onLine))
        {
            // The one before can take until after the run, when the caller expects no more calls.
            GiveUpToken.ThrowIfCancellationRequested();
            await function(line, GiveUpToken).ConfigureAwait(false);
        }
    }

    protected void GiveUp()
    {
        _ = Interlocked.CompareExchange(ref _toldAt, Stopwatch.GetTimestamp(), 0);
        // Nothing waits for what the caller registered with the token. It could block.
        _ = CancelAsync();
    }

    private async Task GiveUpAfterAsync(TimeSpan delay)
    {
        await Task.Delay(delay, _giveUp.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        GiveUp();
    }

    /// <summary>Cancels the token at once, and ignores what the caller registered with it if that throws.</summary>
    /// <remarks>An exception that nothing looked at would reach the host, through <see cref="TaskScheduler.UnobservedTaskException"/>.</remarks>
    private async Task CancelAsync() => await _giveUp.CancelAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
}

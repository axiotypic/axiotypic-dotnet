// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

public class LatestWorkTests
{
    [Fact]
    public async Task OnlyTheNewestRequestWaits()
    {
        using var started = new SemaphoreSlim(0);
        using var mayFinish = new SemaphoreSlim(0);
        var results = new List<int>();
        var last = new TaskCompletionSource();
        using var work = new LatestWork<int, int>(
            (request, token) =>
            {
                started.Release();
                mayFinish.Wait(token);
                return request;
            },
            result =>
            {
                results.Add(result);
                if (result == 4)
                {
                    last.SetResult();
                }
            },
            last.SetException);

        work.Request(1);
        await started.WaitAsync(TestContext.Current.CancellationToken);
        work.Request(2);
        work.Request(3);
        work.Request(4);
        mayFinish.Release(4);
        await last.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal([1, 4], results);
    }

    [Fact]
    public async Task Failure_IsReported_AndTheNextRequestRuns()
    {
        var failure = new TaskCompletionSource<Exception>();
        var success = new TaskCompletionSource<int>();
        using var work = new LatestWork<int, int>(
            (request, _) => request == 1 ? throw new InvalidOperationException("The work failed.") : request, success.SetResult,
            failure.SetResult);

        work.Request(1);
        var exception = await failure.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal("The work failed.", exception.Message);

        work.Request(2);
        Assert.Equal(2, await success.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheNewestWaitingRequestRunsAfterAFailure()
    {
        var started = new TaskCompletionSource();
        using var mayFail = new SemaphoreSlim(0);
        var done = new TaskCompletionSource<int>();
        var error = new InvalidOperationException("The first request failed.");
        Exception? reported = null;
        using var work = new LatestWork<int, int>(
            (request, token) =>
            {
                if (request == 1)
                {
                    started.SetResult();
                    mayFail.Wait(token);
                    throw error;
                }

                return request;
            },
            done.SetResult,
            exception => reported = exception);

        var token = TestContext.Current.CancellationToken;
        work.Request(1);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), token);
        work.Request(2);
        work.Request(3);
        mayFail.Release();
        Assert.Equal(3, await done.Task.WaitAsync(TimeSpan.FromSeconds(30), token));
        Assert.Same(error, reported);
    }

    [Fact]
    public async Task DisposedWork_HasNoResult()
    {
        using var started = new SemaphoreSlim(0);
        var stopped = new TaskCompletionSource();
        var work = new LatestWork<int, int>(
            (request, token) =>
            {
                started.Release();
                SpinWait.SpinUntil(() => token.IsCancellationRequested);
                stopped.SetResult();
                return request;
            },
            _ => Assert.Fail("A result arrived."), exception => Assert.Fail(exception.Message));

        work.Request(1);
        await started.WaitAsync(TestContext.Current.CancellationToken);
        work.Dispose();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        work.Request(2);

        Assert.Equal(0, started.CurrentCount);
    }
}

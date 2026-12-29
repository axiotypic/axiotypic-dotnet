// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace Axiotypic.Engineering.Tests;

public sealed class PoliteClientTests : IDisposable
{
    private static readonly Uri s_page = new("https://example.org/page");

    private readonly FakeWeb _web = new();

    public void Dispose()
    {
        _web.Dispose();
    }

    [Theory]
    [InlineData(200, true, false)]
    [InlineData(404, false, true)]
    [InlineData(410, false, true)]
    [InlineData(301, false, false)]
    [InlineData(401, false, false)]
    [InlineData(403, false, false)]
    public async Task AsksOnceWhenTheAnswerWillNotChange(int status, bool isFound, bool isMissing)
    {
        _web.Respond = _ => new((HttpStatusCode)status);

        var answer = await _web.Client.AskAsync(s_page);

        Assert.Equal((isFound, isMissing), (answer.IsFound, answer.IsMissing));
        Assert.Single(_web.Requests);
    }

    [Theory]
    [InlineData(408, "HTTP 408")]
    [InlineData(429, "HTTP 429")]
    [InlineData(503, "HTTP 503")]
    [InlineData(0, "timeout")]
    public async Task IsUncertainAfterFourFaultsThatCanPass(int status, string expected)
    {
        // HttpClient reports a timeout in this way.
        _web.Respond = _ => status == 0 ? throw new TaskCanceledException() : new((HttpStatusCode)status);

        Assert.Equal(new WebAnswer(false, false, expected), await _web.Client.AskAsync(s_page));
        Assert.Equal(4, _web.Requests.Count);
    }

    [Fact]
    public async Task ReadsThePageAfterAFaultThatPasses()
    {
        _web.Respond = _ => _web.Requests.Count == 1
            ? new(HttpStatusCode.BadGateway)
            : new(HttpStatusCode.OK) { Content = new StringContent("text") };

        Assert.Equal(new WebAnswer(true, false, "text"), await _web.Client.AskAsync(s_page, read: true));
    }

    [Theory]
    [InlineData(20, 4)]
    [InlineData(3600, 1)]
    public async Task WaitsAsLongAsTheServerAsksUnlessThatIsTooLong(int seconds, int requests)
    {
        var delay = TimeSpan.FromSeconds(seconds);
        _web.Respond = _ => new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(delay) } };

        var answer = await _web.Client.AskAsync(s_page);

        Assert.False(answer.IsFound || answer.IsMissing);
        Assert.Equal(requests, _web.Requests.Count);
        Assert.Equal(requests - 1, _web.Waits.Take(requests - 1).Count(wait => wait == delay));
    }

    [Fact]
    public async Task WaitsBeforeTheNextPageAsLongAsTheServerAsks()
    {
        var delay = TimeSpan.FromSeconds(20);
        _web.Respond = _ => new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(delay) } };

        await _web.Client.AskAsync(s_page);

        Assert.Equal([delay, delay, delay, delay], _web.Waits);
    }

    [Fact]
    public async Task AsksForNoOtherPageWhenTheServerWantsALongPause()
    {
        _web.Respond = address => address.Contains("example.org", StringComparison.Ordinal)
            ? new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromHours(1)) } }
            : new(HttpStatusCode.OK);

        Assert.Equal(new WebAnswer(false, false, "HTTP 429"), await _web.Client.AskAsync(s_page));
        Assert.Equal(
            new WebAnswer(false, false, "not asked, because example.org asked for a long pause"),
            await _web.Client.AskAsync(new("https://example.org/other")));
        Assert.Single(_web.Requests);
        Assert.True((await _web.Client.AskAsync(new("https://example.com/"))).IsFound);
    }

    [Theory]
    [InlineData(SocketError.HostNotFound, true, 1)]
    [InlineData(SocketError.TryAgain, false, 4)]
    [InlineData(SocketError.ConnectionRefused, false, 4)]
    public async Task KnowsThatAServerIsGoneOnlyIfItsNameDoesNotExist(SocketError error, bool isMissing, int requests)
    {
        _web.Respond = _ => throw new HttpRequestException("Failed.", new SocketException((int)error));

        Assert.Equal(isMissing, (await _web.Client.AskAsync(s_page)).IsMissing);
        Assert.Equal(requests, _web.Requests.Count);
    }

    [Fact]
    public async Task ReportsEveryPageOfAServerWhoseNameDoesNotExist()
    {
        _web.Respond = _ => throw new HttpRequestException("Failed.", new SocketException((int)SocketError.HostNotFound));

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(new WebAnswer(false, true, "no such server"), await _web.Client.AskAsync(s_page));
        }
    }

    [Fact]
    public async Task StopsAskingAServerThatIsDown()
    {
        _web.Respond = address => new(address.Contains("example.org", StringComparison.Ordinal)
            ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);
        for (var i = 0; i < 3; i++)
        {
            await _web.Client.AskAsync(s_page);
        }

        Assert.Equal(
            new WebAnswer(false, false, "not asked, because example.org failed 3 times in a row"),
            await _web.Client.AskAsync(s_page));
        Assert.Equal(12, _web.Requests.Count);
        Assert.True((await _web.Client.AskAsync(new("https://example.com/"))).IsFound);
    }

    [Fact]
    public async Task PausesAfterEachPage()
    {
        await _web.Client.AskAsync(s_page);
        await _web.Client.AskAsync(s_page);

        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)], _web.Waits);
    }
}

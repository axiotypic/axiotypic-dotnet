// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace Axiotypic.Engineering;

/// <summary>What a server said about an address.</summary>
/// <param name="IsFound">Whether the server returned the page.</param>
/// <param name="IsMissing">Whether the page or its server certainly does not exist.</param>
/// <param name="Text">The body of a page that the caller asked to read, or else why there is none.</param>
internal sealed record WebAnswer(bool IsFound, bool IsMissing, string Text);

/// <summary>
/// Reads pages without a burden on their servers. It sends one request at a time to each server, with a pause between
/// them, and tries again only after a fault that can pass.
/// </summary>
/// <param name="http">Sends the requests.</param>
/// <param name="wait">Waits for a length of time.</param>
internal sealed class PoliteClient(HttpClient http, Func<TimeSpan, Task> wait)
{
    private const int Attempts = 4;
    private const int LongestRunOfFaults = 3;

    // Crossref allows one search each second.
    private static readonly TimeSpan s_pause = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan s_firstRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_longestRetry = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, Server> _servers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Asks for a page.</summary>
    /// <param name="address">The address of the page.</param>
    /// <param name="read">Whether to read the page, and not only its status.</param>
    public async Task<WebAnswer> AskAsync(Uri address, bool read = false)
    {
        ArgumentNullException.ThrowIfNull(address);

        var server = _servers.GetOrAdd(address.Host, static _ => new());
        await server.Turn.WaitAsync().ConfigureAwait(false);
        try
        {
            if (server.Refusal is { } refusal)
            {
                return new(false, false, $"not asked, because {address.Host} {refusal}");
            }

            for (var attempt = 1; ; attempt++)
            {
                var (answer, retry) = await SendAsync(address, read).ConfigureAwait(false);
                if (retry is { } delay && attempt < Attempts && delay <= s_longestRetry)
                {
                    await wait(delay > TimeSpan.Zero ? delay : s_firstRetry * attempt).ConfigureAwait(false);
                    continue;
                }

                server.Faults = retry is null ? 0 : server.Faults + 1;
                if (retry > s_longestRetry)
                {
                    server.Refusal = "asked for a long pause";
                }
                else if (server.Faults == LongestRunOfFaults)
                {
                    // A server that is down would otherwise take minutes for each of its pages.
                    server.Refusal = $"failed {LongestRunOfFaults} times in a row";
                }
                else
                {
                    // The pause that a server asks for covers its other pages too.
                    await wait(retry > s_pause ? retry.Value : s_pause).ConfigureAwait(false);
                }

                return answer;
            }
        }
        finally
        {
            server.Turn.Release();
        }
    }

    // Returns the answer and, if the fault can pass, how long the server asks us to wait. Zero means that it did not
    // say.
    private async Task<(WebAnswer Answer, TimeSpan? Retry)> SendAsync(Uri address, bool read)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        using var limit = new CancellationTokenSource(s_limit);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token)
                .ConfigureAwait(false);
            var status = $"HTTP {(int)response.StatusCode}";
            switch (response.StatusCode)
            {
                case >= HttpStatusCode.OK and < HttpStatusCode.MultipleChoices:
                    var text = read ? await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false) : "";
                    return (new(true, false, text), null);
                case HttpStatusCode.NotFound or HttpStatusCode.Gone:
                    return (new(false, true, status), null);
                case HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
                    or >= HttpStatusCode.InternalServerError:
                    return (new(false, false, status), ReadRetry(response.Headers.RetryAfter));
                default:
                    return (new(false, false, status), null);
            }
        }
        catch (OperationCanceledException)
        {
            return (new(false, false, "timeout"), TimeSpan.Zero);
        }
        catch (HttpRequestException exception)
            when (exception.InnerException is SocketException { SocketErrorCode: SocketError.HostNotFound })
        {
            // The name server says that the name does not exist. A name server that is down gives another error.
            return (new(false, true, "no such server"), null);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            return (new(false, false, exception.Message), TimeSpan.Zero);
        }
    }

    private static TimeSpan ReadRetry(RetryConditionHeaderValue? header)
    {
        var delay = header?.Delta ?? header?.Date - DateTimeOffset.UtcNow ?? TimeSpan.Zero;
        return delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
    }

    private sealed class Server
    {
        /// <summary>Lets one request through at a time.</summary>
        public SemaphoreSlim Turn { get; } = new(1);

        /// <summary>How many pages in a row failed with a fault that can pass, after every attempt.</summary>
        public int Faults { get; set; }

        /// <summary>Why we ask this server for nothing more, or null while we still ask.</summary>
        public string? Refusal { get; set; }
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;

namespace Axiotypic.Engineering.Tests;

/// <summary>Other servers, without a network. It records what a client asks and how long it waits.</summary>
internal sealed class FakeWeb : HttpMessageHandler
{
    private readonly HttpClient _http;
    private readonly Lock _lock = new();

    public FakeWeb()
    {
        _http = new(this, disposeHandler: false);
        Client = new(_http, delay =>
        {
            Waits.Add(delay);
            return Task.CompletedTask;
        });
    }

    public PoliteClient Client { get; }

    public List<string> Requests { get; } = [];

    public List<TimeSpan> Waits { get; } = [];

    /// <summary>Answers a request for an address. It can throw what a connection throws.</summary>
    public Func<string, HttpResponseMessage> Respond { get; set; } = static _ => new(HttpStatusCode.OK);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var address = request.RequestUri!.AbsoluteUri;
            Requests.Add(address);
            return Task.FromResult(Respond(address));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _http.Dispose();
        }

        base.Dispose(disposing);
    }
}

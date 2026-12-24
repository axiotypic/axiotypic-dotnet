// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

/// <summary>
/// Answers the Cosmos SDK's gateway requests for one container, so that the tests use the real SDK without a
/// network. Every response for an item says that range 0 has reached LSN 100.
/// </summary>
internal sealed class FakeGateway : HttpMessageHandler
{
    public const string OwnerId = "IXYFAOHEBPM=";

    private const string Endpoint = "https://cosmos.test/";

    /// <summary>
    /// The session token of the last request for an item, or null if it had none.
    /// </summary>
    public string? SentToken { get; private set; }

    public static CosmosClientOptions CreateOptions(FakeGateway gateway)
    {
        return new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway,
            LimitToEndpoint = true,
            HttpClientFactory = () => new HttpClient(gateway, disposeHandler: false),
        };
    }

    public static CosmosClient CreateClient(CosmosClientOptions options)
    {
        return new CosmosClient(Endpoint, Convert.ToBase64String("not a real key"u8), options);
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(Handle(request));
    }

    private HttpResponseMessage Handle(HttpRequestMessage request)
    {
        switch (request.RequestUri!.AbsolutePath)
        {
            case "/":
                return Respond(
                    $$"""
                      {
                        "id": "cosmos",
                        "_rid": "cosmos.test",
                        "writableLocations": [{ "name": "Test", "databaseAccountEndpoint": "{{Endpoint}}" }],
                        "readableLocations": [{ "name": "Test", "databaseAccountEndpoint": "{{Endpoint}}" }],
                        "userConsistencyPolicy": { "defaultConsistencyLevel": "Session" },
                        "userReplicationPolicy": { "minReplicaSetSize": 1, "maxReplicasetSize": 4 },
                        "systemReplicationPolicy": { "minReplicaSetSize": 1, "maxReplicasetSize": 4 }
                      }
                      """);

            case "/dbs/shop/colls/orders":
                return Respond(
                    $$"""
                      {
                        "id": "orders",
                        "_rid": "{{OwnerId}}",
                        "partitionKey": { "paths": ["/id"], "kind": "Hash", "version": 2 }
                      }
                      """);

            case var path when path.EndsWith("/pkranges", StringComparison.Ordinal):
                if (request.Headers.Contains("If-None-Match"))
                {
                    return Respond(string.Empty, HttpStatusCode.NotModified);
                }

                var ranges = Respond(
                    $$"""
                      {
                        "_rid": "{{OwnerId}}",
                        "PartitionKeyRanges": [{ "id": "0", "minInclusive": "", "maxExclusive": "FF" }],
                        "_count": 1
                      }
                      """);

                _ = ranges.Headers.TryAddWithoutValidation("etag", "\"1\"");
                return ranges;

            case var path when path.StartsWith("/dbs/shop/colls/orders/docs/", StringComparison.Ordinal):
                SentToken = request.Headers.TryGetValues("x-ms-session-token", out var tokens)
                    ? tokens.Single()
                    : null;

                var item = Respond("""{ "id": "order-1" }""");
                _ = item.Headers.TryAddWithoutValidation("x-ms-session-token", "0:-1#100");
                _ = item.Headers.TryAddWithoutValidation("x-ms-owner-id", OwnerId);
                _ = item.Headers.TryAddWithoutValidation("x-ms-owner-full-name", "dbs/shop/colls/orders");
                return item;

            default:
                return Respond("{}", HttpStatusCode.NotFound);
        }
    }

    private static HttpResponseMessage Respond(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}

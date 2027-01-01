// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

/// <summary>
/// Answers the Cosmos SDK's gateway requests for one container, so that the tests use the real SDK without a
/// network.
/// </summary>
internal sealed class FakeGateway : HttpMessageHandler
{
    public const string OwnerId = ResourceIds.First;

    private const string Endpoint = "https://cosmos.test/";

    /// <summary>
    /// The session token of the last request for an item, or null if it had none.
    /// </summary>
    public string? SentToken { get; private set; }

    /// <summary>
    /// The LSN of range 0 in each response for an item.
    /// </summary>
    public long Lsn { get; set; } = 100;

    /// <summary>
    /// The number of batches that arrived. Each one is refused.
    /// </summary>
    public int Batches { get; private set; }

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
                var container = Respond(
                    $$"""
                      {
                        "id": "orders",
                        "_rid": "{{OwnerId}}",
                        "partitionKey": { "paths": ["/id"], "kind": "Hash", "version": 2 }
                      }
                      """);

                AddSession(container, "M:7903", ResourceIds.Database, "dbs/shop");
                return container;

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

            case "/dbs/shop/colls/orders/docs" when request.Headers.Contains("x-ms-cosmos-is-batch-request"):
                Batches++;
                return Respond("""{ "code": "BadRequest" }""", HttpStatusCode.BadRequest);

            case "/dbs/shop/colls/orders/docs/missing":
                // A live account sends a token here, but not the container's ID or path.
                var missing = Respond("""{ "code": "NotFound" }""", HttpStatusCode.NotFound);
                _ = missing.Headers.TryAddWithoutValidation("x-ms-session-token", $"0:-1#{Lsn}");
                return missing;

            case var path when path.StartsWith("/dbs/shop/colls/orders/docs/", StringComparison.Ordinal):
                SentToken = request.Headers.TryGetValues("x-ms-session-token", out var tokens)
                    ? tokens.Single()
                    : null;

                var item = request.Headers.Contains("If-None-Match")
                    ? Respond(string.Empty, HttpStatusCode.NotModified)
                    : Respond("""{ "id": "order-1" }""");

                AddSession(item, $"0:-1#{Lsn}", OwnerId, "dbs/shop/colls/orders");
                return item;

            default:
                return Respond("{}", HttpStatusCode.NotFound);
        }
    }

    // The shape of the examples at https://learn.microsoft.com/rest/api/cosmos-db/get-a-document and
    // https://learn.microsoft.com/rest/api/cosmos-db/replace-a-collection.
    private static void AddSession(HttpResponseMessage response, string token, string parentId, string parentPath)
    {
        _ = response.Headers.TryAddWithoutValidation("x-ms-session-token", token);
        _ = response.Headers.TryAddWithoutValidation("x-ms-content-path", parentId);
        _ = response.Headers.TryAddWithoutValidation("x-ms-alt-content-path", parentPath);
    }

    private static HttpResponseMessage Respond(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}

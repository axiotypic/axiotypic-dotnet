// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

/// <summary>
/// Answers the Cosmos SDK's gateway requests from memory, so that the tests use the real SDK without a
/// network. It supports what a change feed processor needs and no more: container metadata, item create,
/// read, replace and delete, the lease query and the latest-version change feed.
/// </summary>
internal sealed class InMemoryCosmosGateway : HttpMessageHandler
{
    public const string DatabaseName = "shop";

    // Cosmos refuses an item with more bytes of UTF-8 than this.
    private const int MaxItemBytes = 2 * 1024 * 1024;

    // Cosmos refuses an item with more levels of objects and arrays than this.
    private const int MaxLevels = 128;

    // Deep enough for any document that Cosmos accepts.
    private static readonly JsonDocumentOptions s_parsing = new() { MaxDepth = 256 };
    private static readonly JsonSerializerOptions s_writing = new() { MaxDepth = 256 };

    private static readonly string s_databaseRid = Convert.ToBase64String([1, 0, 0, 1]);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, FakeContainer> _containers = new(StringComparer.Ordinal);

    /// <summary>
    /// Every request, as <c>METHOD /path</c>.
    /// </summary>
    public ConcurrentQueue<string> Requests { get; } = new();

    /// <summary>
    /// Returns the response to give to a request, or null to answer it normally.
    /// </summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? Intercept { get; set; }

    public InMemoryCosmosGateway AddContainer(string name, string partitionKeyPath, int? defaultTimeToLive = null)
    {
        return AddContainer(name, [partitionKeyPath], defaultTimeToLive);
    }

    public InMemoryCosmosGateway AddContainer(string name, string[] partitionKeyPaths, int? defaultTimeToLive = null)
    {
        lock (_lock)
        {
            // Bit 7 of the fifth byte marks the resource ID of a container.
            var rid = Convert.ToBase64String([1, 0, 0, 1, 0x80, 0, 0, (byte)(_containers.Count + 1)]);
            _containers.Add(name, new FakeContainer(rid, partitionKeyPaths, defaultTimeToLive));
        }

        return this;
    }

    /// <summary>
    /// Creates a client for this gateway. By default it has the SDK's own serializer, Newtonsoft.Json.
    /// </summary>
    public CosmosClient CreateClient(Action<CosmosClientOptions>? configure = null)
    {
        var options = new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway,
            HttpClientFactory = () => new HttpClient(this, disposeHandler: false),
        };

        configure?.Invoke(options);

        return new CosmosClient("https://cosmos.test/", Convert.ToBase64String("not a real key"u8), options);
    }

    /// <summary>
    /// Writes a document as if a client had, and adds the system properties to it.
    /// </summary>
    public void Write(string container, string json)
    {
        lock (_lock)
        {
            _ = _containers[container].Write(Parse(json), id: null);
        }
    }

    /// <summary>
    /// Gets the documents in a container in the order of their ids, without their system properties.
    /// </summary>
    public IReadOnlyList<JsonObject> Read(string container)
    {
        lock (_lock)
        {
            return
            [
                .. _containers[container].Documents.Values
                    .OrderBy(document => (string)document["id"]!, StringComparer.Ordinal)
                    .Select(WithoutSystemProperties),
            ];
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
        var body = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        Requests.Enqueue($"{request.Method} {path}");

        if (Intercept?.Invoke(request) is { } response)
        {
            return response;
        }

        return Handle(request, path.Split('/', StringSplitOptions.RemoveEmptyEntries), body);
    }

    private HttpResponseMessage Handle(HttpRequestMessage request, string[] path, string body)
    {
        if (path.Length == 0)
        {
            return Respond(HttpStatusCode.OK, AccountJson());
        }

        lock (_lock)
        {
            // Requests address a container by its name or its resource ID.
            var container = path.Length >= 4
                ? _containers.FirstOrDefault(c => c.Key == path[3] || c.Value.Rid == path[3]).Value
                : null;

            if (container is null)
            {
                return NotFound();
            }

            return (path.Length, path.ElementAtOrDefault(4), request.Method.Method) switch
            {
                (4, _, "GET") => Respond(HttpStatusCode.OK, container.ToMetadata(path[3])),
                (5, "pkranges", "GET") => ReadPartitionKeyRanges(request, container),
                (5, "docs", "POST") when HasHeader(request, "x-ms-cosmos-is-query-plan-request")
                    => Respond(HttpStatusCode.OK, QueryPlanJson()),
                (5, "docs", "POST") when HasHeader(request, "x-ms-documentdb-isquery")
                    || HasHeader(request, "x-ms-documentdb-query")
                    => Query(container, body),
                (5, "docs", "POST") => Create(container, body),
                (5, "docs", "GET") => ReadChangeFeed(request, container),
                (6, "docs", "GET") => container.Documents.TryGetValue(path[5], out var document)
                    ? RespondWithDocument(HttpStatusCode.OK, container, document)
                    : NotFound(),
                (6, "docs", "PUT") => Replace(request, container, path[5], body),
                (6, "docs", "DELETE") => Delete(request, container, path[5]),
                _ => Respond(HttpStatusCode.NotImplemented, """{ "code": "NotImplemented", "message": "" }"""),
            };
        }
    }

    private static HttpResponseMessage Create(FakeContainer container, string body)
    {
        var document = Parse(body);

        if (Encoding.UTF8.GetByteCount(body) > MaxItemBytes)
        {
            return Respond(
                HttpStatusCode.RequestEntityTooLarge,
                """{ "code": "RequestEntityTooLarge", "message": "Too large." }""");
        }

        if (CountLevels(document) > MaxLevels)
        {
            return Respond(HttpStatusCode.BadRequest, """{ "code": "BadRequest", "message": "Too deep." }""");
        }

        return container.Documents.ContainsKey((string)document["id"]!)
            ? Respond(HttpStatusCode.Conflict, """{ "code": "Conflict", "message": "The id exists." }""")
            : RespondWithDocument(HttpStatusCode.Created, container, container.Write(document, id: null));
    }

    private static int CountLevels(JsonNode? node)
    {
        return node switch
        {
            JsonObject value => 1 + value.Select(property => CountLevels(property.Value)).DefaultIfEmpty().Max(),
            JsonArray value => 1 + value.Select(CountLevels).DefaultIfEmpty().Max(),
            _ => 0,
        };
    }

    private static HttpResponseMessage Replace(
        HttpRequestMessage request,
        FakeContainer container,
        string id,
        string body)
    {
        return FindMismatch(request, container, id) is { } status
            ? Respond(status, """{ "code": "Mismatch", "message": "" }""")
            : RespondWithDocument(
                HttpStatusCode.OK, container, container.Write(Parse(body), id));
    }

    private static HttpResponseMessage Delete(HttpRequestMessage request, FakeContainer container, string id)
    {
        if (FindMismatch(request, container, id) is { } status)
        {
            return Respond(status, """{ "code": "Mismatch", "message": "" }""");
        }

        _ = container.Documents.Remove(id);
        return Respond(HttpStatusCode.NoContent, string.Empty);
    }

    private static HttpStatusCode? FindMismatch(HttpRequestMessage request, FakeContainer container, string id)
    {
        if (!container.Documents.TryGetValue(id, out var existing))
        {
            return HttpStatusCode.NotFound;
        }

        return request.Headers.TryGetValues("If-Match", out var expected)
            && expected.Single() != (string)existing["_etag"]!
                ? HttpStatusCode.PreconditionFailed
                : null;
    }

    private static HttpResponseMessage Query(FakeContainer container, string body)
    {
        // The SDK's only query here finds the leases whose ids start with a prefix.
        var query = (string)Parse(body)["query"]!;
        var start = query.IndexOf('\'', StringComparison.Ordinal) + 1;
        var prefix = query[start..query.LastIndexOf('\'', StringComparison.Ordinal)];

        return RespondWithDocuments(
            container,
            container.Documents.Values.Where(d => ((string)d["id"]!).StartsWith(prefix, StringComparison.Ordinal)));
    }

    private static HttpResponseMessage ReadChangeFeed(HttpRequestMessage request, FakeContainer container)
    {
        // The position is the number of the last change read. The first read has none, and can have a time.
        var position = request.Headers.TryGetValues("If-None-Match", out var continuation)
            ? long.Parse(continuation.Single().Trim('"'), CultureInfo.InvariantCulture)
            : 0;

        var writtenSince = request.Headers.IfModifiedSince?.ToUnixTimeSeconds() ?? 0;

        var limit = request.Headers.TryGetValues("x-ms-max-item-count", out var count)
            && int.TryParse(count.Single(), CultureInfo.InvariantCulture, out var maximum)
            && maximum > 0
                ? maximum
                : int.MaxValue;

        JsonObject[] changes =
        [
            .. container.Documents.Values
                .Where(document => (long)document["_lsn"]! > position && (long)document["_ts"]! >= writtenSince)
                .OrderBy(document => (long)document["_lsn"]!)
                .Take(limit),
        ];

        var response = changes.Length == 0
            ? Respond(HttpStatusCode.NotModified, string.Empty)
            : RespondWithDocuments(container, changes);

        var next = changes.Length == 0 ? container.LastLsn : (long)changes[^1]["_lsn"]!;
        _ = response.Headers.TryAddWithoutValidation("etag", $"\"{next}\"");
        _ = response.Headers.TryAddWithoutValidation("x-ms-session-token", $"0:-1#{container.LastLsn}");
        return response;
    }

    private static HttpResponseMessage ReadPartitionKeyRanges(HttpRequestMessage request, FakeContainer container)
    {
        if (request.Headers.Contains("If-None-Match"))
        {
            return Respond(HttpStatusCode.NotModified, string.Empty);
        }

        var response = Respond(
            HttpStatusCode.OK,
            $$"""
              {
                "_rid": "{{container.Rid}}",
                "PartitionKeyRanges": [{ "id": "0", "_rid": "{{container.Rid}}", "minInclusive": "", "maxExclusive": "FF" }],
                "_count": 1
              }
              """);

        _ = response.Headers.TryAddWithoutValidation("etag", "\"1\"");
        return response;
    }

    private static HttpResponseMessage RespondWithDocument(
        HttpStatusCode status,
        FakeContainer container,
        JsonObject document)
    {
        var response = Respond(status, document.ToJsonString(s_writing));
        _ = response.Headers.TryAddWithoutValidation("etag", (string)document["_etag"]!);
        _ = response.Headers.TryAddWithoutValidation("x-ms-session-token", $"0:-1#{container.LastLsn}");
        return response;
    }

    private static HttpResponseMessage RespondWithDocuments(FakeContainer container, IEnumerable<JsonObject> documents)
    {
        var json = documents.Select(document => document.ToJsonString(s_writing)).ToArray();

        return Respond(
            HttpStatusCode.OK,
            $$"""{"_rid":"{{container.Rid}}","Documents":[{{string.Join(',', json)}}],"_count":{{json.Length}}}""");
    }

    private static HttpResponseMessage NotFound()
    {
        return Respond(HttpStatusCode.NotFound, """{ "code": "NotFound", "message": "" }""");
    }

    private static JsonObject Parse(string json)
    {
        return JsonNode.Parse(json, documentOptions: s_parsing)!.AsObject();
    }

    public static HttpResponseMessage Respond(HttpStatusCode status, string json = "{}")
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        _ = response.Headers.TryAddWithoutValidation("x-ms-request-charge", "1");
        _ = response.Headers.TryAddWithoutValidation("x-ms-activity-id", Guid.NewGuid().ToString());
        return response;
    }

    private static bool HasHeader(HttpRequestMessage request, string name)
    {
        return request.Headers.TryGetValues(name, out var values)
            && string.Equals(values.Single(), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static JsonObject WithoutSystemProperties(JsonObject document)
    {
        var copy = document.DeepClone().AsObject();

        foreach (var name in new[] { "_rid", "_self", "_etag", "_ts", "_lsn" })
        {
            _ = copy.Remove(name);
        }

        return copy;
    }

    private static string AccountJson()
    {
        return """
            {
              "id": "cosmos",
              "_rid": "cosmos.test",
              "writableLocations": [{ "name": "Test", "databaseAccountEndpoint": "https://cosmos.test/" }],
              "readableLocations": [{ "name": "Test", "databaseAccountEndpoint": "https://cosmos.test/" }],
              "enableMultipleWriteLocations": false,
              "userConsistencyPolicy": { "defaultConsistencyLevel": "Session" },
              "userReplicationPolicy": { "minReplicaSetSize": 1, "maxReplicasetSize": 4 },
              "systemReplicationPolicy": { "minReplicaSetSize": 1, "maxReplicasetSize": 4 },
              "readPolicy": { "primaryReadCoefficient": 1, "secondaryReadCoefficient": 1 },
              "queryEngineConfiguration": "{\"maxSqlQueryInputLength\":262144}"
            }
            """;
    }

    // Asked for on platforms where the SDK has no native query engine.
    private static string QueryPlanJson()
    {
        return """
            {
              "partitionedQueryExecutionInfoVersion": 2,
              "queryInfo": {
                "distinctType": "None",
                "orderBy": [],
                "orderByExpressions": [],
                "groupByExpressions": [],
                "groupByAliases": [],
                "aggregates": [],
                "groupByAliasToAggregateType": {},
                "rewrittenQuery": "",
                "hasSelectValue": false
              },
              "queryRanges": [{ "min": "", "max": "FF", "isMinInclusive": true, "isMaxInclusive": false }]
            }
            """;
    }

    private sealed class FakeContainer(string rid, string[] partitionKeyPaths, int? defaultTimeToLive)
    {
        public string Rid { get; } = rid;

        public Dictionary<string, JsonObject> Documents { get; } = new(StringComparer.Ordinal);

        public long LastLsn { get; private set; }

        public JsonObject Write(JsonObject document, string? id)
        {
            id ??= (string)document["id"]!;

            LastLsn++;
            document["_rid"] = Rid;
            document["_self"] = $"dbs/{s_databaseRid}/colls/{Rid}/docs/{id}/";
            document["_etag"] = $"\"etag-{LastLsn}\"";
            document["_ts"] ??= DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            document["_lsn"] = LastLsn;

            Documents[id] = document;
            return document;
        }

        public string ToMetadata(string name)
        {
            return new JsonObject
            {
                ["id"] = name,
                ["_rid"] = Rid,
                ["_self"] = $"dbs/{s_databaseRid}/colls/{Rid}/",
                ["_etag"] = "\"1\"",
                ["_ts"] = 1,
                ["partitionKey"] = new JsonObject
                {
                    ["paths"] = new JsonArray([.. partitionKeyPaths.Select(path => (JsonNode)path)]),
                    ["kind"] = partitionKeyPaths.Length == 1 ? "Hash" : "MultiHash",
                    ["version"] = 2,
                },
                ["defaultTtl"] = defaultTimeToLive,
            }.ToJsonString();
        }
    }
}

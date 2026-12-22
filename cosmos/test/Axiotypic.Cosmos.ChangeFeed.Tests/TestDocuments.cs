// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

internal static class TestDocuments
{
    /// <summary>
    /// A document with this many levels of objects and arrays, counting its own.
    /// </summary>
    public static JsonElement Nested(string id, int levels, bool arrays = false)
    {
        var (open, close) = arrays ? ("[", "]") : ("{\"a\":", "}");
        var nested = string.Concat(Enumerable.Repeat(open, levels - 1))
            + "1"
            + string.Concat(Enumerable.Repeat(close, levels - 1));

        return JsonElement.Parse(
            $$"""{ "id": "{{id}}", "partition": "customer-1", "value": {{nested}} }""",
            new JsonDocumentOptions { MaxDepth = 256 });
    }

    /// <summary>
    /// A document as the feed delivers it, with the system properties that provenance comes from.
    /// </summary>
    public static JsonElement Order(
        string id,
        string partition = "customer-1",
        string type = "order.placed",
        int version = 1,
        long timestamp = 1_755_000_000,
        string etag = "\"0000-1111\"")
    {
        return JsonElement.Parse(
            $$"""
              {
                "id": "{{id}}",
                "partition": "{{partition}}",
                "_t": "{{type}}",
                "v": {{version}},
                "_etag": {{JsonSerializer.Serialize(etag)}},
                "_ts": {{timestamp}}
              }
              """);
    }
}

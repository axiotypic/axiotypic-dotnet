// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi.Tests;

/// <summary>
/// Generates the document of an application whose one endpoint returns a model.
/// </summary>
internal static class OpenApiDocuments
{
    public static async Task<JsonNode> CreateAsync<TModel>(
        Action<OpenApiOptions> configure,
        JsonSerializerContext? jsonContext = null,
        Action<JsonSerializerOptions>? configureJson = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<IServer, NoServer>();
        builder.Services.AddOpenApi("v1", configure);

        if (jsonContext is not null)
        {
            builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolver = jsonContext);
        }

        if (configureJson is not null)
        {
            builder.Services.ConfigureHttpJsonOptions(options => configureJson(options.SerializerOptions));
        }

        var app = builder.Build();
        await using var disposal = app.ConfigureAwait(true);
        app.MapGet("/", TModel () => throw new NotSupportedException());

        // Endpoints are known only once the application starts.
        await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

        var document = await app.Services
            .GetRequiredKeyedService<IOpenApiDocumentProvider>("v1")
            .GetOpenApiDocumentAsync(TestContext.Current.CancellationToken)
            .ConfigureAwait(true);

        var json = await document.SerializeAsync(
            OpenApiSpecVersion.OpenApi3_1,
            OpenApiConstants.Json,
            TestContext.Current.CancellationToken).ConfigureAwait(true);

        return JsonNode.Parse(json) ?? throw new InvalidOperationException("The document is empty.");
    }

    /// <summary>
    /// Gets the schema of a property of the model as it is written in the model's own schema.
    /// </summary>
    public static JsonNode GetProperty<TModel>(this JsonNode document, string name)
    {
        return document["components"]?["schemas"]?[typeof(TModel).Name]?["properties"]?[name]
            ?? throw new ArgumentException($"The model has no property '{name}'.", nameof(name));
    }

    /// <summary>
    /// Gets the component that a schema refers to, or the schema itself if it is written in place.
    /// </summary>
    public static JsonNode Resolve(this JsonNode document, JsonNode schema)
    {
        return schema["$ref"]?.GetValue<string>() is { } reference
            ? document["components"]?["schemas"]?[reference["#/components/schemas/".Length..]]
                ?? throw new InvalidOperationException($"The document has no component '{reference}'.")
            : schema;
    }

    private sealed class NoServer : IServer
    {
        public IFeatureCollection Features { get; } = new FeatureCollection();

        public void Dispose()
        {
        }

        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
            where TContext : notnull
        {
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}

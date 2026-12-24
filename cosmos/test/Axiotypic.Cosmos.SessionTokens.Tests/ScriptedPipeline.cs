// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

/// <summary>
/// Sends requests through a <see cref="CosmosSessionTokenHandler"/> to a handler that answers them.
/// </summary>
internal sealed class ScriptedPipeline
{
    public const string ContainerPath = "dbs/shop/colls/orders";
    private const string ItemPath = $"{ContainerPath}/docs/order-1";

    private readonly CosmosSessionTokenHandler _handler;
    private readonly Terminal _terminal = new();

    public ScriptedPipeline(int maxDeletedContainers = 1_000)
    {
        _handler = new CosmosSessionTokenHandler
        {
            InnerHandler = _terminal,
            MaxDeletedContainers = maxDeletedContainers,
        };
    }

    /// <summary>
    /// The container ID in each response.
    /// </summary>
    public string? OwnerId { get; set; }

    /// <summary>
    /// The session token of the last request that reached the end of the pipeline.
    /// </summary>
    public string? SentToken { get; private set; }

    public int ContainerCount => _handler.ContainerCount;

    /// <summary>
    /// Sends a read, and returns the session token that its caller gets.
    /// </summary>
    public async Task<string?> ReadAsync(
        string? carried,
        string? answer,
        string? carriedOwner = null,
        string container = "orders",
        HttpStatusCode status = HttpStatusCode.OK,
        string? substatus = null)
    {
        using var response = await SendAsync(
            HttpMethod.Get,
            $"dbs/shop/colls/{container}/docs/order-1",
            carried,
            carriedOwner,
            Task.FromResult(new Answer(answer, OwnerId, status, substatus))).ConfigureAwait(false);

        return response.Headers.Session;
    }

    /// <summary>
    /// Sends a read whose response arrives when <paramref name="answer"/> completes.
    /// </summary>
    public async Task<string?> ReadAsync(Task<Answer> answer)
    {
        using var response = await SendAsync(
            HttpMethod.Get, ItemPath, carried: null, carriedOwner: null, answer).ConfigureAwait(false);

        return response.Headers.Session;
    }

    /// <summary>
    /// Sends a read, and returns the response that its caller gets.
    /// </summary>
    public Task<ResponseMessage> SendReadAsync(string? carried, string? carriedOwner, Answer answer)
    {
        return SendAsync(HttpMethod.Get, ItemPath, carried, carriedOwner, Task.FromResult(answer));
    }

    /// <summary>
    /// Sends a deletion of the container, whose response arrives when <paramref name="answer"/> completes.
    /// </summary>
    public async Task DeleteContainerAsync(Task<Answer> answer, string container = "orders")
    {
        using var response = await SendAsync(
            HttpMethod.Delete, $"dbs/shop/colls/{container}", carried: null, carriedOwner: null, answer).ConfigureAwait(false);
    }

    public async Task<ResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? carried,
        string? carriedOwner,
        Task<Answer> answer)
    {
        using var request = new RequestMessage(method, new Uri(path, UriKind.Relative));

        if (carried is not null)
        {
            request.Headers["x-ms-session-token"] = carried;
        }

        if (carriedOwner is not null)
        {
            request.Properties[CosmosSessionTokenHandler.OwnerPropertyName] = carriedOwner;
        }

        _terminal.Answer = received =>
        {
            SentToken = received.Headers.Session;
            return answer;
        };

        return await _handler.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
    }

    private sealed class Terminal : RequestHandler
    {
        public Func<RequestMessage, Task<Answer>>? Answer { get; set; }

        public override async Task<ResponseMessage> SendAsync(
            RequestMessage request,
            CancellationToken cancellationToken)
        {
            var answer = await Answer!(request).ConfigureAwait(false);

            return answer.ToResponse();
        }
    }
}

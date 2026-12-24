// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using Microsoft.Azure.Cosmos;

namespace Axiotypic.Cosmos.SessionTokens.Tests;

/// <summary>
/// What Cosmos says in the response to one request.
/// </summary>
internal sealed record Answer(
    string? Token,
    string? OwnerId,
    HttpStatusCode Status = HttpStatusCode.OK,
    string? Substatus = null)
{
    public ResponseMessage ToResponse()
    {
        var response = new ResponseMessage(Status);
        response.Headers["x-ms-session-token"] = Token;
        response.Headers["x-ms-content-path"] = OwnerId;
        response.Headers["x-ms-substatus"] = Substatus;
        return response;
    }
}

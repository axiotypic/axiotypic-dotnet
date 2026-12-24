// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// What a <see cref="ContainerSession"/> said when a request began.
/// </summary>
/// <param name="Token">The token to send, or null to leave the request to the SDK's session.</param>
/// <param name="OwnerId">The container's ID at that moment, if it was known.</param>
/// <param name="OwnerChanges">How often the ID had changed by then.</param>
internal readonly record struct PreparedRequest(string? Token, string? OwnerId, int OwnerChanges);

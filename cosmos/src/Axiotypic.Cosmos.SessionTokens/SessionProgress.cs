// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// A session token, and the ID of the container that it came from if that is known.
/// </summary>
internal readonly record struct SessionProgress(string? Token, string? OwnerId);

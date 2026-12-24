// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.SessionTokens.Tests;

/// <summary>
/// Resource IDs in the form that Cosmos gives them: 4 bytes for a database, 4 more for a container in it, and 8 more
/// for an item in that.
/// </summary>
internal static class ResourceIds
{
    public const string Database = "AQAAAQ==";
    public const string First = "AQAAAYAAAAE=";
    public const string Old = "AQAAAYAAAAI=";
    public const string New = "AQAAAYAAAAM=";
    public const string ItemInFirst = "AQAAAYAAAAEBAAAAAAAAAA==";
}

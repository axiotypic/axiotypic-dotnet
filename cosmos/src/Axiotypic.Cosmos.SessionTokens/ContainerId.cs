// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Text;

namespace Axiotypic.Cosmos.SessionTokens;

/// <summary>
/// Reads the resource IDs that Cosmos gives to containers. An ID is base64 with <c>-</c> in place of <c>/</c>: 4 bytes
/// for the database, then 4 for the container, then any more for something in the container.
/// </summary>
internal static class ContainerId
{
    private const int Length = 8;

    // Set in the first byte after the database's if the ID is for a container, and not for a user of the database.
    private const byte ContainerFlag = 0x80;

    // More than the longest ID that the SDK accepts, which has 20 bytes.
    private const int MaxTextLength = 64;

    /// <summary>
    /// Gets the container's part of a resource ID, or null if the ID is not for a container or something in it.
    /// </summary>
    public static string? FromResourceId(string? resourceId)
    {
        if (string.IsNullOrEmpty(resourceId) || resourceId.Length > MaxTextLength)
        {
            return null;
        }

        var bytes = new byte[Base64.GetMaxDecodedFromUtf8Length(resourceId.Length)];

        return Convert.TryFromBase64String(resourceId.Replace('-', '/'), bytes, out var count)
            && count >= Length
            && (bytes[4] & ContainerFlag) != 0
                ? Convert.ToBase64String(bytes.AsSpan(0, Length)).Replace('/', '-')
                : null;
    }
}

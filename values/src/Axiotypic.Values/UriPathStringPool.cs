// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using CommunityToolkit.HighPerformance.Buffers;

namespace Axiotypic.Values;

internal static class UriPathStringPool
{
    public static readonly StringPool Shared = new(512);
}

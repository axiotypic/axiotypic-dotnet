// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;

namespace Axiotypic.Values.Primitives;

// Adapted from https://github.com/dotnet/runtime/blob/cfbd1816a02391e5dde739f9f353bd3fbda79cff/src/libraries/Common/src/System/HexConverter.cs#L17
// Copyright (c) .NET Foundation and Contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

internal static class HexConverter
{
    private static class SearchValuesCache
    {
        internal static readonly SearchValues<char> s_lowerCaseHexChars = SearchValues.Create("0123456789abcdef");

        internal static readonly SearchValues<char> s_upperCaseHexChars = SearchValues.Create("0123456789ABCDEF");

        internal static readonly SearchValues<byte> s_lowerCaseHexBytes = SearchValues.Create("0123456789abcdef"u8);

        internal static readonly SearchValues<byte> s_upperCaseHexBytes = SearchValues.Create("0123456789ABCDEF"u8);
    }

    internal static bool IsValidLowerHex(ReadOnlySpan<char> source)
    {
        return !source.ContainsAnyExcept(SearchValuesCache.s_lowerCaseHexChars);
    }

    internal static bool IsValidUpperHex(ReadOnlySpan<char> source)
    {
        return !source.ContainsAnyExcept(SearchValuesCache.s_upperCaseHexChars);
    }

    internal static bool IsValidLowerHex(ReadOnlySpan<byte> source)
    {
        return !source.ContainsAnyExcept(SearchValuesCache.s_lowerCaseHexBytes);
    }

    internal static bool IsValidUpperHex(ReadOnlySpan<byte> source)
    {
        return !source.ContainsAnyExcept(SearchValuesCache.s_upperCaseHexBytes);
    }
}

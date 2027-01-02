// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Memory;

// Adapted from https://github.com/dotnet/runtime/blob/main/src/libraries/Common/src/System/Collections/Generic/ArrayBuilder.cs
// and https://github.com/dotnet/runtime/blob/main/src/libraries/Common/src/System/Text/ValueStringBuilder.cs
// Copyright (c) .NET Foundation and Contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Holds the defaults that every <see cref="ArrayBuilder{T}"/> shares.
/// </summary>
internal static class ArrayBuilder
{
    internal const int DefaultOwnedCapacity = 256;
    internal const int DefaultRentedCapacity = 1024;
    internal const string RefStructDiagnosticId = "AXIOTYPIC001";
}

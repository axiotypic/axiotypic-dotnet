// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Numerics;

/// <summary>The error that the row and cell enumerators of both frame types share.</summary>
internal static class RowEnumeration
{
    [DoesNotReturn]
    public static void ThrowInvalid()
    {
        throw new InvalidOperationException("Enumeration has not started or has already finished.");
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Collections.Generic;

internal static class CopyDestination
{
    // Framework collections use different names for the same arguments. Keep the caller's parameter names.
    public static void Validate(Array array, int index, [CallerArgumentExpression(nameof(index))] string? indexName = null)
    {
        ArgumentNullException.ThrowIfNull(array);
        ArgumentOutOfRangeException.ThrowIfNegative(index, indexName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, array.Length, indexName);
    }
}

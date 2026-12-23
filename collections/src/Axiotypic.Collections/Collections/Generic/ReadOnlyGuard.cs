// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// The error that the collections in this library give when a caller tries to change a read-only one.
/// </summary>
internal static class ReadOnlyGuard
{
    public static NotSupportedException Error()
    {
        return new("Cannot change a read-only collection.");
    }

    public static void ThrowIf(bool isReadOnly)
    {
        if (isReadOnly)
        {
            throw Error();
        }
    }
}

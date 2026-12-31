// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.MachineLearning;

internal static class ReadOnlyLists
{
    internal static void TryReplaceFirst<T>(IReadOnlyList<T> values, T replacement)
    {
        try
        {
            if (values is ICollection { SyncRoot: IList<T> storage })
            {
                storage[0] = replacement;
            }
        }
        catch (NotSupportedException)
        {
            // Immutable collections can refuse the synchronization object or the write.
        }
    }
}

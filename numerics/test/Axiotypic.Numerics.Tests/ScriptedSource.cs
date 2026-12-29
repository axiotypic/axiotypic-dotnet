// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// Returns the given words in order, then throws. A test therefore fails if a sampler takes too many words.
/// </summary>
internal sealed class ScriptedSource(params ulong[] words) : RandomSource
{
    /// <summary>Gets the number of words taken.</summary>
    public int Used { get; private set; }

    public override ulong NextUInt64()
    {
        var word = words[Used];
        Used++;
        return word;
    }
}

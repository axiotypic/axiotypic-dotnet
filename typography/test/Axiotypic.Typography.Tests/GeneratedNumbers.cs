// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Numbers that look random and are the same on every run.
/// </summary>
internal sealed class GeneratedNumbers(ulong state)
{
    /// <summary>
    /// Gets the next number from 0 up to, but not including, <paramref name="end"/>.
    /// </summary>
    public int Next(int end)
    {
        // SplitMix64, by Sebastiano Vigna, which he placed in the public domain.
        state += 0x9E3779B97F4A7C15;
        var z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return (int)((z ^ (z >> 31)) % (ulong)end);
    }
}

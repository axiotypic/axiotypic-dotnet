// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Gives the listed uniform values in order, so that a test can choose each random decision.</summary>
internal sealed class SequenceSource(params double[] values) : IRandomSource
{
    private int _index;

    public ulong NextUInt64() => (ulong)(values[_index++] * (1UL << 53)) << 11;
    public uint NextUInt32() => throw new NotSupportedException();
}

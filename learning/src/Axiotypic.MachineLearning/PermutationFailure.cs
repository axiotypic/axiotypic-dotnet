// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>A permutation whose score is unknown.</summary>
public sealed class PermutationFailure
{
    internal PermutationFailure(int index, Exception? error)
    {
        Index = index;
        Error = error;
    }

    /// <summary>Gets the zero-based permutation. Pass it to <see cref="OutcomePermutationTest.SourceRows"/> to repeat it.</summary>
    public int Index { get; }

    /// <summary>Gets what the procedure threw, or null if it returned NaN.</summary>
    public Exception? Error { get; }
}

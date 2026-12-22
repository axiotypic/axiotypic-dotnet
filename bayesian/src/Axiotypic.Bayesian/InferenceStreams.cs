// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

// These identifiers are part of the replay format. Never renumber or recycle them.
internal enum InferenceOperation : uint
{
    Fit = 1,
    Update = 2,
    Move = 3,
    Prior = 4,
    Predict = 5,
    Resample = 6,
    UpdatePredict = 7,
}

internal static class InferenceStreams
{
    internal const string Scheme = "philox4x64-10-v1";

    // The full update number belongs in the seed. Only the chain uses the 32-bit child index.
    internal static IRandomSource Create(ulong seed, InferenceOperation operation, long update, long chain)
    {
        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(update);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(update, (long)uint.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegative(chain);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(chain, (long)uint.MaxValue);

        var key = ((UInt128)(uint)operation << 96) | ((UInt128)update << 64) | seed;
        return new Philox(key, (uint)chain);
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Axiotypic.Learning;

/// <summary>Settings shared by the steps of one training or validation run.</summary>
public sealed record FitOptions
{
    /// <summary>Creates a run configuration. Validation executes folds serially by default.</summary>
    public FitOptions(ulong? seed = null, int maxDegreeOfParallelism = 1)
    {
        Seed = seed;
        MaxDegreeOfParallelism = maxDegreeOfParallelism;
    }

    /// <summary>Seed for reproducible random choices, or null to choose a fresh seed per run.</summary>
    public ulong? Seed { get; init; }

    /// <summary>Maximum number of concurrent workers for the whole run. Must be positive.</summary>
    public int MaxDegreeOfParallelism { get; init; }

    internal static FitOptions Resolve(FitOptions? options)
    {
        options ??= new FitOptions();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxDegreeOfParallelism);
        if (options.Seed.HasValue)
        {
            return options;
        }

        Span<byte> bytes = stackalloc byte[sizeof(ulong)];
        RandomNumberGenerator.Fill(bytes);
        return options with { Seed = BinaryPrimitives.ReadUInt64LittleEndian(bytes) };
    }
}

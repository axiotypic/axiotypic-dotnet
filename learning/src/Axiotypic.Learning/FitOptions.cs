// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Axiotypic.Learning;

/// <summary>Settings shared by the steps of one training or validation run.</summary>
public sealed record FitOptions
{
    /// <summary>Seed for reproducible random choices, or null to choose a fresh seed per run.</summary>
    public ulong? Seed { get; init; }

    /// <summary>
    /// Maximum number of concurrent workers for the whole run. Must be positive. The default is 1, so validation
    /// runs its folds one at a time.
    /// </summary>
    public int MaxDegreeOfParallelism { get; init; } = 1;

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

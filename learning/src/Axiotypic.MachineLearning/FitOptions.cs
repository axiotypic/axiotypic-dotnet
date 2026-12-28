// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Axiotypic.MachineLearning;

/// <summary>Settings shared by the steps of one training or validation run.</summary>
/// <remarks>
/// The source generator for configuration binding, which trimmed and Native AOT programs use, does not set these
/// properties and gives no warning. In such a program, read the values from the configuration and set them yourself.
/// </remarks>
public sealed record FitOptions
{
    /// <summary>Seed for reproducible random choices, or null to choose a fresh seed per run.</summary>
    public ulong? Seed { get; init; }

    /// <summary>
    /// Maximum number of concurrent workers for the whole run. Must be positive. The default is 1. Validation uses the
    /// workers to run folds at the same time, and each fold then fits with one. Outside validation, some fits, such as
    /// ridge regression and trees, use them for part of their work if the training data are large enough. The number of
    /// workers does not change a result.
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

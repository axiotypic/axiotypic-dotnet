// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>Creates independent, reproducible Philox streams for indexed jobs.</summary>
/// <remarks>
/// Each job has its own key, as in the multistream approach in section 5.1 of
/// <see href="https://doi.org/10.1145/2063384.2063405">Salmon, Moraes, Dror and Shaw (2011)</see>. <see cref="Philox"/>
/// gives the source of the method that makes the key from a seed.
/// </remarks>
public static class PhiloxStreams
{
    /// <summary>Identifier of the seed layout and generator used for replay.</summary>
    public const string Scheme = "philox4x64-10-v1";

    /// <summary>Creates a fresh generator for an operation, run and zero-based logical job.</summary>
    /// <remarks>
    /// Use one generator per job. The 128-bit seed packs the operation in bits 96–127, the run in bits 64–95
    /// and the supplied seed in bits 0–63. The job is the 32-bit child index, including for job zero.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The operation is unknown or <see cref="RandomStreamOperation.None"/>, or the run or job does not fit.
    /// </exception>
    public static Philox Create(ulong seed, RandomStreamOperation operation, long run = 0, long job = 0)
    {
        Validate(operation, run, job);

        var packedSeed = ((UInt128)(uint)operation << 96) | ((UInt128)run << 64) | seed;
        return new Philox(packedSeed, (uint)job);
    }

    internal static void Validate(RandomStreamOperation operation, long run, long job,
        [CallerArgumentExpression(nameof(job))] string? jobName = null)
    {
        if (operation == RandomStreamOperation.None || !Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "The operation is unknown.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(run);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(run, (long)uint.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegative(job, jobName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(job, (long)uint.MaxValue, jobName);
    }
}

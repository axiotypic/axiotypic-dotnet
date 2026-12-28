// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

/// <summary>Creates independent, reproducible Philox streams for indexed jobs.</summary>
public static class PhiloxStreams
{
    /// <summary>Identifier of the seed layout and generator used for replay.</summary>
    public const string Scheme = "philox4x64-10-v1";

    /// <summary>Creates a fresh generator for an operation, run and zero-based logical job.</summary>
    /// <remarks>Use one generator per job. Run and job must each fit in an unsigned 32-bit word.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The operation is unknown or <see cref="RandomStreamOperation.None"/>, or the run or job does not fit.
    /// </exception>
    public static Philox Create(ulong seed, RandomStreamOperation operation, long run = 0, long job = 0)
    {
        Validate(operation, run, job);

        var key = ((UInt128)(uint)operation << 96) | ((UInt128)run << 64) | seed;
        return new Philox(key, (uint)job);
    }

    internal static void Validate(RandomStreamOperation operation, long run, long job)
    {
        if (operation == RandomStreamOperation.None || !Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "The operation is unknown.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(run);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(run, (long)uint.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNegative(job);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(job, (long)uint.MaxValue);
    }
}

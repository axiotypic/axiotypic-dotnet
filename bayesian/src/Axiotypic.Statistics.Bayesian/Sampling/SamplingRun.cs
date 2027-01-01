// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>The result of a recorded run. A failed run contains no draws.</summary>
public sealed class SamplingRun
{
    internal SamplingRun(SamplingRecord record, NutsSample? sample, Exception? failure)
    {
        ArgumentNullException.ThrowIfNull(record);
        if ((sample is not null) != record.Succeeded)
        {
            throw new ArgumentException("Supply a sample exactly when the record reports success.", nameof(sample));
        }

        if ((failure is null) != record.Succeeded)
        {
            throw new ArgumentException("Supply an error exactly when the record reports failure.", nameof(failure));
        }

        Record = record;
        Sample = sample;
        Failure = failure;
        Succeeded = record.Succeeded;
    }

    /// <summary>Copies the result, and puts the name of the target in its record. The sample then has the new record too.</summary>
    internal SamplingRun WithTarget(string target)
    {
        var record = Record.WithTarget(target);
        if (Sample is not null)
        {
            Sample.Record = record;
        }

        return new(record, Sample, Failure);
    }

    /// <summary>Gets the private record even when a starting point was rejected or a chain failed.</summary>
    public SamplingRecord Record { get; }
    /// <summary>True if all chains completed and <see cref="Sample"/> is available. Otherwise, read <see cref="Failure"/>.</summary>
    [MemberNotNullWhen(true, nameof(Sample))]
    [MemberNotNullWhen(false, nameof(Failure))]
    public bool Succeeded { get; }
    /// <summary>Gets all chains, or null on failure.</summary>
    public NutsSample? Sample { get; }
    /// <summary>Gets the initialization or chain error, or null on success.</summary>
    public Exception? Failure { get; }
}

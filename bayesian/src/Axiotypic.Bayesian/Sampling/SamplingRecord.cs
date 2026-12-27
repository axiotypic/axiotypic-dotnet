// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Bayesian.Sampling;

/// <summary>The result of evaluating a candidate starting position.</summary>
public enum StartStatus
{
    /// <summary>The position and its gradient were usable.</summary>
    Accepted,
    /// <summary>The log density was not finite.</summary>
    NonfiniteDensity,
    /// <summary>The log density was finite but its gradient was not.</summary>
    NonfiniteGradient,
}

/// <summary>A private unconstrained position in attempt order and the reason for accepting or rejecting it.</summary>
public sealed record StartAttempt(ImmutableArray<double> Position, StartStatus Status);

/// <summary>Adaptation and diagnostics for discarded transitions only. The final metric is in coordinate order.</summary>
public sealed record WarmupRecord(double InitialStepSize, double StepSize, ImmutableArray<double> InverseMass,
    int MassUpdates, double MeanAcceptance, int Divergences, int MaximumDepthHits, long LeapfrogSteps);

/// <summary>One logical chain's initialization attempts and any completed warm-up, with no draws.</summary>
public sealed record SamplingChainRecord(ImmutableArray<StartAttempt> Attempts, WarmupRecord? Warmup);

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

/// <summary>Private NUTS settings, stream assignments, initial positions and adaptation in chain order.</summary>
/// <remarks>Contains sensitive coordinates. Save separately from a posterior. Requires the same target for replay.</remarks>
public sealed class SamplingRecord
{
    private static readonly SavedFormat s_format = new("axiotypic.sampling-record", 1);

    internal SamplingRecord(SamplingData data) => Data = data;

    private SamplingData Data { get; }

    /// <summary>Gets all requested settings including the worker limit.</summary>
    public NutsOptions Options => Data.Options;
    /// <summary>Gets the resolved worker budget for sharing work within chains.</summary>
    public int WorkerBudget => Data.WorkerBudget;
    /// <summary>Gets the stream assignment, independent of starting positions and worker count.</summary>
    public PhiloxStreamRange Streams => new(Options.Seed, InferenceOperation.Fit, Options.Chains);
    /// <summary>Gets the initialization rule, including the version of the random-start algorithm.</summary>
    public string Initialization => Data.Initialization;
    /// <summary>Gets the chain histories in child order. An unattempted chain has no attempts.</summary>
    public ImmutableArray<SamplingChainRecord> Chains => Data.Chains;
    /// <summary>Whether all chains completed sampling.</summary>
    public bool Succeeded => Data.Succeeded;

    /// <summary>Reruns against the supplied target. Generated starts consume the original prefix of each stream.</summary>
    /// <remarks>Only the execution limit can be overridden. This does not verify the identity of the target.</remarks>
    public SamplingRun Replay(ILogDensity target, int? maxDegreeOfParallelism = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.CoordinateCount != Data.Coordinates)
        {
            throw new ArgumentException("The dimension differs from the recorded target.", nameof(target));
        }

        var options = maxDegreeOfParallelism is int workers ? Options with { MaxDegreeOfParallelism = workers } : Options;
        var starts = Initialization == SamplingData.Supplied
            ? Data.SuppliedPositions.Select(position => position.ToArray()).ToArray() : null;
        return NutsSampler.SampleRecorded(target, options, starts, cancellationToken);
    }

    /// <summary>Writes a private record including all supplied and attempted starts, leaving the stream open.</summary>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        SavedFile.Write(destination, s_format, SavedTrainingData.None, writer =>
        {
            writer.WriteStartObject();
            s_format.Write(writer);
            writer.WritePropertyName("sampling");
            JsonSerializer.Serialize(writer, Data, SamplingJson.Default.SamplingData);
            writer.WriteEndObject();
        }, [], limits ?? SavedFileLimits.Default);

    /// <summary>Reads the complete private record, leaving the stream open.</summary>
    /// <exception cref="FormatException">The file is damaged, unsupported or exceeds a limit.</exception>
    public static SamplingRecord Load(Stream source, SavedFileLimits? limits = null)
    {
        var content = SavedFile.Read(source, s_format, limits ?? SavedFileLimits.Default).Content;
        content.CheckObject("format", "version", "sampling");
        try
        {
            var json = content.Required("sampling").Value;
            var data = json.Deserialize(SamplingJson.Default.SamplingData);
            // A missing option must not acquire a new default on reload.
            if (data is null || !data.IsValid()
                || json.GetProperty(nameof(Options)).GetPropertyCount() != SamplingJson.Default.NutsOptions.Properties.Count)
            {
                throw new FormatException("Inconsistent sampling record.");
            }

            return new(data);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new FormatException("Invalid sampling record.", error);
        }
    }
}

internal sealed record SamplingData(NutsOptions Options, int WorkerBudget, int Coordinates, string Scheme,
    RandomStreamOperation Operation, long Run, long First, int Count, string Initialization,
    ImmutableArray<ImmutableArray<double>> SuppliedPositions, ImmutableArray<SamplingChainRecord> Chains, bool Succeeded)
{
    internal const string Generated = "uniform-minus2-plus2-v1";
    internal const string Supplied = "supplied-v1";

    internal bool IsValid()
    {
        if (Options is null || Scheme != InferenceStreams.Scheme || Operation != InferenceOperation.Fit || Run != 0
            || First != 0 || Count != Options.Chains || Count <= 0 || Chains.IsDefault || Chains.Length != Count
            || WorkerBudget <= 0 || (Options.MaxDegreeOfParallelism != -1 && WorkerBudget != Options.MaxDegreeOfParallelism)
            || Coordinates <= 0 || Options.Warmup <= 0 || Options.Draws <= 0 || Options.MaxDepth is < 1 or > 30
            || Options.TargetAcceptance is not (> 0 and < 1) || !Positive(Options.MaxEnergyIncrease)
            || (Options.InitialStepSize is double step && !Positive(step))
            || Initialization is not (Generated or Supplied) || SuppliedPositions.IsDefault
            || SuppliedPositions.Length != (Initialization == Supplied ? Count : 0))
        {
            return false;
        }

        for (var i = 0; i < Chains.Length; i++)
        {
            var chain = Chains[i];
            if (chain is null || chain.Attempts.IsDefault
                || chain.Attempts.Length > (Initialization == Supplied ? 1 : NutsSampler.StartTries)
                || (Initialization == Supplied && !ValidPosition(SuppliedPositions[i])))
            {
                return false;
            }

            var accepted = false;
            foreach (var attempt in chain.Attempts)
            {
                if (accepted || attempt is null || !Enum.IsDefined(attempt.Status) || !ValidPosition(attempt.Position)
                    || (Initialization == Supplied && !attempt.Position.SequenceEqual(SuppliedPositions[i])))
                {
                    return false;
                }

                accepted = attempt.Status == StartStatus.Accepted;
            }

            if (chain.Warmup is not { } warm)
            {
                if (Succeeded)
                {
                    return false;
                }

                continue;
            }

            if (!accepted || !Positive(warm.StepSize) || !Positive(warm.InitialStepSize)
                || (Options.InitialStepSize is double initial && warm.InitialStepSize != initial)
                || warm.InverseMass.IsDefault || warm.InverseMass.Length != Coordinates || !warm.InverseMass.All(Positive)
                || warm.MeanAcceptance is not (>= 0 and <= 1) || warm.MassUpdates < 0 || warm.MassUpdates > Options.Warmup
                || ((!Options.AdaptMass || Options.Warmup < 20) && warm.MassUpdates != 0)
                || warm.Divergences < 0 || warm.MaximumDepthHits < 0 || warm.LeapfrogSteps < Options.Warmup
                || (long)warm.Divergences + warm.MaximumDepthHits > Options.Warmup)
            {
                return false;
            }
        }

        return true;

        bool ValidPosition(ImmutableArray<double> values) =>
            !values.IsDefault && values.Length == Coordinates && values.All(double.IsFinite);

        static bool Positive(double value) => double.IsFinite(value) && value > 0;
    }
}

[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SamplingData))]
internal sealed partial class SamplingJson : JsonSerializerContext;

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Bayesian.Sampling;

/// <summary>Private NUTS settings, stream assignments, initial positions and adaptation in chain order.</summary>
/// <remarks>
/// <para>
/// A record describes how to start and tune the chains. It can contain parameter values
/// even when a run fails. Keep it private. To reuse the results without sampling again,
/// save the posterior draws instead.
/// </para>
/// Replay requires the same target density. Save the record separately from the posterior.
/// </remarks>
public sealed class SamplingRecord
{
    private static readonly SavedFormat s_format = new("axiotypic.sampling-record", 1);

    // Version 2 adds the target. A record without one still gives a file of version 1, which older code can read.
    private static readonly SavedFormat s_targetFormat = new("axiotypic.sampling-record", 2);

    internal SamplingRecord(SamplingData data) => Data = data;

    private SamplingData Data { get; }

    /// <summary>Gets the number of coordinates of the recorded target.</summary>
    internal int CoordinateCount => Data.Coordinates;

    /// <summary>Gets the name of the target from <see cref="LogitTarget"/>, or null if nothing says which target it was.</summary>
    internal string? Target => Data.Target;

    /// <summary>Copies the record with the name of its target.</summary>
    internal SamplingRecord WithTarget(string target) => new(Data with { Target = target });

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
    /// <remarks>
    /// Only the execution limit can be overridden. Check the target and the cost of the recorded settings before
    /// replay. Loading checks the file structure and limits, but cannot verify the target or bound the work of a fit.
    /// This method checks only the number of coordinates, and another target can have the same number. The new record does not
    /// say which target it used. For a run of an analysis plan, <see cref="BayesianLogit.Replay"/> checks the target first.
    /// </remarks>
    public SamplingRun Replay(ILogDensity target, int? maxDegreeOfParallelism = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.CoordinateCount != CoordinateCount)
        {
            throw new ArgumentException("The dimension differs from the recorded target.", nameof(target));
        }

        var options = maxDegreeOfParallelism is int workers ? Options with { MaxDegreeOfParallelism = workers } : Options;
        var starts = Initialization == SamplingData.Supplied
            ? Data.SuppliedPositions.Select(position => position.ToArray()).ToArray() : null;
        return NutsSampler.SampleRecorded(target, options, starts, cancellationToken);
    }

    /// <summary>Writes a private record including all supplied and attempted starts, leaving the stream open.</summary>
    public void Save(Stream destination, SavedFileLimits? limits = null)
    {
        // The name of the target is a hash of the rows.
        var (format, trainingData) = Target is null ? (s_format, SavedTrainingData.None) : (s_targetFormat, SavedTrainingData.Derived);
        SavedFile.Write(destination, format, trainingData, writer =>
        {
            writer.WriteStartObject();
            format.Write(writer);
            writer.WritePropertyName("sampling");
            JsonSerializer.Serialize(writer, Data, SamplingJson.Default.SamplingData);
            writer.WriteEndObject();
        }, [], limits ?? SavedFileLimits.Default);
    }

    /// <summary>Reads the complete private record, leaving the stream open.</summary>
    /// <remarks>Checks the order of initialization and each generated position against its stream.
    /// Loading cannot verify the target or the result of evaluating it.</remarks>
    /// <exception cref="FormatException">The file is damaged, unsupported or exceeds a limit.</exception>
    public static SamplingRecord Load(Stream source, SavedFileLimits? limits = null)
    {
        var file = SavedFile.Read(source, s_targetFormat, limits ?? SavedFileLimits.Default);
        var content = file.Content;
        var hasTarget = s_targetFormat.Check(content) == s_targetFormat.Version;
        content.CheckObject("format", "version", "sampling");
        try
        {
            var json = content.Required("sampling").Value;
            var data = json.Deserialize(SamplingJson.Default.SamplingData);
            // A missing option must not acquire a new default on reload.
            if (data is null || !data.IsValid() || json.TryGetProperty(nameof(SamplingData.Target), out _) != hasTarget
                || (data.Target is not null) != hasTarget
                || file.TrainingData != (hasTarget ? SavedTrainingData.Derived : SavedTrainingData.None)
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
    ImmutableArray<ImmutableArray<double>> SuppliedPositions, ImmutableArray<SamplingChainRecord> Chains, bool Succeeded,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Target = null)
{
    internal const string Generated = "uniform-minus2-plus2-v1";
    internal const string Supplied = "supplied-v1";

    internal bool IsValid()
    {
        if (Options is null || Options.FindInvalid() is not null || Scheme != InferenceStreams.Scheme || Operation != InferenceOperation.Fit || Run != 0
            || First != 0 || Count != Options.Chains || Chains.IsDefault || Chains.Length != Count
            || WorkerBudget <= 0 || (Options.MaxDegreeOfParallelism != -1 && WorkerBudget != Options.MaxDegreeOfParallelism)
            || Coordinates <= 0 || (long)Coordinates * Options.Draws > Array.MaxLength
            || Initialization is not (Generated or Supplied) || SuppliedPositions.IsDefault
            || SuppliedPositions.Length != (Initialization == Supplied ? Count : 0)
            || (Target is not null && !LogitTarget.IsValid(Target)))
        {
            return false;
        }

        // A transition attempts at least one step. Reaching the depth limit requires every doubling.
        var fullTree = NutsTrajectory.CompleteSteps(Options.MaxDepth);
        var allStarted = true;
        var anyWarmup = false;
        for (var i = 0; i < Chains.Length; i++)
        {
            var chain = Chains[i];
            if (chain is null || chain.Attempts.IsDefault
                || chain.Attempts.Length > (Initialization == Supplied ? 1 : NutsSampler.StartTries)
                || (!allStarted && !chain.Attempts.IsEmpty)
                || (Initialization == Supplied && !ValidPosition(SuppliedPositions[i])))
            {
                return false;
            }

            // Each chain consumes the prefix of its own stream, including every rejected attempt.
            var stream = Initialization == Generated && !chain.Attempts.IsEmpty
                ? InferenceStreams.Create(Options.Seed, Operation, Run, i) : null;
            var accepted = false;
            foreach (var attempt in chain.Attempts)
            {
                if (accepted || attempt is null || !Enum.IsDefined(attempt.Status) || !ValidPosition(attempt.Position)
                    || (stream is null ? !attempt.Position.SequenceEqual(SuppliedPositions[i])
                        : !MatchesStream(attempt.Position, stream)))
                {
                    return false;
                }

                accepted = attempt.Status == StartStatus.Accepted;
            }

            allStarted &= accepted;
            if (chain.Warmup is not { } warm)
            {
                if (Succeeded)
                {
                    return false;
                }

                continue;
            }

            anyWarmup = true;
            if (!NutsTrajectory.IsValidStepSize(warm.StepSize) || !NutsTrajectory.IsValidStepSize(warm.InitialStepSize)
                || (Options.InitialStepSize is double initial && warm.InitialStepSize != initial)
                || !ValidMass(warm) || warm.MeanAcceptance is not (>= 0 and <= 1)
                || warm.Divergences < 0 || warm.MaximumDepthHits < 0
                || (long)warm.Divergences + warm.MaximumDepthHits > Options.Warmup
                || warm.LeapfrogSteps < Options.Warmup + warm.MaximumDepthHits * (fullTree - 1)
                || warm.LeapfrogSteps > Options.Warmup * fullTree)
            {
                return false;
            }
        }

        // Starts are serial. Warm-up can finish in any order, but only after all starts succeeded.
        return !anyWarmup || allStarted;

        bool ValidPosition(ImmutableArray<double> values) =>
            !values.IsDefault && values.Length == Coordinates && values.All(double.IsFinite);

        static bool MatchesStream(ImmutableArray<double> position, Philox stream)
        {
            foreach (var value in position)
            {
                if (value != NutsSampler.DrawStartCoordinate(stream))
                {
                    return false;
                }
            }

            return true;
        }

        bool ValidMass(WarmupRecord warm)
        {
            if (warm.InverseMass.IsDefault || warm.InverseMass.Length != Coordinates)
            {
                return false;
            }

            // The recorded sampler always starts at unit mass. Only a completed window can change it.
            if (!Options.AdaptMass || Options.Warmup < MassAdaptation.MinimumIterations)
            {
                return warm.MassUpdates == 0 && !warm.InverseMass.AsSpan().ContainsAnyExcept(1.0);
            }

            return warm.MassUpdates > 0 && warm.MassUpdates <= Options.Warmup
                && warm.InverseMass.All(value => double.IsFinite(value) && value > 0);
        }
    }
}

[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false)]
[JsonSerializable(typeof(SamplingData))]
internal sealed partial class SamplingJson : JsonSerializerContext;

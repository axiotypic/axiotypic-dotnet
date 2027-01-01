// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Simulation;

/// <summary>What a page knows about a simulation, before, during and after it.</summary>
/// <param name="Inputs">The inputs that it belongs to.</param>
public sealed record SimulationState(StudyInputs Inputs)
{
    /// <summary>The sizes that have finished, from small to large.</summary>
    public ImmutableArray<SimulatedSize> Finished { get; init; } = [];

    /// <summary>The size that runs now, or null.</summary>
    public int? Running { get; init; }

    /// <summary>The number of studies of the running size that have finished.</summary>
    public int FinishedStudies { get; init; }

    /// <summary>Whether a person stopped the simulation before every size was finished.</summary>
    public bool IsStopped { get; init; }

    /// <summary>Whether these results also hold for other inputs. Not every input changes a simulation.</summary>
    /// <param name="inputs">The other inputs.</param>
    public bool IsFor(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return KeepUsed(inputs) == KeepUsed(Inputs);

        static StudyInputs KeepUsed(StudyInputs inputs) => inputs with
        {
            Analysis = default,
            Claim = default,
            Level = 0,
            Size = 0,
            TargetPercent = 0,
            GainStandardDeviation = inputs.GainIsUncertain ? inputs.GainStandardDeviation : 0,
        };
    }

    /// <summary>How much of the whole simulation has finished, from 0 to 1.</summary>
    public double Share
    {
        get
        {
            double studies = PosteriorSimulation.StudiesPerSize(Inputs);
            return double.Min(1, (Finished.Length + (FinishedStudies / studies)) / Inputs.GetSizes().Length);
        }
    }
}

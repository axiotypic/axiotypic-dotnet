// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Kinds;
using StudyDesigner.Core.Pages;

namespace StudyDesigner.Core.Simulation;

/// <summary>The simulation of a study of means with a Bayesian analysis.</summary>
/// <param name="Inputs">The inputs that it belongs to.</param>
public sealed record SimulationState(MeansInputs Inputs) : PageSimulation
{
    /// <summary>The sizes that have finished, from small to large.</summary>
    public ImmutableArray<SimulatedSize> Finished { get; init; } = [];

    /// <summary>The size that runs now, or null.</summary>
    public int? Running { get; init; }

    /// <summary>The number of studies of the running size that have finished.</summary>
    public int FinishedStudies { get; init; }

    /// <summary>Whether a person stopped the simulation before every size was finished.</summary>
    public bool IsStopped { get; init; }

    /// <inheritdoc/>
    public override bool IsFor(StudyInputs inputs)
    {
        return inputs is MeansInputs means && KeepUsed(means) == KeepUsed(Inputs);

        static MeansInputs KeepUsed(MeansInputs inputs) => inputs with
        {
            Analysis = default,
            TTest = new(),
            Target = new(),
            Expected = inputs.Expected with
            {
                GainStandardDeviation = inputs.Expected.GainIsUncertain ? inputs.Expected.GainStandardDeviation : 0,
            },
        };
    }

    /// <inheritdoc/>
    public override StudyPage CreatePage(StudyInputs inputs) => inputs is MeansInputs means
        ? SimulationPage.Create(this with { Inputs = means })
        : throw new ArgumentException("The simulation is for a study of means.", nameof(inputs));

    /// <inheritdoc/>
    public override async Task<PageSimulation> RunAsync(
        Action<PageSimulation> report, int workers, CancellationToken cancellationToken = default) =>
        await SimulationRun.RunAsync(Inputs, report, workers, cancellationToken).ConfigureAwait(false);

    /// <summary>How much of the whole simulation has finished, from 0 to 1.</summary>
    public double Share
    {
        get
        {
            double studies = PosteriorSimulation.StudiesPerSize(Inputs);
            return double.Min(1, (Finished.Length + (FinishedStudies / studies)) / Inputs.Bayesian.GetSizes().Length);
        }
    }
}

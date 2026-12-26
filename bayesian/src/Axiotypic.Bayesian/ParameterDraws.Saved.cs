// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Bayesian;

public closed partial class ParameterDraws
{
    private protected ParameterDraws(SavedDraws saved)
        : base(saved.Variables, saved.Importance, saved.Lineage is not null
            ? saved.SeparateChains ? RowOrder.SelectedWithinChains : RowOrder.SelectedAcrossChains
            : saved.Import is { MoveCount: > 0 } ? RowOrder.SelectedWithinChains : RowOrder.Steps)
    {
        Seed = saved.Seed;
        Parameters = Array.AsReadOnly(saved.Parameters);
        MoveCount = saved.MoveCount;
        Lineage = saved.Lineage;
        RowIds = saved.RowIds;
        Sampler = saved.Sampler;
        Import = saved.Import;
        IsReloaded = true;
        KnownParameterCount = saved.Importance is null && saved.Lineage is null ? Parameters.Count : 0;
    }

    /// <summary>Gets what a saved file keeps from the training rows.</summary>
    /// <remarks>
    /// This is <see cref="SavedTrainingData.Derived"/> if the draws include a latent curve or a log likelihood, which has
    /// a value for each training row, and <see cref="SavedTrainingData.None"/> otherwise. A curve counts under any name if you
    /// record its <c>Values</c>. A curve from <c>At</c> does not count, and neither does a calculation of your own with a
    /// value for each row, such as a fitted probability. A file with <see cref="SavedTrainingData.None"/> is not
    /// anonymous. Group keys can be names, and a group effect describes one group. An imported variable always counts as
    /// <see cref="SavedTrainingData.Derived"/>, because its file does not say what it is.
    /// </remarks>
    public SavedTrainingData TrainingData => this is Posterior { LogLikelihoods.Count: > 0 } ||
        Variables.Any(variable => variable.IsImported || variable.Dimension is { HasTrainingRows: true })
        ? SavedTrainingData.Derived : SavedTrainingData.None;

    /// <summary>Saves the draws, their labels, their weights and their diagnostics, and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing if the draws cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for <see cref="SavedFileLimits.Default"/>.</param>
    /// <remarks>
    /// The file does not hold the model, the training data or, after an update, the draws of the original fit.
    /// </remarks>
    /// <exception cref="NotSupportedException">
    /// A group key or its comparer has no saved form, the file would be larger than a limit, or the draws hold the
    /// independent normals or the coefficients of an approximate curve, because a file has no place for its interval.
    /// </exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        PosteriorFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Loads draws that <see cref="Save"/> wrote, and leaves the stream open.</summary>
    /// <typeparam name="TDraws">
    /// The type of the saved draws, such as <see cref="Posterior"/>, or <see cref="ParameterDraws"/> to accept any.
    /// </typeparam>
    /// <param name="source">The stream, which must end where the file ends.</param>
    /// <param name="limits">The limits that the file must meet, or null for <see cref="SavedFileLimits.Default"/>.</param>
    /// <remarks>Summaries and updates give the same results as before the draws were saved.</remarks>
    /// <exception cref="FormatException">
    /// The file is damaged, unknown or larger than a limit, or it holds another type of draws.
    /// </exception>
    public static TDraws Load<TDraws>(Stream source, SavedFileLimits? limits = null) where TDraws : ParameterDraws
    {
        var draws = PosteriorFormat.Load(source, limits ?? SavedFileLimits.Default);
        return draws as TDraws ?? throw SavedFileError.Load(SavedFileError.UnsupportedContent,
            $"The file holds a '{draws.GetType().Name}', not a '{typeof(TDraws).Name}'.");
    }
}

/// <summary>The checked parts of a file that every kind of draws has.</summary>
internal sealed record SavedDraws(ulong Seed, PosteriorVariable[] Variables, ParameterBlock[] Parameters, int MoveCount,
    SamplerDiagnostics? Sampler = null, ImportanceWeights? Importance = null, ParticleLineage? Lineage = null,
    int[]? RowIds = null, ImportedRun? Import = null, bool SeparateChains = false);

public sealed partial class Posterior
{
    internal Posterior(SavedDraws saved) : base(saved)
    {
    }
}

public sealed partial class UpdatedPosterior
{
    internal UpdatedPosterior(SavedDraws saved, UpdateDiagnostics diagnostics) : base(saved) =>
        UpdateDiagnostics = diagnostics;
}

public sealed partial class ResampledPosterior
{
    internal ResampledPosterior(SavedDraws saved, UpdateDiagnostics update, ResamplingDiagnostics resampling,
        MoveDiagnostics? moves, int[] ancestors) : base(saved)
    {
        UpdateDiagnostics = update;
        ResamplingDiagnostics = resampling;
        MoveDiagnostics = moves;
        Ancestors = Array.AsReadOnly(ancestors);
    }
}

public sealed partial class PosteriorVariable
{
    /// <summary>Restores a variable from arrays in [chain, draw, element] order.</summary>
    internal PosteriorVariable(int chains, int draws, ParameterBlock block, bool derived, ReadOnlySpan<double> values,
        ReadOnlySpan<double> coordinates)
        : this(draws, block, derived, Split(values, chains),
            block.Transform == ParameterTransform.Identity ? null : Split(coordinates, chains))
    {
    }

    /// <summary>Restores a variable from one array in [draw, element] order for each chain, and keeps the arrays.</summary>
    internal PosteriorVariable(int draws, ParameterBlock block, bool derived, double[][] values, double[][]? coordinates)
    {
        Name = block.Name;
        Length = block.Length;
        Dimension = block.Dimension;
        Schema = block.Schema;
        IsDeterministic = derived;
        DrawsPerChain = draws;
        _values = values;
        _positions = coordinates;
        KeepsLogOdds = block.Transform == ParameterTransform.Logit;
    }

    internal double[] PackValues() => Pack(_values, DrawsPerChain * Length);

    /// <summary>Copies the unconstrained coordinates. A chain with no live draw never stored any, so it has zeros.</summary>
    internal double[] PackCoordinates() => Pack(_positions ?? new double[]?[Chains], DrawsPerChain * Length);

    private static double[][] Split(ReadOnlySpan<double> values, int chains)
    {
        var parts = new double[chains][];
        var size = values.Length / chains;
        for (var i = 0; i < chains; i++)
        {
            parts[i] = values.Slice(i * size, size).ToArray();
        }

        return parts;
    }

    /// <summary>Joins one array of the given size for each chain. A missing one gives zeros.</summary>
    internal static double[] Pack(double[]?[] parts, int size)
    {
        var values = new double[parts.Length * size];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i]?.CopyTo(values, i * size);
        }

        return values;
    }
}

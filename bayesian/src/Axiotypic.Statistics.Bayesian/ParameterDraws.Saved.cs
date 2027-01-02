// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Bayesian;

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
        KnownParameterCount = saved.TunedParameters
            ?? (saved.Importance is null && saved.Lineage is null ? Parameters.Count : 0);
        Responses = saved.Responses ?? [];
    }

    /// <summary>Gets what a saved file keeps from the training rows.</summary>
    /// <remarks>
    /// This is <see cref="SavedTrainingData.Derived"/> for a latent curve, a log likelihood by row or group, or an
    /// imported variable, and <see cref="SavedTrainingData.None"/> otherwise. Imported variables count because their
    /// file does not say what they represent. A curve counts under any name if you record its <c>Values</c>.
    /// A curve from <c>At</c> does not count, and neither does a calculation of your own with a value for each row,
    /// such as a fitted probability. A file with <see cref="SavedTrainingData.None"/> is not anonymous. Group keys
    /// can be names, and a group effect describes one group. The file also holds the names of the responses.
    /// </remarks>
    public SavedTrainingData TrainingData => this is Posterior { LogLikelihoods.Count: > 0 } ||
        Variables.Any(variable => variable.IsImported || variable.Dimension is { HasTrainingRows: true })
        ? SavedTrainingData.Derived : SavedTrainingData.None;

    /// <summary>Saves the draws, their labels, their weights and their diagnostics, and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing if the draws cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for <see cref="SavedFileLimits.Default"/>.</param>
    /// <remarks>
    /// The file does not hold the model, the training data or, after an update, the draws of the original fit. It names
    /// the distribution of each response that the original fit observed, and the link and kind of offset of a regression.
    /// </remarks>
    /// <exception cref="NotSupportedException">
    /// A group key or its comparer has no saved form, or the file would be larger than a limit.
    /// </exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        PosteriorFormat.Save(destination, this, limits ?? SavedFileLimits.Default);

    /// <summary>Loads any kind of draws that <see cref="Save"/> wrote, and leaves the stream open.</summary>
    /// <param name="source">The stream, which must end where the file ends.</param>
    /// <param name="limits">The limits that the file must meet, or null for <see cref="SavedFileLimits.Default"/>.</param>
    /// <returns>
    /// The draws as the type that was saved: <see cref="Posterior"/>, <see cref="UpdatedPosterior"/>,
    /// <see cref="ResampledPosterior"/>, <see cref="PriorDraws"/> or <see cref="ImportedPosterior"/>. The declared type is
    /// <see cref="ParameterDraws"/>, even if you call this through a derived type, as in <c>Posterior.Load(source)</c>.
    /// </returns>
    /// <remarks>
    /// To require one kind, call <see cref="Load{TDraws}(Stream, SavedFileLimits?)"/>, which throws for any other. F# does
    /// not infer the kind from the type that the result needs, so write the type argument there too. The remarks on that
    /// method about what loading restores also apply here.
    /// </remarks>
    /// <exception cref="FormatException">The file is damaged, unknown or larger than a limit.</exception>
    public static ParameterDraws Load(Stream source, SavedFileLimits? limits = null) =>
        PosteriorFormat.Load(source, limits ?? SavedFileLimits.Default);

    /// <summary>Loads one kind of draws that <see cref="Save"/> wrote, and leaves the stream open.</summary>
    /// <typeparam name="TDraws">
    /// The type of the saved draws, such as <see cref="Posterior"/>. To accept any, call
    /// <see cref="Load(Stream, SavedFileLimits?)"/>.
    /// </typeparam>
    /// <param name="source">The stream, which must end where the file ends.</param>
    /// <param name="limits">The limits that the file must meet, or null for <see cref="SavedFileLimits.Default"/>.</param>
    /// <remarks>
    /// <para>
    /// Loading restores the saved draws. To simulate new outcomes, also keep the code
    /// that declares the model, including names, order, transformations and any data
    /// needed for prediction.
    /// </para>
    /// Summaries and updates give the same results as before the draws were saved.</remarks>
    /// <exception cref="FormatException">
    /// The file is damaged, unknown or larger than a limit, or it holds another type of draws.
    /// </exception>
    public static TDraws Load<TDraws>(Stream source, SavedFileLimits? limits = null) where TDraws : ParameterDraws
    {
        var draws = Load(source, limits);
        return draws as TDraws ?? throw SavedFileError.Load(SavedFileError.UnsupportedContent,
            $"The file holds a '{draws.GetType().Name}', not a '{typeof(TDraws).Name}'.");
    }
}

/// <summary>The checked parts of a file that every kind of draws has.</summary>
internal sealed record SavedDraws(ulong Seed, VariableDraws[] Variables, ModelParameter[] Parameters, int MoveCount,
    SamplerDiagnostics? Sampler = null, ImportanceWeights? Importance = null, ParticleLineage? Lineage = null,
    int[]? RowIds = null, ImportedRun? Import = null, bool SeparateChains = false, ResponseRecord[]? Responses = null,
    int? TunedParameters = null);

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>A classifier refitted on all rows and the decision rule chosen from held-out probabilities.</summary>
/// <typeparam name="TModel">The fitted probability model, including any fitted transforms.</typeparam>
/// <remarks>Call <c>PredictProbabilities</c>, <c>PredictLabels</c> and <c>Save</c> on this selection. The labels and the
/// saved file use the chosen threshold.</remarks>
public sealed class ThresholdSelection<TModel> : IContentSource
{
    private readonly PlanSelection<TModel> _selection;

    internal ThresholdSelection(PlanSelection<TModel> selection) => _selection = selection;

    /// <summary>Gets the refitted model for inspection. Its own label methods and saved file still use the
    /// original plan's rule.</summary>
    public TModel ProbabilityModel => _selection.Model;

    /// <summary>Gets the chosen rule, including the original labels and how to decide a tie.</summary>
    public LabelRule LabelRule => Scores[BestIndex].Thresholds!.LabelRule;

    /// <summary>Gets the zero-based index of the winning plan.</summary>
    public int BestIndex => _selection.BestIndex;

    /// <summary>Gets the scores and threshold curve for each plan in input order.</summary>
    public IReadOnlyList<PlanScores> Scores => _selection.Scores;

    /// <summary>Gets the seed used to draw the split and fit the classifiers.</summary>
    public ulong Seed => _selection.Seed;

    /// <summary>Gets each row's held-out fold, or -1 for rows used only for training.</summary>
    public IReadOnlyList<int> FoldAssignments => _selection.FoldAssignments;

    /// <summary>Gets the winning plan's held-out probabilities, with NaN for rows used only for training.</summary>
    public IReadOnlyList<double> Probabilities => _selection.Predictions;

    /// <summary>Shows each plan's chosen threshold and pooled score, marking the winner even when rows are limited.</summary>
    public RichContent ToContent(ContentOptions options) => _selection.ToContent(options);

    /// <summary>Writes the scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Writes the refitted model with the chosen rule. Read it with the model's usual loader.</summary>
    /// <remarks>The file omits the search, its scores and the held-out probabilities.</remarks>
    /// <param name="destination">Writable stream for the model file. The stream stays open.</param>
    /// <param name="limits">Limits on the saved file, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The classifier has no saved form or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (ProbabilityModel is not ISaveWithLabelRule model)
        {
            throw SavedFileError.Save(SavedFileError.UnknownStep, "This classifier has no saved form.");
        }

        model.Save(destination, limits ?? SavedFileLimits.Default, LabelRule);
    }
}

internal interface ISaveWithLabelRule
{
    void Save(Stream destination, SavedFileLimits limits, LabelRule rule);
}

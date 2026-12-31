// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A partition of the original observation rows for one held-out LOO unit.</summary>
/// <remarks>
/// Row indices are zero-based and preserve observation order. A group key need not be a row number.
/// Learn centers, scales and other transformations on the training rows and reuse them for the held-out rows.
/// </remarks>
public sealed class RefitSplit
{
    internal RefitSplit(PredictiveScore score, int index)
    {
        var target = score.Target;
        Original = score.Pointwise[index];
        // Groups stores dense positions, whereas Original.Unit stores the caller's key.
        var heldOut = Enumerable.Range(0, target.Data!.Length).Where(i => (target.Groups?[i] ?? i) == index).ToArray();
        Rows = new ValidationSplit(target, Original.Unit, heldOut);
    }

    internal ValidationSplit Rows { get; }
    internal ScoringTarget Target => Rows.Target;

    /// <summary>Gets the original contribution, including its unit key and Pareto warning.</summary>
    public PointwiseScore Original { get; }

    /// <summary>Gets the original row indices to keep for training.</summary>
    public IReadOnlyList<int> TrainingRows => Rows.TrainingRows;

    /// <summary>Gets the original row indices to predict jointly.</summary>
    public IReadOnlyList<int> HeldOutRows => Rows.HeldOutRows;

    /// <summary>Copies the training entries from a column in original observation order.</summary>
    /// <exception cref="ArgumentException">The column does not match the original row count.</exception>
    public T[] Training<T>(IReadOnlyList<T> column) => Rows.Training(column);

    /// <summary>Copies the held-out entries from a column in original observation order.</summary>
    /// <exception cref="ArgumentException">The column does not match the original row count.</exception>
    public T[] HeldOut<T>(IReadOnlyList<T> column) => Rows.HeldOut(column);

    /// <summary>Builds the training density and a separate score for held-out continuous responses.</summary>
    /// <remarks>
    /// Supply fresh parameters and any other training factors in model. Leave out the named response.
    /// Both distributions must use that model's parameters. This method supplies the original responses in
    /// the two row orders, and leaves the caller's model unchanged.
    /// </remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public RefitModel Prepare(Model model, RealDistribution training, RealDistribution heldOut) =>
        new(this, Rows.Prepare(model, training, heldOut));

    /// <summary>Builds training and held-out distributions for success counts, keeping the corresponding trial counts.</summary>
    /// <remarks>Supply the model without this response and two distributions that use its parameters. The model remains unchanged.</remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public RefitModel Prepare(Model model, SuccessDistribution training, SuccessDistribution heldOut) =>
        new(this, Rows.Prepare(model, training, heldOut));

    /// <summary>Builds training and held-out distributions for event counts, preserving any reporting ranges.</summary>
    /// <remarks>Supply the model without this response and two distributions that use its parameters. The model remains unchanged.</remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public RefitModel Prepare(Model model, CountDistribution training, CountDistribution heldOut) =>
        new(this, Rows.Prepare(model, training, heldOut));

    /// <inheritdoc cref="ValidationSplit.Prepare(Model, Categorical, Categorical)"/>
    public RefitModel Prepare(Model model, Categorical training, Categorical heldOut) =>
        new(this, Rows.Prepare(model, training, heldOut));

    /// <summary>Builds training and held-out distributions for ordered answers.</summary>
    /// <remarks>
    /// Supply the model without this response and two distributions that use its parameters. The model remains unchanged.
    /// Both sets of thresholds must use the same labels in the same order as each other and the original answers.
    /// If you supplied positions without labels, check that order against the original data yourself.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The family, parameters, labels or rows are incompatible, or an observed position has no label.
    /// </exception>
    public RefitModel Prepare(Model model, OrderedLogistic training, OrderedLogistic heldOut) =>
        new(this, Rows.Prepare(model, training, heldOut));
}

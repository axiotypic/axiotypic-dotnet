// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>A partition of the original observation rows for one held-out LOO unit.</summary>
/// <remarks>
/// Row indices are zero-based and preserve observation order. A group key need not be a row number.
/// Learn centers, scales and other transformations on the training rows and reuse them for the held-out rows.
/// </remarks>
public sealed class RefitSplit
{
    private readonly ScoringTarget _target;
    private readonly int[] _training;
    private readonly int[] _heldOut;

    internal RefitSplit(PredictiveScore score, int index)
    {
        _target = score.Target;
        Original = score.Pointwise[index];
        var training = new List<int>();
        var heldOut = new List<int>();
        for (var i = 0; i < _target.Data!.Length; i++)
        {
            // Groups stores dense positions, whereas Original.Unit stores the caller's key.
            ((_target.Groups?[i] ?? i) == index ? heldOut : training).Add(i);
        }

        _training = training.ToArray();
        _heldOut = heldOut.ToArray();
        TrainingRows = Array.AsReadOnly(_training);
        HeldOutRows = Array.AsReadOnly(_heldOut);
    }

    internal ScoringTarget Target => _target;

    /// <summary>Gets the original contribution, including its unit key and Pareto warning.</summary>
    public PointwiseScore Original { get; }

    /// <summary>Gets the original row indices to keep for training.</summary>
    public IReadOnlyList<int> TrainingRows { get; }

    /// <summary>Gets the original row indices to predict jointly.</summary>
    public IReadOnlyList<int> HeldOutRows { get; }

    /// <summary>Copies the training entries from a column in original observation order.</summary>
    /// <exception cref="ArgumentException">The column does not match the original row count.</exception>
    public T[] Training<T>(IReadOnlyList<T> column) => Select(column, _training);

    /// <summary>Copies the held-out entries from a column in original observation order.</summary>
    /// <exception cref="ArgumentException">The column does not match the original row count.</exception>
    public T[] HeldOut<T>(IReadOnlyList<T> column) => Select(column, _heldOut);

    private T[] Select<T>(IReadOnlyList<T> column, int[] rows)
    {
        ArgumentNullException.ThrowIfNull(column);
        if (column.Count != _target.Data!.Length)
        {
            throw new ArgumentException("Supply one value per original observation.", nameof(column));
        }

        return Array.ConvertAll(rows, i => column[i]);
    }

    /// <summary>Builds the training density and a separate score for held-out continuous responses.</summary>
    /// <remarks>
    /// Supply fresh parameters and any other training factors in model. Leave out the named response.
    /// Both distributions must use that model's parameters. This method supplies the original responses in
    /// the two row orders, and leaves the caller's model unchanged.
    /// </remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public RefitModel Prepare(Model model, RealDistribution training, RealDistribution heldOut)
    {
        Require(LikelihoodKind.Density, false);
        return Build(model, (copy, rows, train) =>
            copy.Observe(_target.Name, train ? training : heldOut, Select(_target.Data!, rows)));
    }

    /// <summary>Builds training and held-out laws for success counts, keeping the corresponding trial counts.</summary>
    /// <remarks>Supply the model without this response and two laws using its parameters. The model remains unchanged.</remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public RefitModel Prepare(Model model, SuccessDistribution training, SuccessDistribution heldOut)
    {
        Require(LikelihoodKind.Probability, true);
        return Build(model, (copy, rows, train) =>
            copy.Observe(_target.Name, train ? training : heldOut, Response.Binomial(Counts(rows), Select(_target.Trials!, rows))));
    }

    /// <summary>Builds training and held-out laws for event counts, preserving any reporting ranges.</summary>
    /// <remarks>Supply the model without this response and two laws using its parameters. The model remains unchanged.</remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public RefitModel Prepare(Model model, CountDistribution training, CountDistribution heldOut)
    {
        Require(LikelihoodKind.Probability, false);
        return Build(model, (copy, rows, train) =>
        {
            var law = train ? training : heldOut;
            if (_target.UpperCounts is { } upper)
            {
                copy.Observe(_target.Name, law, Array.ConvertAll(rows, i => new CountRange(Count(i), upper[i])));
            }
            else
            {
                copy.Observe(_target.Name, law, Response.Poisson(Counts(rows)));
            }
        });
    }

    private int Count(int row)
    {
        var value = _target.Data![row];
        return double.IsInteger(value) && value is >= 0 and <= int.MaxValue ? (int)value
            : throw new ArgumentException("The score must contain nonnegative integer counts.");
    }

    private int[] Counts(int[] rows) => Array.ConvertAll(rows, Count);

    private void Require(LikelihoodKind kind, bool trials)
    {
        if (_target.Kind != kind || (_target.Trials is not null) != trials)
        {
            throw new ArgumentException("Use the same response family and trial counts as the original score.");
        }
    }

    private RefitModel Build(Model model, Action<Model, int[], bool> observe)
    {
        ArgumentNullException.ThrowIfNull(model);
        var training = model.CopyForRefit();
        observe(training, _training, true);
        if (_target.Identity is { } identity)
        {
            training.IdentifyObservations(new ObservationTarget(_target.Name, Training(identity.RowKeys),
                identity.Scale, identity.Conditioning, identity.Horizon));
        }

        var heldOut = model.CopyForRefit();
        observe(heldOut, _heldOut, false);
        return new RefitModel(this, training.Compile(), heldOut.LastObservation);
    }
}

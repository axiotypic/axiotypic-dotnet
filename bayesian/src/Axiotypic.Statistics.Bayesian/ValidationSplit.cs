// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A partition of the original observation rows for one held-out fold.</summary>
/// <remarks>
/// Row indices are zero-based and preserve observation order. A fold key need not be a row number.
/// Learn centers, scales and other transformations on the training rows and reuse them for the held-out rows.
/// </remarks>
public sealed class ValidationSplit
{
    private readonly ScoringTarget _target;
    private readonly int[] _training;
    private readonly int[] _heldOut;

    internal ValidationSplit(ScoringTarget target, int fold, int[] heldOut)
        : this(target, fold, Complement(target.Data!.Length, heldOut), heldOut) { }

    // Exclude the entire future from training, including the rows beyond the forecast horizon.
    internal ValidationSplit(ScoringTarget target, int cutoff, int horizon)
        : this(target, cutoff, Enumerable.Range(0, cutoff).ToArray(), Enumerable.Range(cutoff, horizon).ToArray()) { }

    private ValidationSplit(ScoringTarget target, int fold, int[] training, int[] heldOut)
    {
        _target = target;
        Fold = fold;
        _training = training;
        _heldOut = heldOut;
        TrainingRows = Array.AsReadOnly(_training);
        HeldOutRows = Array.AsReadOnly(_heldOut);
    }

    private static int[] Complement(int length, int[] heldOut)
    {
        var training = new int[length - heldOut.Length];
        var omitted = 0;
        for (var row = 0; row < length; row++)
        {
            if (omitted < heldOut.Length && heldOut[omitted] == row)
            {
                omitted++;
            }
            else
            {
                training[row - omitted] = row;
            }
        }

        return training;
    }

    internal ScoringTarget Target => _target;

    /// <summary>Gets the supplied fold key, or the number of training rows at a forecast origin.</summary>
    public int Fold { get; }

    /// <summary>Gets the original row indices to keep for training.</summary>
    public IReadOnlyList<int> TrainingRows { get; }

    /// <summary>Gets the original row indices to predict. For forecasts these are the next horizon rows.</summary>
    public IReadOnlyList<int> HeldOutRows { get; }

    /// <summary>Copies the training entries from a column in original observation order.</summary>
    /// <exception cref="ArgumentException">The column does not match the original row count.</exception>
    public T[] Training<T>(IReadOnlyList<T> column) => Select(column, _training);

    /// <summary>Copies the held-out entries from a column in original observation order.</summary>
    /// <exception cref="ArgumentException">The column does not match the original row count.</exception>
    public T[] HeldOut<T>(IReadOnlyList<T> column) => Select(column, _heldOut);

    internal RealDistribution TrainingLaw(RealDistribution law) => law is Truncated truncated ? truncated.Select(_training) : law;

    internal RealDistribution HeldOutLaw(RealDistribution law) => law is Truncated truncated ? truncated.Select(_heldOut) : law;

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
    public ValidationModel Prepare(Model model, RealDistribution training, RealDistribution heldOut)
    {
        if (_target.Ranges is { } ranges)
        {
            return Build(model, (copy, rows, train) =>
                copy.Observe(_target.Name, train ? training : heldOut, Select(ranges, rows)));
        }

        Require(LikelihoodKind.Density, false);
        return Build(model, (copy, rows, train) =>
            copy.Observe(_target.Name, train ? training : heldOut, Select(_target.Data!, rows)));
    }

    /// <summary>Builds training and held-out distributions for success counts, keeping the corresponding trial counts.</summary>
    /// <remarks>Supply the model without this response and two distributions that use its parameters. The model remains unchanged.</remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public ValidationModel Prepare(Model model, SuccessDistribution training, SuccessDistribution heldOut)
    {
        Require(LikelihoodKind.Probability, true);
        return Build(model, (copy, rows, train) =>
            copy.Observe(_target.Name, train ? training : heldOut, Response.Binomial(Counts(rows), Select(_target.Trials!, rows))));
    }

    /// <summary>Builds training and held-out distributions for event counts, preserving any reporting ranges.</summary>
    /// <remarks>Supply the model without this response and two distributions that use its parameters. The model remains unchanged.</remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public ValidationModel Prepare(Model model, CountDistribution training, CountDistribution heldOut)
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

    // Neither set of rows can read a response of the other. The training density and the held-out terms are separate copies.
    internal ValidationModel KeepInputs(Model priors, ObservedFactor observed, OutcomeSpec outcome)
    {
        var model = Build(priors, (copy, rows, train) =>
        {
            copy.ObserveRows(observed, outcome, rows);
            if (train)
            {
                copy.CheckFreeParameters();
            }
        });
        model.KeepsInputs = true;
        return model;
    }

    /// <summary>Builds training and held-out distributions for unordered answers.</summary>
    /// <remarks>
    /// Supply the model without this response and two distributions with predictors in the original label order.
    /// Both use the original reference, even when a training fold omits an answer. The model remains unchanged.
    /// </remarks>
    /// <exception cref="ArgumentException">The score lacks answer labels or the predictors do not fit the split.</exception>
    public ValidationModel Prepare(Model model, Categorical training, Categorical heldOut)
    {
        ArgumentNullException.ThrowIfNull(training);
        ArgumentNullException.ThrowIfNull(heldOut);
        Require(LikelihoodKind.Probability, false);
        var labels = _target.Answers ?? throw new ArgumentException("The score must have named answers.");
        return Build(model, (copy, rows, train) =>
            copy.ObservePositions(_target.Name, train ? training : heldOut, labels, Counts(rows),
                train ? nameof(training) : nameof(heldOut)));
    }

    /// <summary>Builds training and held-out distributions for ordered answers.</summary>
    /// <remarks>
    /// Supply the model without this response and two distributions that use its parameters. The model remains unchanged.
    /// Both sets of thresholds must use the same labels in the same order as each other and the original answers.
    /// If you supplied positions without labels, check that order against the original data yourself.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The family, parameters, labels or rows are incompatible, or an observed position has no label.
    /// </exception>
    public ValidationModel Prepare(Model model, OrderedLogistic training, OrderedLogistic heldOut)
    {
        ArgumentNullException.ThrowIfNull(training);
        ArgumentNullException.ThrowIfNull(heldOut);
        Require(LikelihoodKind.Probability, false);
        if (_target.UpperCounts is not null)
        {
            throw new ArgumentException("Use the same response family as the original score. It has counts reported as ranges.");
        }

        if (_target.Answers is { } answers)
        {
            training.ValidateLabels(answers, nameof(training));
        }

        heldOut.ValidateLabels(training.Thresholds.LabelArray, nameof(heldOut));
        return Build(model, (copy, rows, train) =>
        {
            var law = train ? training : heldOut;
            var parameter = train ? nameof(training) : nameof(heldOut);
            var positions = Counts(rows);
            if (_target.Answers is null && positions.AsSpan().ContainsAnyExceptInRange(0, law.AnswerCount - 1))
            {
                throw new ArgumentException($"The score has an answer at a position above {law.AnswerCount - 1}, the last of " +
                    "the labels.", parameter);
            }

            copy.ObservePositions(_target.Name, law, positions, parameter);
        });
    }

    /// <summary>Fits the training responses and scores each held-out unit with one joint log density per draw.</summary>
    /// <remarks>
    /// Supply a fresh model without this response. The callback runs only after the training fit passes its checks.
    /// Integrate any new participant effect once across all visits in the unit, conditional on the population draw.
    /// </remarks>
    /// <exception cref="ArgumentException">The family, parameters or rows are incompatible.</exception>
    public ValidationModel PrepareJoint(Model model, RealDistribution training, Func<JointDraw, ValidationUnit, double> logLikelihood)
    {
        ArgumentNullException.ThrowIfNull(logLikelihood);
        Require(LikelihoodKind.Density, false);
        var fit = CompileTraining(model, copy => copy.Observe(_target.Name, training, Training(_target.Data!)));
        return new ValidationModel(this, fit, logLikelihood);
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

    private ValidationModel Build(Model model, Action<Model, int[], bool> observe)
    {
        ArgumentNullException.ThrowIfNull(model);
        var fit = CompileTraining(model, copy => observe(copy, _training, true));
        var heldOut = model.CopyForRefit();
        observe(heldOut, _heldOut, false);
        return new ValidationModel(this, fit, heldOut.LastObservation, heldOut.LastOutcomeMean);
    }

    private CompiledModel CompileTraining(Model model, Action<Model> observe)
    {
        ArgumentNullException.ThrowIfNull(model);
        var training = model.CopyForRefit();
        observe(training);
        if (_target.Identity is { } identity)
        {
            training.IdentifyObservations(new ObservationTarget(_target.Name, Training(identity.RowKeys),
                identity.Scale, identity.Conditioning, identity.Horizon));
        }

        return training.Compile();
    }
}

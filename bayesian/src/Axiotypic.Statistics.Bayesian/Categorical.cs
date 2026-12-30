// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One predictor per alternative to a reference answer, for answers with no ranking.</summary>
/// <remarks>
/// The first label has predictor zero. For every later label the predictor is the natural log of its probability
/// divided by the reference probability. With labels "no" and "yes", the probability of "yes" is the logistic
/// function of the single predictor. Changing the reference with the same independent priors generally changes the fit.
/// </remarks>
public sealed class Categorical
{
    private readonly (string Name, Expr Value)[] _named;
    private readonly int[] _offsets;

    /// <summary>Copies one predictor for each label after the first, in label order.</summary>
    /// <param name="predictors">One or more expressions, each with one value for all rows or one value per row.</param>
    /// <exception cref="ArgumentNullException">The array or a predictor is null.</exception>
    /// <exception cref="ArgumentException">There are no predictors.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A constant is not finite.</exception>
    /// <exception cref="OverflowException">The combined length exceeds <see cref="int.MaxValue"/>.</exception>
    public Categorical(params DistributionInput[] predictors)
    {
        ArgumentNullException.ThrowIfNull(predictors);
        if (predictors.Length == 0)
        {
            throw new ArgumentException("Supply at least one predictor.", nameof(predictors));
        }

        Inputs = new Expr[predictors.Length];
        _named = new (string, Expr)[predictors.Length];
        _offsets = new int[predictors.Length];
        var offset = 0;
        for (var i = 0; i < predictors.Length; i++)
        {
            Inputs[i] = predictors[i].AsExpression(nameof(predictors));
            _named[i] = ($"predictors[{i}]", Inputs[i]);
            _offsets[i] = offset;
            offset = checked(offset + Inputs[i].Length);
        }
    }

    /// <summary>Returns each answer's log probability without adding evidence to the model.</summary>
    /// <remarks>The calculation uses the predictors directly, even when a probability would round to zero or one.</remarks>
    /// <exception cref="ArgumentNullException">The answers are null.</exception>
    /// <exception cref="ArgumentException">The predictors do not fit the rows, labels or each other.</exception>
    public Expr LogProbabilities(UnorderedAnswers answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        Validate(null, answers.Count, answers.Labels.Count, nameof(answers));
        return LogTerms(answers.Positions);
    }

    internal Expr[] Inputs { get; }

    internal void Validate(object? owner, int rows, int categories, string parameter)
    {
        if (categories != Inputs.Length + 1)
        {
            throw new ArgumentException("Supply one predictor per label after the reference.", parameter);
        }

        DistributionInputs.Validate(owner, rows, null, parameter, _named);
    }

    // The binomial calculation sums hits and misses before scaling a shared predictor's derivative.
    internal Expr LogTerms(ReadOnlySpan<int> positions) => Inputs.Length == 1
        ? new Binomial(Functions.Logistic(Inputs[0])).LogTerms(Response.Binomial(positions, 1))
        : new Expr(Operation.Categorical, positions.Length, Functions.Concat(Inputs), indices: positions.ToArray())
        {
            Categorical = this,
        };

    internal void Forward(ReadOnlySpan<double> values, ReadOnlySpan<int> positions, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var row = new CategoricalRow(values, Inputs, _offsets, i);
            output[i] = row.LogProbability(positions[i]);
        }
    }

    internal void Reverse(ReadOnlySpan<double> values, ReadOnlySpan<int> positions, ReadOnlySpan<double> upstream,
        Span<double> target)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            var row = new CategoricalRow(values, Inputs, _offsets, i);
            row.Accumulate(positions[i], upstream[i], target);
        }
    }
}

/// <summary>Reads one row of predictors from the joined expression or the prediction workspace.</summary>
/// <remarks>
/// Shift by the largest predictor, including the reference at zero. Keep its unit weight separate. Even if
/// 1 + r rounds to 1, log(1 + r) and the chance r / (1 + r) of another answer retain the small weights.
/// </remarks>
internal readonly ref struct CategoricalRow
{
    private readonly ReadOnlySpan<double> _values;
    private readonly Expr[] _inputs;
    private readonly ReadOnlySpan<int> _offsets;
    private readonly int _row;
    private readonly int _largest;
    private readonly double _maximum;
    private readonly double _rest;

    internal CategoricalRow(ReadOnlySpan<double> values, Expr[] inputs, ReadOnlySpan<int> offsets, int row)
    {
        _values = values;
        _inputs = inputs;
        _offsets = offsets;
        _row = row;
        _largest = 0;
        _maximum = 0;
        for (var k = 1; k <= inputs.Length; k++)
        {
            var value = Predictor(k);
            if (value > _maximum)
            {
                _maximum = value;
                _largest = k;
            }
        }

        var rest = new CompensatedSum();
        for (var k = 0; k <= inputs.Length; k++)
        {
            if (k != _largest)
            {
                rest.Add(Weight(k));
            }
        }

        _rest = double.IsNormal(rest.Value) ? rest.Value : SmallRest();
    }

    // Several weights may each round to zero while their sum is representable. Sum relative to the largest
    // remaining predictor, then restore the scale in two factors so the scale itself does not underflow.
    private double SmallRest()
    {
        var next = double.NegativeInfinity;
        for (var k = 0; k <= _inputs.Length; k++)
        {
            if (k != _largest)
            {
                next = Math.Max(next, Predictor(k));
            }
        }

        var sum = new CompensatedSum();
        for (var k = 0; k <= _inputs.Length; k++)
        {
            if (k != _largest)
            {
                sum.Add(Math.Exp(Predictor(k) - next));
            }
        }

        var root = Math.Exp((next - _maximum) / 2);
        return (sum.Value * root) * root;
    }

    private int Index(int k) => _offsets[k - 1] + (_inputs[k - 1].Length == 1 ? 0 : _row);

    private double Predictor(int k) => k == 0 ? 0 : _values[Index(k)];

    private double Weight(int k) => Math.Exp(Predictor(k) - _maximum);

    internal double LogProbability(int answer) => (Predictor(answer) - _maximum) - VectorFunctions.LogOnePlus(_rest);

    internal void Accumulate(int answer, double upstream, Span<double> target)
    {
        for (var k = 1; k <= _inputs.Length; k++)
        {
            // The derivative is the observed indicator minus the probability. For the largest category calculate
            // the complement directly so a nearly certain answer still has a slope.
            var slope = k == answer && k == _largest ? _rest / (1 + _rest)
                : (k == answer ? 1 : 0) - (Weight(k) / (1 + _rest));
            target[Index(k)] += upstream * slope;
        }
    }

    internal void Probabilities(Span<double> output)
    {
        for (var k = 0; k < output.Length; k++)
        {
            output[k] = Weight(k) / (1 + _rest);
        }
    }

    internal int Draw(double uniform)
    {
        // Leave the largest interval for last. Rounding the total cannot give a draw to a zero-weight label.
        var pick = uniform * (1 + _rest);
        for (var k = 0; k <= _inputs.Length; k++)
        {
            if (k != _largest)
            {
                pick -= Weight(k);
                if (pick < 0)
                {
                    return k;
                }
            }
        }

        return _largest;
    }
}

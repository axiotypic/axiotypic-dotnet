// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Bayesian;

/// <summary>Exact explanations in the source's chain and draw order. The result owns its arrays.</summary>
/// <remarks>
/// For each draw, the starting value plus all contributions recovers that draw's prediction up to rounding.
/// Weighted means preserve this identity. Interval endpoints need not add up. An unavailable draw with
/// zero weight retains its position with NaN values and makes no contribution to summaries.
/// </remarks>
public sealed class PosteriorShapResult : IContentSource
{
    private readonly string[] _names;
    private readonly double[] _weights;
    private readonly double[] _baseValues;
    private readonly double[] _predictions;
    private readonly double[] _values;

    internal PosteriorShapResult(PredictionScale scale, string[] names, int chains, int draws,
        int referenceCount, int queryCount, long evaluations, double[] weights,
        double[] baseValues, double[] predictions, double[] values)
    {
        Scale = scale;
        _names = names;
        Chains = chains;
        Draws = draws;
        ReferenceCount = referenceCount;
        QueryCount = queryCount;
        EvaluationCount = evaluations;
        _weights = weights;
        _baseValues = baseValues;
        _predictions = predictions;
        _values = values;
    }

    /// <summary>The scale of every prediction and contribution.</summary>
    public PredictionScale Scale { get; }

    /// <summary>The method used within each draw.</summary>
    public ShapMethod Method { get; } = ShapMethod.Exact;

    /// <summary>The original input names in schema order.</summary>
    public ReadOnlySpan<string> InputNames => _names;

    /// <summary>Number of chains.</summary>
    public int Chains { get; }

    /// <summary>Number of retained draws per chain.</summary>
    public int Draws { get; }

    /// <summary>Number of equally weighted reference rows.</summary>
    public int ReferenceCount { get; }

    /// <summary>Number of queries explained for every draw.</summary>
    public int QueryCount { get; }

    /// <summary>Number of rows scored across all draws and queries.</summary>
    public long EvaluationCount { get; }

    /// <summary>Normalized weights indexed by chain and draw.</summary>
    public ReadOnlyTensorSpan<double> Weights => _weights.AsReadOnlyTensorSpan([Chains, Draws]);

    /// <summary>Reference means indexed by chain, draw and query.</summary>
    public ReadOnlyTensorSpan<double> BaseValues => _baseValues.AsReadOnlyTensorSpan([Chains, Draws, QueryCount]);

    /// <summary>Predictions indexed by chain, draw and query.</summary>
    public ReadOnlyTensorSpan<double> Predictions => _predictions.AsReadOnlyTensorSpan([Chains, Draws, QueryCount]);

    /// <summary>Contributions indexed by chain, draw, query and original input.</summary>
    public ReadOnlyTensorSpan<double> Values => _values.AsReadOnlyTensorSpan([Chains, Draws, QueryCount, _names.Length]);

    /// <summary>Summarizes the starting value for one query with a central weighted empirical interval.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The zero-based query index is invalid or the level is outside (0, 1).</exception>
    public PosteriorShapSummary SummarizeBaseValue(int row, double level = 0.95)
    {
        CheckRow(row);
        return PosteriorShapSummary.Calculate(_baseValues, row, QueryCount, _weights, level);
    }

    /// <summary>Summarizes one prediction with a central weighted empirical interval.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The zero-based query index is invalid or the level is outside (0, 1).</exception>
    public PosteriorShapSummary SummarizePrediction(int row, double level = 0.95)
    {
        CheckRow(row);
        return PosteriorShapSummary.Calculate(_predictions, row, QueryCount, _weights, level);
    }

    /// <summary>Summarizes one input's contribution with a central weighted empirical interval.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A zero-based query or input index is invalid or the level is outside (0, 1).</exception>
    public PosteriorShapSummary SummarizeContribution(int row, int input, double level = 0.95)
    {
        CheckRow(row);
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, _names.Length);
        return PosteriorShapSummary.Calculate(_values, row * _names.Length + input, QueryCount * _names.Length,
            _weights, level);
    }

    /// <summary>Ranks inputs by the posterior mean of their mean absolute contribution across queries.</summary>
    /// <remarks>
    /// Each draw averages the magnitudes over all queries before the table takes the weighted mean and central
    /// 95% credible interval across draws. Ties keep input order. <see cref="ContentOptions.MaxRows"/> limits the
    /// inputs shown. Rendering sorts the positive-weight draws once per input, without scoring the model again.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var shown = Math.Min(_names.Length, options.MaxRows ?? _names.Length);
        var means = new double[_weights.Length];
        var ranked = Enumerable.Range(0, _names.Length)
            .Select(i => (Name: _names[i], Summary: Summarize(i)))
            .OrderByDescending(item => item.Summary.Mean)
            .Take(shown);
        var table = TableBlock.Create(options, ranked,
            new("Input", item => item.Name),
            new("Posterior mean", item => item.Summary.Mean),
            new("Lower", item => item.Summary.Lower),
            new("Upper", item => item.Summary.Upper));
        return RichContent.Create(new TableBlock(table)
        {
            Title = "Mean absolute SHAP across queries",
            Notes =
            [
                FormulaShapResult.Description(options, Method, Scale, QueryCount, ReferenceCount),
                "The mean and central 95% credible interval use the posterior weights of the draws.",
            ],
            Omitted = shown < _names.Length ? new OmittedRows(shown, _names.Length - shown) : null,
        });

        PosteriorShapSummary Summarize(int input)
        {
            var stride = QueryCount * _names.Length;
            for (var draw = 0; draw < _weights.Length; draw++)
            {
                if (_weights[draw] > 0)
                {
                    means[draw] = FormulaShapResult.MeanAbsolute(_values.AsSpan(draw * stride, stride), input, _names.Length);
                }
            }

            return PosteriorShapSummary.Calculate(means, 0, 1, _weights, 0.95);
        }
    }

    /// <summary>Writes the ranking as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private void CheckRow(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, QueryCount);
    }
}

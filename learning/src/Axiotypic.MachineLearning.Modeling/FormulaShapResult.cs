// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Holds the predictions and Shapley values from <see cref="FormulaShap.Exact"/> in query order.</summary>
/// <remarks>
/// <para>
/// For query row i, start with <c>BaseValues[i]</c> and add the signed contributions from
/// <c>GetValues(i)</c>. Their total with the base value equals <c>Predictions[i]</c> up to
/// rounding. For example, on the probability scale, <c>0.40 + 0.15 − 0.05 = 0.50</c>.
/// The first input adds 15 percentage points and the second subtracts 5.
/// </para>
/// <para>
/// Use <see cref="ToContent"/> or <see cref="ToString"/> to see which inputs contribute most
/// in magnitude across queries. This ranking can differ from the input order used by
/// <see cref="Values"/>. The result does not retain the fitted model or the input rows.
/// </para>
/// </remarks>
public sealed class FormulaShapResult : IContentSource
{
    private readonly string[] _names;
    private readonly double[] _baseValues;
    private readonly double[] _predictions;
    private readonly double[] _values;

    internal FormulaShapResult(PredictionScale scale, string[] names, double[] baseValues,
        double[] predictions, double[] values, int referenceCount, long evaluationCount, long batchCount)
    {
        Scale = scale;
        _names = names;
        _baseValues = baseValues;
        _predictions = predictions;
        _values = values;
        ReferenceCount = referenceCount;
        EvaluationCount = evaluationCount;
        BatchCount = batchCount;
    }

    /// <summary>Gets the common scale for base values, predictions and contributions.</summary>
    public PredictionScale Scale { get; }

    /// <summary>Gets the method used for all queries, <see cref="ShapMethod.Exact"/>.</summary>
    public ShapMethod Method { get; } = ShapMethod.Exact;

    /// <summary>Gets the number of equally weighted rows in the reference frame.</summary>
    public int ReferenceCount { get; }

    /// <summary>Gets the total number of rows scored, including mixtures of query and reference values.</summary>
    /// <remarks>With two inputs and one query, the method scores each reference row three times
    /// (neither input replaced, first only, second only) and the complete query once. Nine
    /// reference rows therefore require 28 evaluations. For another query with a shared base
    /// value, only 19 more evaluations are needed. An intercept-only formula scores each
    /// query once and has no input contributions.</remarks>
    public long EvaluationCount { get; }

    /// <summary>Gets the number of prediction calls. Each call can score several rows.</summary>
    /// <remarks>Reducing <see cref="ShapLimits.MaxBatchRows"/> can increase this count
    /// without changing <see cref="EvaluationCount"/>. With two inputs, nine reference rows,
    /// one query and a batch size of two, the three sets of nine rows take five calls each,
    /// and the complete query takes one more. That gives 16 calls for 28 evaluations.</remarks>
    public long BatchCount { get; }

    /// <summary>Gets the original predictor names in fitted schema order. For example, a group variable
    /// appears once even if the formula uses several group indicators and their interactions.</summary>
    public ReadOnlySpan<string> InputNames => _names;

    /// <summary>Gets the mean reference prediction for each query, using that query's offset, exposure
    /// or trial count when applicable. Rates always use unit exposure.</summary>
    /// <remarks>The model predicts on the chosen scale before averaging. For a binomial fit,
    /// the average of the log odds can differ from the log odds of the average probability.</remarks>
    public ReadOnlySpan<double> BaseValues => _baseValues;

    /// <summary>Gets the prediction for each query on the selected scale.</summary>
    public ReadOnlySpan<double> Predictions => _predictions;

    /// <summary>Gets the contributions indexed by query row and then by position in <see cref="InputNames"/>.
    /// Positive values raise the prediction relative to its base value and negative values lower it.</summary>
    public ReadOnlyTensorSpan<double> Values => _values.AsReadOnlyTensorSpan([_predictions.Length, _names.Length]);

    /// <summary>Reads a single row of <see cref="Values"/>.</summary>
    /// <param name="row">The zero-based query index.</param>
    /// <returns>One signed contribution per original input in the order of <see cref="InputNames"/>.
    /// The span is empty for a formula with only an intercept.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative or exceeds the last query index.</exception>
    public ReadOnlySpan<double> GetValues(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _predictions.Length);
        return _values.AsSpan(row * _names.Length, _names.Length);
    }

    /// <summary>Averages the size of one input's contribution over the queries, ignoring its sign.</summary>
    /// <param name="input">The zero-based position in <see cref="InputNames"/>.</param>
    /// <returns>The mean absolute contribution on <see cref="Scale"/>.</returns>
    /// <remarks>Contributions of −2 and +2 have a mean of zero and a mean absolute value of 2. Every query has
    /// equal weight. <see cref="ToContent"/> ranks the inputs by this value and rounds it only for display.
    /// On the probability scale, multiply by 100 for percentage points. Each call reads every query.</remarks>
    /// <example>
    /// List the inputs, largest first. Ties keep the order of <see cref="InputNames"/>, as in the printed ranking.
    /// In C#, call <c>Ranking.Print(result)</c>.
    /// <code language="csharp">
    /// using System;
    /// using System.Linq;
    /// using Axiotypic.MachineLearning.Modeling;
    ///
    /// public static class Ranking
    /// {
    ///     public static void Print(FormulaShapResult result)
    ///     {
    ///         var ranked = result.InputNames.ToArray()
    ///             .Select((name, input) =&gt; (Name: name, Size: result.GetMeanAbsoluteContribution(input)))
    ///             .OrderByDescending(item =&gt; item.Size);
    ///         foreach (var (name, size) in ranked)
    ///         {
    ///             Console.WriteLine($"{name} {size:G4} on the {result.Scale} scale");
    ///         }
    ///     }
    /// }
    /// </code>
    /// In F#, call <c>ranking result</c>. <c>List.sortByDescending</c> keeps the order of ties and
    /// <c>Array.sortByDescending</c> may not.
    /// <code language="fsharp">
    /// open Axiotypic.MachineLearning.Modeling
    ///
    /// let ranking (result: FormulaShapResult) =
    ///     result.InputNames.ToArray()
    ///     |&gt; List.ofArray
    ///     |&gt; List.mapi (fun input name -&gt; name, result.GetMeanAbsoluteContribution input)
    ///     |&gt; List.sortByDescending snd
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative or exceeds the last input index.</exception>
    public double GetMeanAbsoluteContribution(int input)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, _names.Length);
        return ShapReport.MeanAbsolute(_values, input, _names.Length);
    }

    /// <summary>Ranks inputs by the average size of their contributions, ignoring sign.</summary>
    /// <param name="options">Display settings. <see cref="ContentOptions.MaxRows"/> limits the inputs shown.</param>
    /// <returns>A table in descending order of mean absolute contribution. Ties keep input order.
    /// A single base value appears only if every query has that value.</returns>
    /// <remarks>Every query has equal weight. Contributions of −0.2 and 0.4 give an average
    /// magnitude of <c>(0.2 + 0.4) / 2 = 0.3</c>. The signed average would be 0.1.
    /// Use <see cref="GetMeanAbsoluteContribution"/> to read the values before rounding and
    /// <see cref="GetValues"/> to see the direction for one query.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var shown = Math.Min(_names.Length, options.MaxRows ?? _names.Length);
        var ranked = Enumerable.Range(0, _names.Length)
            .Select(i => (Name: _names[i], Mean: GetMeanAbsoluteContribution(i)))
            .OrderByDescending(item => item.Mean)
            .Take(shown);
        var table = TableBlock.Create(options, ranked,
            new("Input", item => item.Name),
            new("Mean absolute SHAP", item => item.Mean));

        var digits = table.RoundedDigits;
        RichText baseline = "The base value varies between queries.";
        if (_baseValues.All(value => value == _baseValues[0]))
        {
            var (baseValue, baseDigits) = ShapReport.Number(options, _baseValues[0]);
            baseline = options.Text($"The base value is {baseValue}.");
            digits ??= baseDigits;
        }

        return RichContent.Create(new TableBlock(table)
        {
            Notes = [ShapReport.Description(options, Method, Scale.ToString(), _predictions.Length, ReferenceCount), baseline],
            RoundedDigits = digits,
            Omitted = shown < _names.Length ? new OmittedRows(shown, _names.Length - shown) : null,
        });
    }

    /// <summary>Formats the input ranking with the invariant culture and default display limits.</summary>
    /// <returns>A plain text table of mean absolute contributions and notes about the comparison.</returns>
    public override string ToString() => TextContentWriter.Render(this);
}

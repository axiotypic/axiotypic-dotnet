// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One quantity that varies across the draws, such as a scalar or one element of a vector.</summary>
/// <remarks>
/// <see cref="DrawSet.GetQuantity(string, int)"/> gets one by position and <see cref="DrawSet.GetQuantity(string, string)"/>
/// by label. <see cref="DrawSet.Quantities"/> has them all. It refers to the draws of its variable and holds no copy.
/// The estimates use the draw weights after an update. To plot it, pass a list of one or more to a method that takes
/// quantities, or pass it to <see cref="ParameterDraws.Trace"/>.
/// </remarks>
public sealed class ElementDraws
{
    internal ElementDraws(DrawSet source, VariableDraws variable, int element) =>
        (Source, Variable, Element) = (source, variable, element);

    /// <summary>Gets the set whose <see cref="DrawSet.Quantities"/> has this quantity.</summary>
    /// <remarks>Two sets can share the same draws, for example after a call to <see cref="Posterior.Keep"/>.</remarks>
    public DrawSet Source { get; }

    /// <summary>Gets the variable, including its dimension and labels.</summary>
    public VariableDraws Variable { get; }

    /// <summary>Gets the zero-based element index, zero for a scalar.</summary>
    public int Element { get; }

    /// <summary>Gets the same display name as the summary.</summary>
    /// <remarks>Each call joins the name of the variable and that of the element again.</remarks>
    public string Name => Variable.ElementName(Element);

    /// <summary>Borrows the draws of one chain, in order, and never copies them.</summary>
    /// <remarks>
    /// The draws of a scalar are next to each other in memory, so <c>TryGetSpan</c> on the result gives them as one span.
    /// Those of a vector element are not, because each draw stores the whole vector. To get them in one piece, copy them
    /// with <c>FlattenTo</c> or <see cref="ToArray"/>. After an update, the draws can have unequal weights, which
    /// <see cref="DrawSet.ToWeightArray"/> of <see cref="Source"/> gives. A draw with no weight can be NaN.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such chain.</exception>
    public ReadOnlyTensorSpan<double> ChainValues(int chain) => Variable.ChainValues(chain, Element);

    /// <summary>Copies the draws of every chain to a new array, one chain after another.</summary>
    /// <remarks>
    /// The array has the same order as <see cref="DrawSet.ToWeightArray"/> of <see cref="Source"/>. In a weighted sum,
    /// leave out each draw with no weight, because it can be NaN. <see cref="Mean"/> does this for you.
    /// </remarks>
    public double[] ToArray() => Variable.ToArray(Element);

    /// <summary>Copies this element into a separate new array for each chain, preserving draw order.</summary>
    public IReadOnlyList<double[]> ToChainArrays() => Variable.ToChainArrays(Element);

    /// <summary>Copies this element into a new array. Use <see cref="ToArray"/>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public double[] Draws() => ToArray();

    /// <inheritdoc cref="ToChainArrays"/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public IReadOnlyList<double[]> ByChain() => ToChainArrays();

    /// <summary>Copies the draws to a [chain, draw] tensor, including strided destinations.</summary>
    /// <exception cref="ArgumentException">The destination has another shape, or its cells overlap.</exception>
    public void CopyDrawsTo(TensorSpan<double> destination) => Variable.CopyDrawsTo(Element, destination);

    /// <summary>Summarizes the quantity with a central 90% interval.</summary>
    public ElementSummary Summary() => Variable.Summary(Element);

    /// <summary>Summarizes the quantity with a central interval of the specified probability.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    public ElementSummary Summary(double level) => Variable.Summary(Element, level);

    /// <summary>Summarizes the quantity with a central interval, checking for cancellation.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public ElementSummary Summary(double level, CancellationToken cancellationToken) =>
        Variable.Summary(Element, level, cancellationToken);

    /// <summary>Estimates a percentile. For example, probability 0.5 gives the median.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The probability is outside [0, 1] or NaN.</exception>
    public double Quantile(double probability) => Variable.Quantile(probability, Element);

    /// <summary>Estimates the probability of an event, such as a coefficient above zero.</summary>
    /// <exception cref="ArgumentNullException">The predicate is null.</exception>
    public double Probability(Func<double, bool> predicate) => Variable.Probability(predicate, Element);

    /// <summary>Finds the shortest contiguous 90% interval across all chains.</summary>
    public CredibleInterval ShortestInterval() => Variable.ShortestInterval(element: Element);

    /// <summary>Finds the shortest contiguous interval across all chains.</summary>
    /// <remarks>Follows the same rules as <see cref="VariableDraws.ShortestInterval(double, int)"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    public CredibleInterval ShortestInterval(double level) => Variable.ShortestInterval(level, Element);

    /// <summary>Estimates the mean from the draws and their weights.</summary>
    /// <remarks>The result is the same as the mean in the summary, without the interval and the chain diagnostics.</remarks>
    public double Mean() => Variable.Mean(Element);

    /// <summary>Estimates the standard deviation from the draws and their weights.</summary>
    /// <remarks>Follows the same rules as <see cref="VariableDraws.StandardDeviation()"/>.</remarks>
    public double StandardDeviation() => Variable.StandardDeviation(Element);

    /// <summary>Estimates the median from the draws and their weights.</summary>
    /// <remarks>Follows the same rules as <see cref="VariableDraws.Median()"/>.</remarks>
    public double Median() => Variable.Median(Element);

    /// <summary>Estimates an event probability and its Monte Carlo error for this element.</summary>
    public MonteCarloPrecision ProbabilityPrecision(Func<double, bool> predicate) => Variable.ProbabilityPrecision(predicate, Element);

    /// <summary>Estimates a quantile and its Monte Carlo error for this element.</summary>
    public MonteCarloPrecision QuantilePrecision(double probability) => Variable.QuantilePrecision(probability, Element);

    /// <summary>Estimates the standard deviation and its Monte Carlo error for this element.</summary>
    public MonteCarloPrecision StandardDeviationPrecision() => Variable.StandardDeviationPrecision(Element);
}

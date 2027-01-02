// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Estimates for one quantity across the draws, its interval and its sampling diagnostics.</summary>
/// <param name="Name">The name of the variable, with the name or position of an element in brackets.</param>
/// <param name="Mean">The mean of the draws.</param>
/// <param name="StandardDeviation">The standard deviation of the draws.</param>
/// <param name="Lower">The lower limit of the interval.</param>
/// <param name="Upper">The upper limit of the interval.</param>
/// <param name="EffectiveSampleSize">
/// The effective sample size for the mean. It is neither the bulk nor the tail size that a printed table shows. For those, use
/// <see cref="BulkEffectiveSampleSize"/> and <see cref="TailEffectiveSampleSize"/>.
/// </param>
/// <param name="RHat">
/// The classic split R-hat on the original scale. It is not the rank R-hat that a printed table and
/// <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> use. For that, use <see cref="RankNormalizedRHat"/>.
/// </param>
/// <remarks>
/// The standard deviation measures how much the quantity varies across draws. The Monte Carlo standard error
/// measures how much the estimated mean might vary across repeated runs. More effective draws reduce this
/// second source of uncertainty.
/// <para>
/// <see cref="ClassicSplitRHat"/> uses the original scale. Start with <see cref="RankNormalizedRHat"/>,
/// which can detect differences in spread even when chain means agree.
/// </para>
/// <para>
/// <see cref="IntervalLevel"/>, <see cref="IntervalKind"/> and <see cref="QuantileMethod"/> say how <see cref="Lower"/>
/// and <see cref="Upper"/> were chosen, so a row keeps its meaning outside its table. They are null in a row that you
/// create yourself, unless you set them.
/// </para>
/// </remarks>
public sealed record ElementSummary(string Name, double Mean, double StandardDeviation, double Lower,
    double Upper, [property: EditorBrowsable(EditorBrowsableState.Never)] double EffectiveSampleSize,
    [property: EditorBrowsable(EditorBrowsableState.Never)] double RHat)
{
    private readonly Label _label = new(Name, null);

    /// <summary>Gets the name of the variable. A vector also has the name or position of the element in brackets.</summary>
    /// <remarks>
    /// Each call joins the two parts again. Many elements can share one long name, so a summary that kept the text of each
    /// would need far more memory than the draws.
    /// </remarks>
    public string Name
    {
        get => _label.ToString();
        init => _label = new(value, null);
    }

    // The text in the brackets.
    internal string? Element { init => _label = new(_label.Variable, value); }

    /// <summary>Gets the requested probability of the interval, such as 0.9 for 90%, or null if it is unknown.</summary>
    public double? IntervalLevel { get; init; }

    /// <summary>Gets the rule for choosing the limits of the interval, or null if it is unknown.</summary>
    public SummaryInterval? IntervalKind { get; init; }

    /// <summary>Gets how the limits of a central interval were estimated from the draws.</summary>
    /// <remarks>
    /// <see cref="Axiotypic.Statistics.QuantileMethod.Linear"/> for ordinary draws and
    /// <see cref="Axiotypic.Statistics.QuantileMethod.InvertedCdf"/> for draws that carry weights, even if the weights are
    /// equal. Null for a shortest interval. Its limits are two of the draws, chosen for the distance between them, so neither
    /// one estimates a given percentile. Also null if the method is unknown.
    /// </remarks>
    public QuantileMethod? QuantileMethod { get; init; }

    /// <summary>Gets the classic split R-hat on the original scale, or NaN if unavailable.</summary>
    /// <remarks>Use <see cref="RankNormalizedRHat"/> to check for differences in spread as well as location.</remarks>
    public double ClassicSplitRHat => RHat;

    /// <summary>Gets the effective sample size for the mean, accounting for any weights, or NaN if unavailable.</summary>
    public double MeanEffectiveSampleSize => EffectiveSampleSize;

    /// <summary>Gets the larger available ranked or folded split R-hat for unweighted chains.</summary>
    /// <remarks>
    /// A printed table and a sampling check call this rank R-hat. With one chain it compares only the two halves, so it can show
    /// drift but not agreement between starts.
    /// </remarks>
    public double RankNormalizedRHat { get; init; } = double.NaN;

    /// <summary>Gets the effective sample size of the rank-normalized draws.</summary>
    public double BulkEffectiveSampleSize { get; init; } = double.NaN;

    /// <summary>Gets the smaller available effective sample size for the lower and upper 5% tails.</summary>
    public double TailEffectiveSampleSize { get; init; } = double.NaN;

    /// <summary>Gets the estimated Monte Carlo standard error of the mean.</summary>
    /// <remarks>
    /// Divides the standard deviation by the square root of the effective sample size for the mean.
    /// The result is NaN when that sample size is unavailable. See
    /// <see href="https://doi.org/10.1214/20-BA1221">Vehtari et al. (2021)</see>, section 3.2 of the
    /// <see href="https://arxiv.org/abs/1903.08008v5">arXiv version</see>.
    /// </remarks>
    public double MonteCarloStandardError => StandardDeviation / Math.Sqrt(MeanEffectiveSampleSize);

    /// <summary>Tests whether the estimated Monte Carlo error of the mean is at most the tolerance in this quantity's units.</summary>
    /// <remarks>A missing or non-finite error never passes. Check sampling and model fit separately.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is negative or non-finite.</exception>
    public bool MeetsMeanTolerance(double tolerance)
    {
        if (!double.IsFinite(tolerance) || tolerance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }

        return MonteCarloStandardError >= 0 && MonteCarloStandardError <= tolerance;
    }

    // The generated text would put the name after the other values, because the property is declared here.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(CultureInfo.CurrentCulture, $"Name = {Name}, Mean = {Mean}, StandardDeviation = {StandardDeviation}, ")
            .Append(CultureInfo.CurrentCulture, $"Lower = {Lower}, Upper = {Upper}, ")
            .Append(CultureInfo.CurrentCulture, $"IntervalLevel = {IntervalLevel}, IntervalKind = {IntervalKind}, ")
            .Append(CultureInfo.CurrentCulture, $"QuantileMethod = {QuantileMethod}, ")
            .Append(CultureInfo.CurrentCulture, $"EffectiveSampleSize = {EffectiveSampleSize}, RHat = {RHat}, ")
            .Append(CultureInfo.CurrentCulture, $"RankNormalizedRHat = {RankNormalizedRHat}, ")
            .Append(CultureInfo.CurrentCulture, $"BulkEffectiveSampleSize = {BulkEffectiveSampleSize}, ")
            .Append(CultureInfo.CurrentCulture, $"TailEffectiveSampleSize = {TailEffectiveSampleSize}, ")
            .Append(CultureInfo.CurrentCulture, $"MonteCarloStandardError = {MonteCarloStandardError}");
        return true;
    }

    // Two labels with the same text are equal, however they divide it.
    private readonly struct Label(string variable, string? element) : IEquatable<Label>
    {
        public string Variable => variable;

        public override string ToString() => element is null ? variable : $"{variable}[{element}]";

        public bool Equals(Label other) => ToString() == other.ToString();

        public override bool Equals(object? obj) => obj is Label other && Equals(other);

        public override int GetHashCode() => ToString().GetHashCode(StringComparison.Ordinal);
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One diagnostic outside its limit or undefined despite having the required records.</summary>
public sealed class SamplingFinding
{
    private const string EachChain = "Each chain";

    internal SamplingFinding(SamplingDiagnostic diagnostic, double value, double limit, ElementDraws? quantity, int? chain) =>
        (Diagnostic, Value, Limit, Quantity, Chain) = (diagnostic, value, limit, quantity, chain);

    /// <summary>Gets the measure that raised the warning.</summary>
    public SamplingDiagnostic Diagnostic { get; }

    /// <summary>Gets the quantity for R-hat and ESS, or null for a chain diagnostic and for the warm-up steps.</summary>
    public ElementDraws? Quantity { get; }

    /// <summary>Gets the zero-based chain index, or null for a quantity diagnostic and for the warm-up steps, which every chain shares.</summary>
    public int? Chain { get; }

    /// <summary>Gets the measured value, NaN if undefined. R-hat can be positive infinity.</summary>
    public double Value { get; }

    /// <summary>Gets the limit applied to the value. For ESS this is the total over all chains.</summary>
    public double Limit { get; }

    /// <summary>Gets a suggested next step.</summary>
    /// <remarks>
    /// The text depends on the diagnostic, on whether its value is undefined and, for R-hat, on whether there is only one chain.
    /// It does not look at the model, so it can name a change that does not apply. For divergences and depth limit hits, a change
    /// to the model comes before a change to a setting.
    /// </remarks>
    public string Advice => Diagnostic switch
    {
        SamplingDiagnostic.Divergences =>
            "Try group effects in noncentered form, or lighter tails for a prior such as the Cauchy. "
                + "If neither applies, raise target acceptance.",
        SamplingDiagnostic.MaximumDepthHits =>
            "Center predictors that are far from zero, or merge parameters that the data cannot tell apart. "
                + "If neither applies, raise the depth limit.",
        SamplingDiagnostic.WarmupSteps =>
            "With so few steps, the sampler cannot learn a scale for each parameter and uses the same one for all. Raise Warmup, "
                + "preferably to its default of 500. If you want equal scales, set AdaptMass to false.",
        SamplingDiagnostic.Ebfmi when double.IsNaN(Value) => "Check whether the energy changes between draws.",
        SamplingDiagnostic.Ebfmi => "Try group effects in noncentered form, or lighter tails for a prior such as the Cauchy.",
        _ when double.IsNaN(Value) => "Check for constant or non-finite draws and chains that do not move.",
        SamplingDiagnostic.RankNormalizedRHat when HasOneChain =>
            "Run longer, with at least two chains. If R-hat stays high, compare the chains and their starting points.",
        SamplingDiagnostic.RankNormalizedRHat => "Run longer first. If R-hat stays high, compare the chains and their starting points.",
        _ => "Run longer. If ESS stays low and the model has group effects, try their other form.",
    };

    /// <summary>Shows the subject, diagnostic, value, limit and advice using the invariant culture.</summary>
    /// <remarks>
    /// The text rounds the value: three decimals for R-hat, two for E-BFMI, and a whole number for ESS and counts. If that would
    /// hide which side of the limit the value is on, the text shows more digits. <see cref="Value"/> holds them all.
    /// An R-hat that compares only the two halves of one chain is called a one-chain rank R-hat.
    /// </remarks>
    public override string ToString()
    {
        var subject = Quantity is not null ? PlanText.Escape(Quantity.Name)
            : Chain is null ? EachChain : string.Create(CultureInfo.InvariantCulture, $"Chain {Chain}");
        var value = double.IsNaN(Value) ? "undefined" : Value.ToString(ValueFormat(), CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture, $"{subject}  {Label} {value} ({Bound} {Limit}). {Advice}");
    }

    /// <summary>The same words as <see cref="ToString"/>, with the name as it is, because a writer escapes it.</summary>
    internal RichText Describe(ContentOptions options)
    {
        var subject = Quantity is not null ? Quantity.Name : Chain is null ? EachChain : options.Text($"Chain {Chain}");
        var value = double.IsNaN(Value) ? "undefined" : ContentNumbers.Show(Value, ValueFormat(), options);
        return subject + options.Text($": {Label} {value} ({Bound} {Limit}). {Advice}");
    }

    private string Label => Diagnostic == SamplingDiagnostic.RankNormalizedRHat && HasOneChain ? $"one-chain {Name(Diagnostic)}" : Name(Diagnostic);

    private bool HasOneChain => Quantity?.Variable.Chains == 1;

    private string Bound => HasMaximum ? "maximum" : "minimum";

    private bool HasMaximum => Diagnostic is SamplingDiagnostic.Divergences or SamplingDiagnostic.MaximumDepthHits
        or SamplingDiagnostic.RankNormalizedRHat;

    /// <summary>The format with the fewest digits, from the usual number up, that still shows the value past its limit.</summary>
    private string ValueFormat()
    {
        // The estimates vary between runs, so more digits than these say nothing about the model.
        var decimals = Diagnostic switch
        {
            SamplingDiagnostic.RankNormalizedRHat => 3,
            SamplingDiagnostic.Ebfmi => 2,
            _ => 0,
        };
        for (; decimals <= 15; decimals++)
        {
            var format = "F" + decimals.ToString(CultureInfo.InvariantCulture);
            // Compare the number that a reader sees. It can be on the limit, or on the other side of a limit with more digits.
            var shown = double.Parse(Value.ToString(format, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            if (HasMaximum ? shown > Limit : shown < Limit)
            {
                return format;
            }
        }

        // The shortest text that gives the same double when read, so it differs from the limit.
        return "R";
    }

    internal static string Name(SamplingDiagnostic diagnostic) => diagnostic switch
    {
        SamplingDiagnostic.Divergences => "divergences",
        SamplingDiagnostic.MaximumDepthHits => "depth limit hits",
        SamplingDiagnostic.RankNormalizedRHat => "rank R-hat",
        SamplingDiagnostic.BulkEffectiveSampleSize => "bulk ESS",
        SamplingDiagnostic.TailEffectiveSampleSize => "tail ESS",
        SamplingDiagnostic.Ebfmi => "E-BFMI",
        SamplingDiagnostic.WarmupSteps => "warm-up steps",
        _ => throw new ArgumentOutOfRangeException(nameof(diagnostic)),
    };
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The kind of disagreement between the chains of a fit, with the measures and limits that decided it.</summary>
/// <remarks>
/// The name is the first of these that applies:
/// <list type="number">
/// <item><see cref="ChainDisagreement.None"/> if <see cref="RHat"/> is at most <see cref="MaxRHat"/>.</item>
/// <item><see cref="ChainDisagreement.RowsAgree"/> if <see cref="RowRHat"/> is below <see cref="MaxRowRHat"/>, and some
/// quantity splits the chains into two groups whose draws do not overlap.</item>
/// <item><see cref="ChainDisagreement.Stuck"/> if <see cref="LogDensityGap"/> is above <see cref="LogDensityGapLimit"/>, and
/// the chain with the lowest log density also fits the rows worse than the chain with the highest.</item>
/// <item><see cref="ChainDisagreement.RowsDiffer"/> if <see cref="RowRHat"/> is at least <see cref="MaxRowRHat"/> and
/// <see cref="ChainsSettled"/> is true.</item>
/// <item><see cref="ChainDisagreement.Unknown"/> otherwise.</item>
/// </list>
/// The limits come from trials and are not exact. Judge a value near a limit for yourself. In a model with many parameters the
/// log density varies more, so the limit for the gap is higher and can miss a chain that is stuck.
/// </remarks>
public sealed class ChainComparison : IContentSource
{
    /// <summary>The largest R-hat for which the chains count as agreeing here. <see cref="ParameterDraws.CheckSampling"/> is stricter.</summary>
    public const double MaxRHat = 1.1;

    /// <summary>The R-hat below which the chains agree about the rows, or about their expected values.</summary>
    public const double MaxRowRHat = 1.05;

    // If two regions are equally wide, a gap of 10 gives one about 1/22,000 of the probability of the other.
    private const double LeastGap = 10;
    private const double DeviationsInGap = 5;

    internal ChainComparison(double rHat, ElementDraws? quantity, ElementDraws? separatedQuantity, bool settled,
        double[] logDensities, double largestDeviation, double[] logLikelihoods, RowComparison[] rows)
    {
        RHat = rHat;
        Quantity = quantity;
        SeparatedQuantity = separatedQuantity;
        ChainsSettled = settled;
        LogDensities = logDensities.AsReadOnly();
        LogDensityGap = logDensities.Max() - logDensities.Min();
        LogDensityGapLimit = Math.Max(LeastGap, DeviationsInGap * largestDeviation);
        LogLikelihoods = logLikelihoods.AsReadOnly();
        Rows = rows.AsReadOnly();
        RowRHat = rows.Length == 0 ? null : rows.Max(row => row.RHat);
        ExpectedRHat = rows.Max(row => row.ExpectedRHat);
        Disagreement = Name();
    }

    /// <summary>Gets the kind of disagreement.</summary>
    public ChainDisagreement Disagreement { get; }

    /// <summary>Gets the largest rank-normalized R-hat over all quantities, or NaN if the fit has too few chains or draws to compare.</summary>
    public double RHat { get; }

    /// <summary>Gets the quantity with the largest R-hat, or null if the fit has too few chains or draws to compare.</summary>
    public ElementDraws? Quantity { get; }

    /// <summary>
    /// Gets the quantity with the largest R-hat among those that split the chains into two groups whose draws do not overlap,
    /// or null if there is none.
    /// </summary>
    public ElementDraws? SeparatedQuantity { get; }

    /// <summary>Gets whether, for some quantity that the chains disagree about, each chain looks settled on its own.</summary>
    /// <remarks>A settled chain has an R-hat below 1.05 by itself, and a bulk effective sample size above a tenth of its draws.</remarks>
    public bool ChainsSettled { get; }

    /// <summary>Gets the mean log density of each chain.</summary>
    public IReadOnlyList<double> LogDensities { get; }

    /// <summary>Gets the difference between the highest and lowest of <see cref="LogDensities"/>.</summary>
    /// <remarks>
    /// It does not show which chain is right. A narrow region can have a high density and hold little probability. The
    /// group effects of a hierarchy have such a region where their standard deviation is close to zero.
    /// </remarks>
    public double LogDensityGap { get; }

    /// <summary>
    /// Gets the gap above which a chain can count as stuck. It is 10, or five times the largest standard deviation of the
    /// log density within a chain if that is larger.
    /// </summary>
    public double LogDensityGapLimit { get; }

    /// <summary>Gets the mean log likelihood of all observed rows together for each chain, or an empty list if the model has no rows.</summary>
    public IReadOnlyList<double> LogLikelihoods { get; }

    /// <summary>Gets the comparison for each named observation, in the order of the model.</summary>
    public IReadOnlyList<RowComparison> Rows { get; }

    /// <summary>Gets the largest R-hat over the log likelihoods of all observed rows, or null if the model has no rows.</summary>
    /// <remarks>
    /// A value near 1 does not show that the chains agree about new data. See <see cref="ExpectedRHat"/>.
    /// </remarks>
    public double? RowRHat { get; }

    /// <summary>Gets the largest R-hat over the expected values of the observed rows, or null if no row has one.</summary>
    public double? ExpectedRHat { get; }

    /// <summary>Gets a suggested next step.</summary>
    public string Advice => Disagreement switch
    {
        ChainDisagreement.None => "Check the warnings from CheckSampling as well. Chains that agree can still all have missed another answer.",
        ChainDisagreement.RowsAgree when ExpectedRHat >= MaxRowRHat =>
            "The chains expect different values for new observations. Report each answer, or add what the model leaves out. " +
            "A constraint that removes one region would discard an answer.",
        ChainDisagreement.RowsAgree when Rows.All(row => row.ExpectedRHat is not null) =>
            "The chains also expect the same values for new observations of these rows. The regions probably describe the same " +
            "model with the names of its parts swapped, or with signs flipped. If so, put the parts in order or fix a sign.",
        ChainDisagreement.RowsAgree =>
            "The model does not give an expected value for every row, so the chains may still disagree about new observations. " +
            "Put parts in order or fix a sign only if you know that this does not change what the model means.",
        ChainDisagreement.Stuck =>
            "Start the chains from better points, or use a prior that rules the region out. Do not assume that the chain with " +
            "the highest log density is right.",
        ChainDisagreement.RowsDiffer =>
            "Report each answer, or add what the model leaves out. These measures do not show how probable each region is. In a " +
            "model with many parameters, one region can still be far less probable than another. The number of chains in a " +
            "region does not measure its probability.",
        _ when double.IsNaN(RHat) => "Run at least two chains, and preferably four, with at least four draws each.",
        _ => "Check the warnings from CheckSampling first. Chains that move slowly are a common cause. A longer run, or another " +
            "form of the model, can help.",
    };

    /// <summary>Describes the result, with the measures and the advice.</summary>
    /// <param name="options">The culture.</param>
    /// <returns>A paragraph for the result, one for the measures and one for the advice.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<Block> blocks = [new ParagraphBlock(DescribeResult())];
        if (!double.IsNaN(RHat))
        {
            blocks.Add(new ParagraphBlock(DescribeMeasures(options)));
        }

        blocks.Add(new ParagraphBlock(Advice));
        return RichContent.Create([.. blocks]);
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    private ChainDisagreement Name()
    {
        if (double.IsNaN(RHat))
        {
            return ChainDisagreement.Unknown;
        }

        if (RHat <= MaxRHat)
        {
            return ChainDisagreement.None;
        }

        // This comes before the gap. If the chains fit the rows equally well, chance decides which one fits them slightly worse.
        if (RowRHat < MaxRowRHat && SeparatedQuantity is not null)
        {
            return ChainDisagreement.RowsAgree;
        }

        if (LogDensityGap > LogDensityGapLimit && LowestChainFitsRowsWorse())
        {
            return ChainDisagreement.Stuck;
        }

        return RowRHat >= MaxRowRHat && ChainsSettled ? ChainDisagreement.RowsDiffer : ChainDisagreement.Unknown;
    }

    private bool LowestChainFitsRowsWorse()
    {
        if (LogLikelihoods.Count == 0)
        {
            return true;
        }

        var (lowest, highest) = (0, 0);
        for (var chain = 1; chain < LogDensities.Count; chain++)
        {
            lowest = LogDensities[chain] < LogDensities[lowest] ? chain : lowest;
            highest = LogDensities[chain] > LogDensities[highest] ? chain : highest;
        }

        return LogLikelihoods[lowest] < LogLikelihoods[highest];
    }

    private string DescribeResult() => Disagreement switch
    {
        ChainDisagreement.None => "The chains agree well enough that there is no disagreement to explain.",
        ChainDisagreement.RowsAgree => "The chains stayed in separate regions that fit the observed rows equally well.",
        ChainDisagreement.Stuck => "At least one chain stayed in a region that fits far worse.",
        ChainDisagreement.RowsDiffer => "Each chain settled, but the regions explain the observed rows differently.",
        _ when double.IsNaN(RHat) => "The fit has too few chains or draws to compare.",
        _ => "The chains disagree, and these measures do not show why.",
    };

    private RichText DescribeMeasures(ContentOptions options)
    {
        var text = options.Text($"The largest R-hat is {RHat:F3} (limit {MaxRHat}), for ") + Quantity!.Name + options.Text(
            $". The mean log density differs by {LogDensityGap:G3} between chains (limit {LogDensityGapLimit:G3}).");
        if (RowRHat is not { } rowRHat)
        {
            return text + " The model has no observed rows to compare.";
        }

        text += options.Text($" The largest R-hat for the log likelihood of a row is {rowRHat:F3} (limit {MaxRowRHat}).");
        return ExpectedRHat is { } expected
            ? text + options.Text($" The largest for the expected value of a row is {expected:F3} (limit {MaxRowRHat}).") : text;
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The kind of disagreement between the chains of a fit, with the measures and limits that decided it.</summary>
/// <remarks>
/// The name is <see cref="ChainDisagreement.None"/> if <see cref="RHat"/> is at most <see cref="MaxRHat"/>. Any other name
/// except <see cref="ChainDisagreement.Unknown"/> needs a <see cref="SeparatedQuantity"/>, which shows that the chains stayed
/// apart, and <see cref="LogProbabilities"/>. Then the first of these that applies is the name:
/// <list type="bullet">
/// <item><see cref="ChainDisagreement.Stuck"/> if one of <see cref="LogProbabilities"/> is below
/// <see cref="MinLogProbability"/>.</item>
/// <item><see cref="ChainDisagreement.RowsAgree"/> if <see cref="RowRHat"/> is below <see cref="MaxRowRHat"/>.</item>
/// <item><see cref="ChainDisagreement.RowsDiffer"/> if <see cref="RowRHat"/> is not below <see cref="MaxRowRHat"/> and
/// <see cref="ChainsSettled"/> is true.</item>
/// </list>
/// The limits come from trials and are not exact. Judge a value near a limit for yourself.
/// </remarks>
public sealed class ChainComparison : IContentSource
{
    /// <summary>
    /// The largest R-hat for which the chains count as agreeing here.
    /// <see cref="ParameterDraws.CheckSampling(SamplingCheckOptions?)"/> is stricter.
    /// </summary>
    public const double MaxRHat = 1.1;

    /// <summary>The R-hat below which the chains agree about the rows, or about their expected values.</summary>
    public const double MaxRowRHat = 1.05;

    /// <summary>
    /// The R-hat between the two halves of a chain below which it counts as settled, if another chain does not. The limit is
    /// <see cref="MaxRHat"/> if all chains are below that.
    /// </summary>
    public const double MaxSettledRHat = 1.05;

    /// <summary>
    /// The log probability below which a region counts as far less probable than the most probable one. It is the logarithm of
    /// 1/10,000.
    /// </summary>
    public const double MinLogProbability = -9.210340371976182;

    private const string LongerFirst = "Run longer first, because chains that move slowly can stay apart for a while. ";

    private const string OnlyIfKnown =
        "The regions may describe the same model with the names of its parts swapped, or with signs flipped. Put the parts in " +
        "order or fix a sign only if you know that this does not change what the model means.";

    private readonly bool _moved;

    internal ChainComparison(double rHat, ElementDraws? quantity, ElementDraws? separatedQuantity, bool settled,
        double[] logDensities, double[] logProbabilities, double[] logLikelihoods, RowComparison[] rows, bool moved = true)
    {
        _moved = moved;
        RHat = rHat;
        Quantity = quantity;
        SeparatedQuantity = separatedQuantity;
        ChainsSettled = settled;
        LogDensities = logDensities.AsReadOnly();
        LogProbabilities = logProbabilities.AsReadOnly();
        LogLikelihoods = logLikelihoods.AsReadOnly();
        Rows = rows.AsReadOnly();
        RowRHat = rows.Length == 0 ? null : rows.Max(row => row.RHat);
        ExpectedRHat = rows.Max(row => row.ExpectedRHat);
        Disagreement = Name();
    }

    /// <summary>Gets the kind of disagreement.</summary>
    public ChainDisagreement Disagreement { get; }

    /// <summary>Gets the largest rank-normalized R-hat over all quantities, or NaN if none is defined.</summary>
    /// <remarks>It is NaN if the fit has too few chains or draws to compare, or if every draw is the same.</remarks>
    public double RHat { get; }

    /// <summary>Gets the quantity with the largest R-hat, or null if <see cref="RHat"/> is NaN.</summary>
    public ElementDraws? Quantity { get; }

    /// <summary>
    /// Gets the quantity with the largest R-hat among those that show that the chains stayed apart, or null if there is none.
    /// </summary>
    /// <remarks>
    /// Such a quantity splits the settled chains into two groups whose draws do not overlap. The chains are settled if the R-hat
    /// between the two halves of each is below <see cref="MaxRHat"/>. Up to a quarter of the chains can be left out, and the
    /// others must then be below <see cref="MaxSettledRHat"/>. Otherwise the chains may only be moving slowly.
    /// </remarks>
    public ElementDraws? SeparatedQuantity { get; }

    /// <summary>
    /// Gets whether the chains are settled, all or at least three quarters of them, for the log likelihood of the row that they
    /// disagree about most. The value is false if the model has no rows.
    /// </summary>
    public bool ChainsSettled { get; }

    /// <summary>Gets the mean log density of each chain.</summary>
    /// <remarks>
    /// A higher value does not show that a chain is right. A narrow region can have a high density and hold little
    /// probability. <see cref="LogProbabilities"/> also counts how wide each region is.
    /// </remarks>
    public IReadOnlyList<double> LogDensities { get; }

    /// <summary>
    /// Gets the estimated log probability of the region that each chain explored, relative to the most probable of these
    /// regions. The value is NaN for a chain that was left out for <see cref="SeparatedQuantity"/>. The list is empty if there is
    /// no such quantity or no estimate.
    /// </summary>
    /// <remarks>
    /// The most probable region has the value 0. A value of -2.3 means about a tenth of its probability. The estimate treats
    /// each region as a normal distribution: it adds half the log determinant of the covariance of the draws to their mean log
    /// density. It is rough if a region has another shape. Each chain used in the estimate needs at least two draws per
    /// unconstrained coordinate and variation in every direction. Do not add the values of chains in the same region.
    /// </remarks>
    public IReadOnlyList<double> LogProbabilities { get; }

    /// <summary>Gets the mean log likelihood of all observed rows together for each chain, or an empty list if there are no rows to compare.</summary>
    public IReadOnlyList<double> LogLikelihoods { get; }

    /// <summary>Gets the comparison for each named observation, in the order of the model.</summary>
    public IReadOnlyList<RowComparison> Rows { get; }

    /// <summary>Gets the largest R-hat over the log likelihoods of all observed rows, or null if the model has no rows.</summary>
    /// <remarks>
    /// A value near 1 does not show that the chains agree about new data. See <see cref="ExpectedRHat"/>.
    /// </remarks>
    public double? RowRHat { get; }

    /// <summary>Gets the largest R-hat over the expected values of the observed rows, or null if no row has one.</summary>
    /// <remarks>
    /// It compares means only. Chains with the same means can still disagree about other features of new data, such as how much
    /// it varies or how two measurements vary together.
    /// </remarks>
    public double? ExpectedRHat { get; }

    /// <summary>Gets a suggested next step.</summary>
    public string Advice => Disagreement switch
    {
        ChainDisagreement.None => "Check the warnings from CheckSampling as well. Chains that agree can still all have missed another answer.",
        ChainDisagreement.RowsAgree when ExpectedRHat >= MaxRowRHat =>
            LongerFirst + "The chains expect different values for new observations. Report each answer, or add what the model leaves out. " +
            "A constraint that removes one region would discard an answer.",
        ChainDisagreement.RowsAgree when Rows.All(row => row.ExpectedRHat is not null) =>
            LongerFirst + "The chains also expect the same mean for each row. They can still disagree about other features of new data, such as " +
            "how two measurements vary together. " + OnlyIfKnown,
        ChainDisagreement.RowsAgree =>
            LongerFirst + "The model does not give an expected value for every row, so the chains may still disagree about new observations. " +
            OnlyIfKnown,
        ChainDisagreement.Stuck =>
            "Start the chains from better points, or use a prior that rules the region out. The estimate compares only the regions " +
            "that these chains found, so the most probable of them can still be wrong.",
        ChainDisagreement.RowsDiffer =>
            "Report each answer, or add what the model leaves out. LogProbabilities gives a rough estimate of how probable each " +
            "region is. The number of chains in a region does not measure its probability.",
        _ when !_moved => "The chains never moved. Check the starting points, the step size and the warnings from CheckSampling.",
        _ when double.IsNaN(RHat) => "Run at least two chains, and preferably four, with at least four draws each.",
        _ when SeparatedQuantity is not null && LogProbabilities.Count == 0 =>
            "The chains stayed apart, but the probability of each region could not be estimated. Keep at least twice as many draws " +
            "in each chain as there are unconstrained coordinates. Check that the draws vary in every direction.",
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

        if (SeparatedQuantity is null || LogProbabilities.Count == 0)
        {
            return ChainDisagreement.Unknown;
        }

        // This comes first, because an improbable region is no fair answer, however well it fits the rows.
        return LowestLogProbability() < MinLogProbability ? ChainDisagreement.Stuck
            : RowRHat < MaxRowRHat ? ChainDisagreement.RowsAgree
            : RowRHat is not null && ChainsSettled ? ChainDisagreement.RowsDiffer
            : ChainDisagreement.Unknown;
    }

    private double LowestLogProbability() => LogProbabilities.Where(value => !double.IsNaN(value)).Min();

    private string DescribeResult() => Disagreement switch
    {
        ChainDisagreement.None => "The chains agree well enough that there is no disagreement to explain.",
        ChainDisagreement.RowsAgree => "The chains stayed apart, and they fit the observed rows equally well.",
        ChainDisagreement.Stuck => "At least one chain stayed in a region that is far less probable than another.",
        ChainDisagreement.RowsDiffer => "The chains stayed apart, and their regions explain the observed rows differently.",
        _ when !_moved => "Every draw is the same, so there is nothing to compare.",
        _ when double.IsNaN(RHat) => "The fit has too few chains or draws to compare.",
        _ => "The chains disagree, and these measures do not show why.",
    };

    private RichText DescribeMeasures(ContentOptions options)
    {
        var text = options.Text($"The largest R-hat is {RHat:F3} (limit {MaxRHat}), for ") + Quantity!.Name + ".";
        if (LogProbabilities.Count > 0)
        {
            text += options.Text(
                $" The lowest log probability of a region is {LowestLogProbability():F1}, relative to the most probable (limit {MinLogProbability:F1}).");
        }

        if (RowRHat is not { } rowRHat)
        {
            return text + " The model has no observed rows to compare.";
        }

        text += options.Text($" The largest R-hat for the log likelihood of a row is {rowRHat:F3} (limit {MaxRowRHat}).");
        return ExpectedRHat is { } expected
            ? text + options.Text($" The largest for the expected value of a row is {expected:F3} (limit {MaxRowRHat}).") : text;
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Ordered answers, such as never, sometimes and often. A larger predictor makes higher answers more likely.</summary>
/// <remarks>
/// <para>
/// For a predictor η and increasing thresholds c, the probability of an answer at or below level k is
/// <c>Logistic(c[k] − η)</c>. The probability of one answer is the difference between the values at its two thresholds.
/// This is the cumulative logit model, also called the proportional odds model. Adding x to the predictor multiplies the
/// odds of an answer above any given threshold by exp(x), whichever threshold you choose.
/// </para>
/// <para>
/// Adding the same number to the predictor and to every threshold changes no probability. The data therefore cannot find
/// an intercept as well as the thresholds. Leave the intercept out of the predictor.
/// </para>
/// <para>
/// With two answers there is one threshold, and the model is <c>Binomial(Logistic(η − c))</c> for the higher answer.
/// </para>
/// </remarks>
/// <example>
/// Ten people say how often they felt tired. The last five work a new rota. The slope compares the two groups.
/// <code language="csharp">
/// using Axiotypic.Statistics.Bayesian;
/// string[] labels = ["never", "sometimes", "often"];
/// var tired = new OrderedAnswers(labels,
///     ["often", "sometimes", "often", "often", "sometimes", "sometimes", "never", "sometimes", "often", "never"]);
/// double[] newRota = [0, 0, 0, 0, 0, 1, 1, 1, 1, 1];
/// var model = new Model();
/// var change = model.Parameter("change", new Normal(0, 1));
/// var cuts = model.Thresholds("cuts", labels, first: new Normal(-1, 1.5), gaps: new HalfNormal(2));
/// model.Observe("tired", new OrderedLogistic(change * newRota, cuts), tired);
/// var fit = model.Sample(new NutsOptions(42));
/// // Each row has three probabilities, in the order of the labels. The last one is often, for a person on the new rota.
/// var chance = model.PredictExpectedResponse(fit)["tired"];
/// System.Console.WriteLine($"{chance.Summary(chance.Length - 1).Mean:F2}");
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Bayesian
///
/// let labels = [| "never"; "sometimes"; "often" |]
/// let onOldRota = [| "often"; "sometimes"; "often"; "often"; "sometimes" |]
/// let onNewRota = [| "sometimes"; "never"; "sometimes"; "often"; "never" |]
/// let tired = OrderedAnswers(labels, ReadOnlySpan&lt;string>(Array.append onOldRota onNewRota))
/// let newRota = [| 0.; 0.; 0.; 0.; 0.; 1.; 1.; 1.; 1.; 1. |]
/// let model = Model()
/// let change = model.Parameter("change", Normal(0., 1.))
/// let cuts = model.Thresholds("cuts", labels, first = Normal(-1., 1.5), gaps = HalfNormal(2.))
/// let predictor = change * newRota
/// model.Observe("tired", OrderedLogistic(predictor, cuts), tired)
/// let fit = model.Sample(NutsOptions 42UL)
/// // Each row has three probabilities, in the order of the labels. The last one is often, for a person on the new rota.
/// let chance = model.PredictExpectedResponse(fit)["tired"]
/// printfn "%.2f" (chance.Summary(chance.Length - 1).Mean)
/// </code>
/// </example>
public sealed class OrderedLogistic
{
    private readonly (string Name, Expr Value)[] _named;

    /// <summary>Combines a predictor with the thresholds between the answers.</summary>
    /// <param name="predictor">One value for all rows or one per row, on the log odds scale. It can be any real number.</param>
    /// <param name="thresholds">
    /// The thresholds from <see cref="Model.Thresholds"/>. If each group has its own, look up the group of each row first,
    /// as in <c>thresholds[groups]</c>.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A constant predictor is not finite.</exception>
    /// <exception cref="ArgumentException">
    /// The arguments belong to different models, or each group has its own thresholds and the rows have no groups yet.
    /// </exception>
    public OrderedLogistic(DistributionInput predictor, ThresholdsExpr thresholds)
    {
        Predictor = predictor.AsExpression(nameof(predictor));
        ArgumentNullException.ThrowIfNull(thresholds);
        if (Predictor.Owner is not null && Predictor.Owner != thresholds.Values.Owner)
        {
            throw new ArgumentException("The predictor and the thresholds belong to different models.", nameof(thresholds));
        }

        if (thresholds.NeedsRows)
        {
            throw new ArgumentException("Each group has its own thresholds. Look up the group of each row first, as in " +
                "thresholds[groups].", nameof(thresholds));
        }

        Thresholds = thresholds;
        Inputs = [Predictor, thresholds.Values];
        _named = [("predictor", Predictor)];
    }

    /// <summary>Returns one log probability per row without adding evidence.</summary>
    /// <remarks>
    /// The logarithm stays accurate where a probability is too small to find by subtraction, for example between two
    /// thresholds that are almost equal.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The answers are null.</exception>
    /// <exception cref="ArgumentException">
    /// The answers have other labels than the thresholds, or the same labels in another order, or the inputs do not fit
    /// the number of rows.
    /// </exception>
    public Expr LogProbabilities(OrderedAnswers answers)
    {
        Validate(null, answers, nameof(answers), nameof(answers));
        return LogTerms(answers.Positions);
    }

    internal const string Name = nameof(OrderedLogistic);

    internal Expr Predictor { get; }

    internal ThresholdsExpr Thresholds { get; }

    internal Expr[] Inputs { get; }

    internal int AnswerCount => Thresholds.AnswerCount;

    // Checks the labels too. A reversed list would otherwise fit without an error and turn the sign of every slope.
    internal void Validate(object? owner, OrderedAnswers answers, string answersParameter, string parameter)
    {
        ArgumentNullException.ThrowIfNull(answers, answersParameter);
        ValidateLabels(answers.Labels, answersParameter);
        Validate(owner, answers.Count, parameter);
    }

    internal void ValidateLabels(IReadOnlyList<string> answers, string parameter)
    {
        if (!answers.SequenceEqual(Thresholds.LabelArray, StringComparer.Ordinal))
        {
            throw new ArgumentException($"The answers have the labels {Show(answers)}, and the thresholds have " +
                $"{Show(Thresholds.LabelArray)}. Use the same labels in the same order.", parameter);
        }
    }

    /// <summary>
    /// Returns why the positions of two responses do not mean the same answers, or null. A count or a response from another
    /// source has no labels, so there is nothing to compare.
    /// </summary>
    internal static string? LabelMismatch(string[]? first, string[]? second) =>
        first is null || second is null || first.AsSpan().SequenceEqual(second) ? null
            : $"The labels of the ordered answers differ. One has {Show(first)} and the other has {Show(second)}.";

    internal void Validate(object? owner, int count, string parameter)
    {
        if (owner is not null && Thresholds.Values.Owner != owner)
        {
            throw new ArgumentException("The distribution refers to another model.", parameter);
        }

        DistributionInputs.Validate(Thresholds.Values.Owner, count, null, parameter, _named);
        if (Thresholds.Rows is { } rows && rows.Length != count)
        {
            throw new ArgumentException($"The thresholds have groups for {rows.Length} rows. Expected {count}.", parameter);
        }
    }

    // Each row keeps the positions of the thresholds below and above its answer and of the gap between them, or -1 if there
    // is none. Each set has one gap fewer than it has thresholds, and all the gaps come after all the thresholds.
    internal Expr LogTerms(ReadOnlySpan<int> answers)
    {
        var rows = answers.Length;
        var last = AnswerCount - 1;
        var thresholds = Thresholds.Values.Length;
        var indices = new int[checked(3 * rows)];
        for (var i = 0; i < rows; i++)
        {
            var start = Start(i);
            indices[i] = answers[i] == 0 ? -1 : start + answers[i] - 1;
            indices[rows + i] = answers[i] == last ? -1 : start + answers[i];
            indices[(2 * rows) + i] = answers[i] == 0 || answers[i] == last ? -1
                : thresholds + start - Set(i) + answers[i] - 1;
        }

        return new Expr(Operation.OrderedLogistic, rows, Predictor, Thresholds.Bounds, indices: indices);
    }

    /// <summary>Keeps some rows of the predictor and their thresholds.</summary>
    internal OrderedLogistic ForRows(int[] rows) => new(SelectedRows.Take(Predictor, rows), Thresholds.ForRows(rows));

    // The position of the first threshold of a row.
    private int Start(int row) => Set(row) * (AnswerCount - 1);

    private int Set(int row) => Thresholds.Rows is { } rows ? rows[row] : 0;

    /// <summary>Writes the probability of each answer in one row.</summary>
    internal void Probabilities(double predictor, ReadOnlySpan<double> thresholds, int row, Span<double> output) =>
        OrderedLogisticKernels.Probabilities(predictor, thresholds.Slice(Start(row), AnswerCount - 1), output);

    /// <summary>Draws the position of the answer in one row.</summary>
    internal int Draw(double predictor, ReadOnlySpan<double> thresholds, int row, IRandomSource rng) =>
        OrderedLogisticKernels.Draw(predictor, thresholds.Slice(Start(row), AnswerCount - 1), rng.NextDouble());

    private static string Show(IReadOnlyList<string> labels) =>
        string.Join(", ", labels.Select(label => $"'{PlanText.Escape(label)}'"));
}

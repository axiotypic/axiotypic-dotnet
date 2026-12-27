// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.Modeling;

/// <summary>A plan with the rows of one study that passed its checks, ready to fit. It never changes.</summary>
public sealed class BoundAnalysis
{
    private readonly BoundEstimand[] _estimands;

    internal BoundAnalysis(AnalysisPlan plan, StudyData data, RunRequest request, RegressionSpec specification,
        string[] rowKeys, BoundEstimand[] estimands, RunIssue[] notes)
    {
        Plan = plan;
        Data = data;
        Request = request;
        Specification = specification;
        RowKeys = ImmutableCollectionsMarshal.AsImmutableArray(rowKeys);
        Notes = ImmutableCollectionsMarshal.AsImmutableArray(notes);
        _estimands = estimands;
    }

    /// <summary>Gets the plan.</summary>
    public AnalysisPlan Plan { get; }

    /// <summary>Gets the data of the study.</summary>
    public StudyData Data { get; }

    /// <summary>Gets the request, with the seed and any expected grid.</summary>
    public RunRequest Request { get; }

    /// <summary>Gets the design and the counts of this study, for any method that fits a <see cref="RegressionSpec"/>.</summary>
    public RegressionSpec Specification { get; }

    /// <summary>Gets the key of each row of <see cref="Specification"/> as text. The keys are not predictors.</summary>
    public IReadOnlyList<string> RowKeys { get; }

    /// <summary>Gets the issues that did not stop the binding. Report them with the results.</summary>
    public IReadOnlyList<RunIssue> Notes { get; }

    /// <summary>Gets an estimand of the plan as a contrast of the coefficients of this study.</summary>
    /// <param name="id">The name of the estimand.</param>
    /// <exception cref="ArgumentException">The plan has no such estimand.</exception>
    public BoundEstimand Resolve(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return Array.Find(_estimands, estimand => estimand.Estimand.Id == id)
            ?? throw new ArgumentException($"The plan has no estimand '{id}'.", nameof(id));
    }
}

/// <summary>An estimand as a contrast of the coefficients of one study, with what the study observed near its profiles.</summary>
public sealed class BoundEstimand
{
    internal BoundEstimand(Estimand estimand, Contrast contrast, ProfileSupport first, ProfileSupport second) =>
        (Estimand, Contrast, First, Second) = (estimand, contrast, first, second);

    /// <summary>Gets the estimand from the plan.</summary>
    public Estimand Estimand { get; }

    /// <summary>
    /// Gets the contrast, which has one row. It is the design row of the first profile minus that of the second, so its
    /// value for a set of coefficients is the log odds ratio.
    /// </summary>
    public Contrast Contrast { get; }

    /// <summary>
    /// Gets the variance that the log odds ratio has before any data, if each coefficient has an independent prior with
    /// variance 1.
    /// </summary>
    /// <remarks>
    /// This is the sum of the squared weights in <see cref="Contrast"/>. If every prior has another variance, multiply by it.
    /// A center or a divisor that the plan learns from each study changes the weights. The same prior on the coefficients is
    /// then another prior on the estimand, and this value shows by how much. An estimate that uses no prior does not change.
    /// </remarks>
    public double UnitPriorVariance => TensorPrimitives.SumOfSquares(Contrast.RowSpan(0));

    /// <summary>Gets what the study observed near the first profile.</summary>
    public ProfileSupport First { get; }

    /// <summary>Gets what the study observed near the second profile.</summary>
    public ProfileSupport Second { get; }

    /// <summary>Gets whether either profile lies outside the values that the study observed.</summary>
    public bool IsExtrapolation => !First.IsObserved || !Second.IsObserved;
}

/// <summary>What a study observed in the rows that have every category of a profile and at least one trial.</summary>
/// <remarks>
/// Each numeric input is compared with its own range. With two or more numeric inputs, a combination that no row comes
/// near can still pass.
/// </remarks>
public sealed class ProfileSupport
{
    internal ProfileSupport(Profile profile, int rowCount, ObservedRange[] ranges)
    {
        Profile = profile;
        RowCount = rowCount;
        Ranges = ImmutableCollectionsMarshal.AsImmutableArray(ranges);
    }

    /// <summary>Gets the profile.</summary>
    public Profile Profile { get; }

    /// <summary>Gets the number of rows that have every category of the profile and at least one trial.</summary>
    public int RowCount { get; }

    /// <summary>Gets the range of each numeric input in those rows. It is empty if there are no such rows.</summary>
    public IReadOnlyList<ObservedRange> Ranges { get; }

    /// <summary>Gets whether there are such rows and every value of the profile lies in its range.</summary>
    public bool IsObserved => RowCount > 0 && Ranges.All(range => range.IsObserved);
}

/// <summary>The range of one numeric input near a profile, and the value of the profile.</summary>
public sealed class ObservedRange
{
    internal ObservedRange(string column, double value, double minimum, double maximum) =>
        (Column, Value, Minimum, Maximum) = (column, value, minimum, maximum);

    /// <summary>Gets the input.</summary>
    public string Column { get; }

    /// <summary>Gets the value in the profile.</summary>
    public double Value { get; }

    /// <summary>Gets the smallest value in the rows.</summary>
    public double Minimum { get; }

    /// <summary>Gets the largest value in the rows.</summary>
    public double Maximum { get; }

    /// <summary>Gets whether the value lies in the range. Both ends count.</summary>
    public bool IsObserved => Value >= Minimum && Value <= Maximum;
}

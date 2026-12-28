// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;

internal static class AgeAndGroup
{
    // Each row records the number of successes in ten trials. Give all nine rows equal weight.
    public static ReadOnlyDataFrame Reference { get; } =
    [
        ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
        ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
        ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits"),
    ];

    public static ReadOnlyDataFrame Queries { get; } =
    [
        ReadOnlySeries.Create(["B", "A"], name: "group"),
        ReadOnlySeries.Create([12d, 8], name: "age"),
    ];

    public static RegressionSpec Spec { get; } = Bind();

    private static RegressionSpec Bind()
    {
        // Center age at its mean (10) and allow a different age slope in each group.
        var age = Formula.Continuous<double>("age", Center.Mean);
        var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
        return Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(Reference);
    }
}

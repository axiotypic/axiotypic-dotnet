// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Independent binary comparisons of one class with all others.</summary>
public static class OneVsRest
{
    /// <summary>Returns one result per class in axis order. The predicted probabilities need not sum to one.</summary>
    public static FitResult<BinomialFit>[] Fit(CategoricalResponseSpec spec, CancellationToken cancellationToken = default) =>
        BinaryComparison.Partitions(spec, cumulative: false, cancellationToken);
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What a caller calls each optional input of a regression, so that an error can name it.</summary>
internal sealed record RegressionNames(string Offset, string Trials, string StandardDeviation, string AdditionalPredictor,
    string Varying)
{
    /// <summary>Gets the names of the optional arguments of <c>Observe</c> and <c>Outcome</c>.</summary>
    public static RegressionNames Arguments { get; } =
        new("offset", "trials", "standardDeviation", "additionalPredictor", "varying");

    /// <summary>Gets the names for a caller who passes an argument called <c>options</c>.</summary>
    public static RegressionNames Options { get; } = new("options.Offset", "options.Trials", "options.StandardDeviation",
        "options.AdditionalPredictor", "options.Varying");
}

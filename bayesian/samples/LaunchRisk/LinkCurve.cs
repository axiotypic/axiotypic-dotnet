// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>One link: a curve that turns a straight line in the temperature into the chance of trouble.</summary>
public sealed class LinkCurve
{
    private LinkCurve(string name, Func<ProfileProbabilityPrior, InducedPrior> prior, Func<Expr, Expr> chance) =>
        (Name, Prior, Chance) = (name, prior, chance);

    /// <summary>The log odds of trouble follow a line.</summary>
    public static LinkCurve Logit { get; } = new("logit", InducedPrior.Logit, Functions.Logistic);

    /// <summary>The normal quantile of the chance follows a line.</summary>
    public static LinkCurve Probit { get; } = new("probit", InducedPrior.Probit, Functions.Phi);

    /// <summary>The logarithm of minus the log chance of no trouble follows a line.</summary>
    public static LinkCurve Cloglog { get; } = new("cloglog", InducedPrior.Cloglog, Functions.InverseCloglog);

    public static IReadOnlyList<LinkCurve> All { get; } = [Logit, Probit, Cloglog];

    public string Name { get; }

    /// <summary>Turns priors for two chances into the prior for the line.</summary>
    public Func<ProfileProbabilityPrior, InducedPrior> Prior { get; }

    /// <summary>Turns the height of the line into a chance.</summary>
    public Func<Expr, Expr> Chance { get; }
}

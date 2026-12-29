// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The parts of a regression, which <c>Model.Observe</c> combines into one expression.</summary>
/// <remarks>
/// It leaves out the rows of the specification. A group effect still has its rows, and the expression has the same ones.
/// </remarks>
internal sealed class RegressionParts(RegressionSpec spec, CoefficientExpr coefficients, GroupEffect[] varying,
    Expr? standardDeviation, Expr? additionalPredictor)
{
    public DesignSchema Design { get; } = spec.Design.Schema;
    public string Response { get; } = spec.Response.Name;
    public Family Family { get; } = spec.Response.Family;
    public Link Link { get; } = spec.Link;

    /// <summary>Gets the name of the column with the number of trials, if the response has one.</summary>
    public string? Trials { get; } = (spec.Response as BinomialResponse)?.TrialsName;

    public OffsetKind Offset { get; } = spec.Offset switch
    {
        null => OffsetKind.None,
        { IsLogExposure: true } => OffsetKind.LogExposure,
        _ => OffsetKind.Fixed,
    };

    public string? OffsetName { get; } = spec.Offset?.Name;
    public CoefficientExpr Coefficients { get; } = coefficients;

    /// <summary>Gets one group effect for each varying block of the specification, in the same order.</summary>
    public IReadOnlyList<GroupEffect> Varying { get; } = varying;

    public Expr? StandardDeviation { get; } = standardDeviation;
    public Expr? AdditionalPredictor { get; } = additionalPredictor;
}

internal enum OffsetKind
{
    None,
    Fixed,
    LogExposure,
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The parts of a regression, which <c>Model.Observe</c> combines into one expression.</summary>
/// <remarks>
/// It leaves out the specification, which would keep a second copy of the training rows. The expression and the group effects
/// have the rows already.
/// </remarks>
internal sealed class RegressionParts(RegressionSpec spec, CoefficientExpr coefficients, GroupEffect[] varying,
    Expr? standardDeviation, Expr? additionalPredictor, LinearPredictorExpr predictor)
{
    public ModelSchema Schema { get; } = ModelSchema.From(spec);
    public string Response { get; } = spec.Response.Name;
    public Family Family { get; } = spec.Response.Family;
    public Link Link { get; } = spec.Link;

    /// <summary>Gets the name of the column with the number of trials, if the response has one.</summary>
    public string? Trials { get; } = (spec.Response as BinomialResponse)?.TrialsName;

    /// <summary>Gets the type of that column.</summary>
    public Type? TrialsType { get; } = (spec.Response as BinomialResponse)?.TrialsType;

    public OffsetKind Offset { get; } = spec.Offset switch
    {
        null => OffsetKind.None,
        { IsLogExposure: true } => OffsetKind.LogExposure,
        _ => OffsetKind.Fixed,
    };

    /// <summary>Gets the offset of each training row, with the name and type of its column.</summary>
    public Offset? TrainingOffset { get; } = spec.Offset;

    public CoefficientExpr Coefficients { get; } = coefficients;

    /// <summary>Gets one group effect for each varying block of the specification, in the same order.</summary>
    public IReadOnlyList<GroupEffect> Varying { get; } = varying;

    public Expr? StandardDeviation { get; } = standardDeviation;
    public Expr? AdditionalPredictor { get; } = additionalPredictor;
    public LinearPredictorExpr Predictor { get; } = predictor;
}

/// <summary>The linear predictor of each row, with the part that comes from the population coefficients.</summary>
/// <param name="Total">The sum of the population part, the group effects, the additional predictor and the offset.</param>
/// <param name="Population">The product of the design and the coefficients. It holds the design by column.</param>
internal sealed record LinearPredictorExpr(Expr Total, Expr Population);

internal enum OffsetKind
{
    None,
    Fixed,
    LogExposure,
}

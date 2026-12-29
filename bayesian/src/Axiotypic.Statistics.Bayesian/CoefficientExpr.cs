// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Symbolic coefficients tied to one design schema.</summary>
public sealed class CoefficientExpr
{
    internal CoefficientExpr(DesignSchema schema, Expr values) => (Schema, Values) = (schema, values);
    /// <summary>Gets the originating design schema.</summary>
    public DesignSchema Schema { get; }
    /// <summary>Gets the graph expression in schema column order.</summary>
    public Expr Values { get; }
}

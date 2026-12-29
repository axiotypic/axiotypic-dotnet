// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian;

namespace SchoolMethods;

/// <summary>The effect of each school, from docs/bayesian-csharp-api.md.</summary>
public sealed record VaryingEffect(Expr Scale, Expr ByGroup, Expr ByRow);

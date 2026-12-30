// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>One candidate in a <see cref="SubsetSearch"/>, including one whose evaluation failed.</summary>
public sealed class BinarySubset
{
    internal BinarySubset(ImmutableArray<Term> terms, FitStatus status, double? value = null,
        double? statistic = null, CoefficientVector? coefficients = null)
    {
        Terms = terms;
        ParameterCount = terms.Sum(term => term.ColumnIndices.Count);
        Status = status;
        Value = value;
        Statistic = statistic;
        Coefficients = coefficients;
    }

    /// <summary>Gets the terms from the original schema in column order.</summary>
    public ImmutableArray<Term> Terms { get; }

    /// <summary>Gets the number of columns, including forced columns.</summary>
    public int ParameterCount { get; }

    /// <summary>Gets the outcome of the fit or score calculation.</summary>
    public FitStatus Status { get; }

    /// <summary>Gets the ranking criterion, or null for an unsuccessful candidate.</summary>
    public double? Value { get; }

    /// <summary>Gets the refitted deviance, score statistic or weighted residual sum of squares, respectively.
    /// Null for an unsuccessful candidate.</summary>
    public double? Statistic { get; }

    /// <summary>Gets the refitted or one-step coefficients on the subset schema. Null for scores and failed candidates.</summary>
    public CoefficientVector? Coefficients { get; }
}

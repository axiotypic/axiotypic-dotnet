// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>What a layer draws. It holds the caller's values, and nothing worked out from them.</summary>
internal abstract record MarkData;

/// <summary>How a layer draws a pair of columns.</summary>
internal enum MarkKind
{
    Points,
    Line,
}

/// <summary>Two columns of equal length. The same row of each gives one position.</summary>
internal sealed record PairData<TX, TY>(MarkKind Kind, Column<TX> X, Column<TY> Y) : MarkData
    where TX : notnull
    where TY : notnull;

/// <summary>A straight line from an existing fit.</summary>
internal sealed record FittedLineData(LinearRegressionResult Fit, Domain Domain) : MarkData;

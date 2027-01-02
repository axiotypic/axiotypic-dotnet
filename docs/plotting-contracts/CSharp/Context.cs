// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;

namespace Examples;

/// <summary>The values that the design pages assume the reader already has.</summary>
internal abstract class Context
{
    protected static Stream fontStream => throw null!;

    protected static Stream output => throw null!;

    protected static Stream report => throw null!;

    protected static Stream svg => throw null!;

    protected static Stream png => throw null!;

    protected static byte[] destination => throw null!;

    protected static int stride => throw null!;

    protected static FontFace face => throw null!;

    protected static TextStyle style => throw null!;

    protected static string label => throw null!;

    protected static CancellationToken cancellationToken => throw null!;

    protected static Picture picture => throw null!;

    protected static Figure figure => throw null!;

    protected static PreparedFigure prepared => throw null!;

    protected static IReadOnlyDataFrame frame => throw null!;

    protected static int[] x => throw null!;

    protected static double[] y => throw null!;

    // The rest are for the table of typed input paths.
    protected static Series<long> times => throw null!;

    protected static Series<decimal> prices => throw null!;

    protected static double[] values => throw null!;

    protected static int start => throw null!;

    protected static int count => throw null!;

    protected static ImmutableArray<double> immutableValues => throw null!;

    protected static ReadOnlyTensorSpan<double> view => throw null!;

    protected static Source source => throw null!;

    protected static double?[] readings => throw null!;

    protected static string?[] groups => throw null!;

    protected static string[] stageNames => throw null!;

    protected static string[] stageOrder => throw null!;

    protected static bool[] present => throw null!;

    protected static DataPoint<double>[] points => throw null!;

    protected static Row[] rows => throw null!;

    protected sealed record Row(DateTimeOffset Time, decimal Value);
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Plot;

/// <summary>The factories that the real types do not have yet.</summary>
public static class FactoryStubs
{
    extension(Figure)
    {
        public static Figure FacetColumns<T>(Panel panel, Column<T> by, SharedScale shared)
            where T : notnull => throw null!;

        public static Figure Single(SurfacePanel panel) => throw null!;
    }

    extension(Plots)
    {
        public static SurfacePanel Surface(double[] x, double[] y, in ReadOnlyTensorSpan<double> values) => throw null!;

        public static SurfacePanel Surface(
            Func<double, double, double> function, Range<double> x, Range<double> y, int xCount, int yCount) => throw null!;
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The methods that the real types do not have yet.</summary>
public static class MethodStubs
{
    extension(Layer layer)
    {
        public Layer GroupBy<T>(Column<T> column)
            where T : notnull => throw null!;

        public Layer ColorBy<T>(Column<T> column)
            where T : notnull => throw null!;
    }

    extension(SurfacePanel panel)
    {
        public SurfacePanel WithFloorLines() => throw null!;

        public SurfacePanel WithFloorLines(double[] levels) => throw null!;
    }
}

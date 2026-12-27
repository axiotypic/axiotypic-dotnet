// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot
{
    /// <summary>The factories that the real types do not have yet.</summary>
    public static class FactoryStubs
    {
        extension(Figure)
        {
            public static Figure FacetColumns<T>(Panel panel, Column<T> by, SharedScale shared)
                where T : notnull => throw null!;
        }
    }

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
    }

    public enum SharedScale
    {
        None,
        X,
        Y,
        Both,
    }
}

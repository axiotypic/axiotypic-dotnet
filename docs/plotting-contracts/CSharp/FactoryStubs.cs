// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>The factories that the real types do not have yet.</summary>
public static class FactoryStubs
{
    extension(Figure)
    {
        public static Figure FacetColumns<T>(Panel panel, Column<T> by, SharedScale shared)
            where T : notnull => throw null!;
    }
}

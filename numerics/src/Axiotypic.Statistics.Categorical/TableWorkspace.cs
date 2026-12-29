// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

// Count payloads before Compile allocates even the active rows. Use the largest possible rank throughout.
// This deliberately adds buffers from successive phases. It is a budget for numeric storage, not process RSS.
internal static class TableWorkspace
{
    internal static long? Estimate(LogLinearSpec spec) =>
        Estimate(spec.Table.Counts.Length, spec.Sample.ActiveCells.Length, spec.CandidateColumnCount, spec.Table.Axes.Count);

    internal static long? Estimate(int cells, int rows, int columns, int axes)
    {
        long m = rows, c = columns, p = Math.Min(m, c);
        var places = Math.Min(m + 1, c);
        // DesignRank multiplies before halving its packed triangle length.
        if (m * c > Array.MaxLength || places * (places + 1) > int.MaxValue)
            return null;

        checked
        {
            // Candidate matrix, builder snapshots, encoding and QR columns. Allow separate storage
            // for the compact matrix, three CountSolver matrices, thin SVD work and copies of U.
            var matrices = 4 * m * c + 8 * m * p;
            // Alias projections, weights and indices, triangular factors and inverse, rotation,
            // temporary downdates, V, coefficient factors and covariance.
            var factors = 4 * c * p + 12 * p * p;
            // Row state, response, offsets, working vectors and diagnostics. Full cells also
            // bound the largest margin, stratum totals, cell map and restored predictions.
            var vectors = 32 * m + 12L * cells + 32 * c + 4L * axes;
            return sizeof(double) * (matrices + factors + vectors);
        }
    }
}

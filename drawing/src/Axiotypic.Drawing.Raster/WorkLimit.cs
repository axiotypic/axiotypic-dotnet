// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Bounds expansion even when a small picture recursively repeats other pictures.</summary>
internal sealed class WorkLimit(CancellationToken cancellationToken)
{
    private const int MaximumSteps = 16_000_000;
    private const int MaximumEdges = 2_000_000;
    private const long MaximumScanlineWork = 1_000_000_000;

    private int _steps;
    private int _edges;
    private long _samples;

    internal void Step()
    {
        if ((++_steps & 1023) == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (_steps > MaximumSteps)
        {
            throw new RasterizationException(
                RasterizationFailureReason.TooManySteps, MaximumSteps, "The picture needs too many drawing operations.");
        }
    }

    internal void Edge()
    {
        if (++_edges > MaximumEdges)
        {
            throw new RasterizationException(
                RasterizationFailureReason.TooManyEdges, MaximumEdges, "The picture needs more than two million edges.");
        }
    }

    internal void Scan(int count)
    {
        _samples += count;
        if (_samples > MaximumScanlineWork)
        {
            throw new RasterizationException(
                RasterizationFailureReason.TooMuchScanlineWork, MaximumScanlineWork, "The picture needs too many scanline operations.");
        }
    }
}

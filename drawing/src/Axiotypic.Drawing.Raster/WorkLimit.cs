// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Drawing.Raster;

/// <summary>Bounds expansion even when a small picture recursively repeats other pictures.</summary>
internal sealed class WorkLimit(CancellationToken cancellationToken)
{
    private int _steps;
    private int _edges;
    private long _samples;

    internal void Step()
    {
        if ((++_steps & 1023) == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        Flags.Steps = _steps; if (_steps > 16_000_000 && !Flags.NoLimit)
        {
            throw new InvalidOperationException("The picture needs too many drawing operations.");
        }
    }

    internal void Edge()
    {
        if (++_edges > 2_000_000 && !Flags.NoLimit)
        {
            throw new InvalidOperationException("The picture needs more than two million edges.");
        }
    }

    internal void Scan(int count)
    {
        _samples += count; Flags.Scans = _samples;
        if (_samples > 1_000_000_000 && !Flags.NoLimit)
        {
            throw new InvalidOperationException("The picture needs too many scanline operations.");
        }
    }
}

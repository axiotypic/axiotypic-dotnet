// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics;

namespace StudyDesigner.Core.Simulation;

/// <summary>How far the simulation of one size is. Any thread can read it while the simulation runs.</summary>
public sealed class SimulationProgress
{
    private ImmutableArray<StudySimulationProgress> _parts = [];

    /// <summary>The number of studies that have finished, with or without an answer.</summary>
    public int Finished
    {
        get
        {
            var finished = 0;
            foreach (var part in ImmutableInterlocked.InterlockedCompareExchange(ref _parts, default, default))
            {
                var (completed, failed, _) = part.Read();
                finished += completed + failed;
            }

            return finished;
        }
    }

    internal StudySimulationProgress AddPart()
    {
        var part = new StudySimulationProgress();
        ImmutableInterlocked.Update(ref _parts, static (parts, added) => parts.Add(added), part);
        return part;
    }
}

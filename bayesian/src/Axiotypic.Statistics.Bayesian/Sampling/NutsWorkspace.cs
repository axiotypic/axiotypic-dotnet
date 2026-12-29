// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

// One chain and one integrator. Retain only states requested by a trajectory.
internal sealed class NutsWorkspace
{
    private const int MaxStates = 16;
    private const int MaxBufferBytes = 16 * 1024 * 1024;
    private readonly LeapfrogState?[] _states;

    internal NutsWorkspace(LeapfrogIntegrator integrator, int maxDepth)
    {
        Integrator = integrator;
        _states = new LeapfrogState?[Capacity(integrator.CoordinateCount, maxDepth)];
    }

    internal LeapfrogIntegrator Integrator { get; }
    internal Stack<LeapfrogState> Available { get; } = new();

    internal static int Capacity(int coordinates, int maxDepth)
    {
        // Each pending level holds at most three points. Allow one more for the leaf being built.
        var slots = Math.Min(MaxStates, 3 * maxDepth + 1);
        // Both current and trial buffers hold a position, momentum and gradient.
        var bytesPerState = 6L * sizeof(double) * coordinates;
        return Math.Min(slots, (int)(MaxBufferBytes / bytesPerState));
    }

    // Issue each slot once per transition. Overflow states can still be recycled within the tree.
    internal LeapfrogState Get(int slot) => slot < _states.Length
        ? _states[slot] ??= new LeapfrogState(Integrator)
        : new LeapfrogState(Integrator);
}

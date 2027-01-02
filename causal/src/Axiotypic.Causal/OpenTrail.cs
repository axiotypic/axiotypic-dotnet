// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>An open trail witnessing a failure of d-separation.</summary>
public sealed class OpenTrail
{
    private readonly DagVariable?[] _towardGiven;

    internal OpenTrail(IReadOnlyList<DagVariable> variables, IReadOnlyList<DagVariable> colliders,
        DagVariable?[] towardGiven)
    {
        Variables = variables;
        Colliders = colliders;
        _towardGiven = towardGiven;
    }

    /// <summary>Gets the read-only sequence of variables from the first endpoint through the second.</summary>
    public IReadOnlyList<DagVariable> Variables { get; }

    /// <summary>Gets the internal variables where two arrowheads meet, in trail order.</summary>
    public IReadOnlyList<DagVariable> Colliders { get; }

    /// <summary>
    /// Returns a read-only directed route from the collider to the conditioned variable that opens it, including both.
    /// If the collider itself is conditioned on, the route holds only the collider.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="collider"/> is null.</exception>
    /// <exception cref="ArgumentException">The variable is not a collider on this trail.</exception>
    public IReadOnlyList<DagVariable> OpeningRoute(DagVariable collider)
    {
        ArgumentNullException.ThrowIfNull(collider);
        if (!Colliders.Contains(collider))
        {
            throw new ArgumentException("The variable is not a collider on this trail.", nameof(collider));
        }

        // Keep shared suffixes once until the caller asks for a particular route.
        List<DagVariable> route = [collider];
        while (_towardGiven[collider.Index] != collider)
        {
            collider = _towardGiven[collider.Index]!;
            route.Add(collider);
        }

        return [.. route];
    }
}

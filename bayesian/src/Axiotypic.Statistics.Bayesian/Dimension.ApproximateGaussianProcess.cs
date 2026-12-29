// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Dimension
{
    /// <summary>Gets the basis functions that the elements belong to, or null for any other dimension.</summary>
    /// <remarks>
    /// The independent normals and the coefficients of an approximate curve have such a dimension. Element j belongs to
    /// basis function j + 1, so frequencies rise from the lowest. The draws of a curve have no meaning without the center,
    /// half-width and count that this holds.
    /// </remarks>
    public HilbertSpaceBasis? Basis { get; private init; }

    /// <summary>Gets the kernel that an approximate curve stands for, or null for any other dimension.</summary>
    public GaussianProcessKernel? Kernel { get; private init; }

    // The normals have the same basis, and a curve calculated from them would lack the weights without any other sign.
    internal bool HoldsCoefficients { get; private init; }

    internal static Dimension ForBasis(HilbertSpaceBasis basis, bool holdsCoefficients) => new("frequency", basis.Count)
    {
        Basis = basis,
        Kernel = GaussianProcessKernel.SquaredExponential,
        HoldsCoefficients = holdsCoefficients,
    };
}

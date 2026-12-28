// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class VariableDraws
{
    /// <summary>Whether the variable came from another program, which does not say if it is a parameter or a calculation.</summary>
    /// <remarks><see cref="IsDeterministic"/> is then false. The file also has no dimension or design for it.</remarks>
    public bool IsImported { get; internal init; }

    /// <summary>Gets the basis functions of the curve that an imported variable describes, or null for any other variable.</summary>
    /// <remarks>
    /// The elements are in the order of the functions and have standard normal priors. The curve at x is the sum over the
    /// functions of element × weight × function at x. The weights come from
    /// <see cref="HilbertSpaceBasis.Weights(double, double, Span{double})"/> with the length scale and the variance, which is
    /// the square of NetMC's amplitude. They can differ for each draw. If one of them was a constant, the file does not hold
    /// it. An update keeps the basis for a variable that you retain.
    /// </remarks>
    public HilbertSpaceBasis? CurveBasis { get; internal init; }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Compares the derivatives that a function supplies for one of its inputs with finite differences.</summary>
/// <remarks>
/// A finite difference changes one value of the input by a small amount and divides the change in the result by it. The
/// values here belong to the comparison with the largest difference, relative to the difference that the check accepts.
/// </remarks>
public sealed class DerivativeComparison
{
    internal DerivativeComparison(string function, int input) => (Function, Input) = (function, input);

    /// <summary>Gets the name of the function.</summary>
    public string Function { get; }

    /// <summary>Gets the position of the input in the list that the function received. The first is at 0.</summary>
    public int Input { get; }

    /// <summary>
    /// Gets whether every derivative was compared at one position or more, none differed too much and
    /// <see cref="TermsAddUp"/> is true.
    /// </summary>
    public bool Passed { get; internal set; }

    internal bool Differs { get; set; }

    /// <summary>Gets whether the terms of several results add up.</summary>
    /// <remarks>
    /// The density can depend on several values of the result. The derivative of an input is then a sum with one term for
    /// each of them. This is false if the function gives another total for all of them together than for one at a time, for
    /// example because it sets the derivative twice instead of adding to it.
    /// </remarks>
    public bool TermsAddUp { get; internal set; } = true;

    /// <summary>Gets the number of positions at which every derivative was compared, or the fewest for any of them.</summary>
    /// <remarks>
    /// A position does not count if the function has no finite value near it, or if the finite differences are too
    /// inaccurate to decide.
    /// </remarks>
    public int Positions { get; internal set; }

    /// <summary>Gets the position in the input of the value that changed. The first is at 0.</summary>
    public int InputElement { get; internal set; }

    /// <summary>Gets the position in the result of the value whose derivative this is. The first is at 0.</summary>
    public int ResultElement { get; internal set; }

    /// <summary>Gets the value that changed, before the change, or NaN if there was no comparison.</summary>
    public double InputValue { get; internal set; } = double.NaN;

    /// <summary>Gets the derivative of the result from the function, or NaN if there was no comparison.</summary>
    public double Supplied { get; internal set; } = double.NaN;

    /// <summary>Gets the derivative of the result from finite differences, or NaN if there was no comparison.</summary>
    public double Estimated { get; internal set; } = double.NaN;

    /// <summary>Gets the size of the difference between the two derivatives.</summary>
    public double Difference => Math.Abs(Supplied - Estimated);

    /// <summary>Describes the comparison in the invariant culture.</summary>
    public override string ToString()
    {
        var subject = string.Create(CultureInfo.InvariantCulture, $"{PlanText.Escape(Function)}, input {Input}");
        if (double.IsNaN(Estimated))
        {
            return $"{subject}: no comparison was possible.";
        }

        var state = Passed ? "agrees" : Differs ? "differs" : !TermsAddUp ? "the terms of several results do not add up" :
            "not every derivative was compared";
        return string.Create(CultureInfo.InvariantCulture, $"{subject}: {state}. Largest difference {Difference:G3} at " +
            $"input[{InputElement}] = {InputValue:G6}, for result[{ResultElement}]: {Supplied:G6} supplied, " +
            $"{Estimated:G6} estimated.");
    }
}

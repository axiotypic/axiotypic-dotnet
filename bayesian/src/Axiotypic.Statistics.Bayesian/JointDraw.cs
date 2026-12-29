// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A joint draw across all retained variables in a draw set.</summary>
/// <remarks>
/// <para>
/// For example, if the intercept and slope of a line are uncertain, combine their
/// values from this same draw to predict a point on the line. Doing so across draws
/// retains the dependence between the two coefficients.
/// </para>
/// Use <see cref="DrawSet.GetDraw"/> to obtain a draw. The default value has no draw set.</remarks>
public readonly record struct JointDraw
{
    private readonly DrawSet? _posterior;

    internal JointDraw(DrawSet posterior, int chain, int draw) =>
        (_posterior, Chain, Draw) = (posterior, chain, draw);

    /// <summary>Gets the zero-based chain index.</summary>
    public int Chain { get; }
    /// <summary>Gets the zero-based draw index within the chain.</summary>
    public int Draw { get; }
    /// <summary>Gets the selected scalar or vector element at this draw.</summary>
    /// <exception cref="InvalidOperationException">The draw is uninitialized.</exception>
    /// <exception cref="KeyNotFoundException">The draw set has no variable with this name.</exception>
    /// <exception cref="IndexOutOfRangeException">The element index is outside the variable.</exception>
    public double this[string name, int element] => Row(name)[element];
    /// <summary>Gets a scalar value. For a vector supply an explicit element index.</summary>
    /// <exception cref="InvalidOperationException">The draw is uninitialized.</exception>
    /// <exception cref="KeyNotFoundException">The draw set has no variable with this name.</exception>
    /// <exception cref="ArgumentException">The variable has more than one element.</exception>
    public double this[string name]
    {
        get
        {
            var row = Row(name);
            return row.Length == 1 ? row[0]
                : throw new ArgumentException("Supply an element index for a vector variable.", nameof(name));
        }
    }

    private ReadOnlySpan<double> Row(string name)
    {
        if (_posterior is null)
        {
            throw new InvalidOperationException("The draw is uninitialized. Use GetDraw(chain, draw) on a draw set.");
        }

        return _posterior[name].Row(Chain, Draw);
    }
}

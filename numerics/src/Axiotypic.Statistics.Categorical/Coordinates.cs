// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The points of the rows or of the columns in a <see cref="CorrespondenceAnalysis"/> or a
/// <see cref="MultipleCorrespondenceAnalysis"/>, and how to read them.</summary>
/// <remarks>
/// <para>
/// Each member has one entry, or one matrix row, for each level of the table axis, in the order of the axis. In a
/// <see cref="MultipleCorrespondenceAnalysis"/>, the levels are the rows or the columns of its <see cref="CompleteIndicator"/>.
/// Each matrix column is a dimension, and the first has the largest inertia. An empty level has a mass and contributions of
/// zero, and everything else about it is undefined (NaN).
/// </para>
/// <para>
/// The sign of a dimension is arbitrary, but the rows and the columns share it. If two singular values are equal, their two
/// dimensions can also be turned together. Distances and sums over both dimensions do not change.
/// </para>
/// </remarks>
public sealed class Coordinates
{
    private readonly double[] _masses;
    private readonly double[] _squaredDistances;

    internal Coordinates(IndependenceResiduals.Side side, double total, int dimensions)
    {
        var levels = side.Totals.Length;
        _masses = new double[levels];
        _squaredDistances = Undefined(levels);
        var standard = Undefined(levels * dimensions);
        var principal = Undefined(levels * dimensions);
        var contributions = new double[levels * dimensions];
        var cosines = Undefined(levels * dimensions);
        for (var i = 0; i < side.Active.Length; i++)
        {
            var level = side.Active[i];
            _masses[level] = side.Totals[level] / total;
            _squaredDistances[level] = side.Squares[i] / side.Totals[level];
            for (var k = 0; k < dimensions; k++)
            {
                var entry = side.Vectors[i * dimensions + k];
                var index = level * dimensions + k;
                var product = side.Products[i * dimensions + k];
                standard[index] = entry / Math.Sqrt(_masses[level]);
                principal[index] = product / Math.Sqrt(side.Totals[level]);
                contributions[index] = entry * entry;
                // A level with the average profile has no residuals, so this is 0 / 0.
                cosines[index] = product * product / side.Squares[i];
            }
        }

        Standard = new ReadOnlyNumericMatrix<double>(standard, levels, dimensions);
        Principal = new ReadOnlyNumericMatrix<double>(principal, levels, dimensions);
        Contributions = new ReadOnlyNumericMatrix<double>(contributions, levels, dimensions);
        SquaredCosines = new ReadOnlyNumericMatrix<double>(cosines, levels, dimensions);

        static double[] Undefined(int length)
        {
            var values = new double[length];
            Array.Fill(values, double.NaN);
            return values;
        }
    }

    /// <summary>Gets the share of all counts in each level. The masses add up to 1.</summary>
    public ReadOnlySpan<double> Masses => _masses;

    /// <summary>Gets the squared distance of each level from the average profile, over all dimensions.</summary>
    /// <remarks>This includes the dimensions that the result leaves out. The mass of a level times this distance is the part of
    /// the total inertia that comes from the level.</remarks>
    public ReadOnlySpan<double> SquaredDistances => _squaredDistances;

    /// <summary>Gets the standard coordinates. In each dimension, their mean is 0 and their mean square is 1, with the masses
    /// as weights.</summary>
    /// <remarks>
    /// The principal coordinate of a row is the average of the standard coordinates of the columns, with the profile of the
    /// row as weights. The same holds with rows and columns exchanged.
    /// </remarks>
    public ReadOnlyNumericMatrix<double> Standard { get; }

    /// <summary>Gets the principal coordinates, the standard ones times the singular value of the dimension.</summary>
    /// <remarks>
    /// The ordinary distance between two of these points is the distance between the profiles of their levels. If
    /// <see cref="MapOptions.MaxDimensions"/> or <see cref="MapOptions.RankTolerance"/> leaves out a dimension with inertia,
    /// it is at most that.
    /// </remarks>
    public ReadOnlyNumericMatrix<double> Principal { get; }

    /// <summary>Gets the share of the inertia of each dimension that comes from each level. The shares of a dimension add up to
    /// 1.</summary>
    public ReadOnlyNumericMatrix<double> Contributions { get; }

    /// <summary>Gets the share of the squared distance of each level from the average that lies along each dimension.</summary>
    /// <remarks>
    /// The shares of a level add up to 1 over all dimensions with inertia. If the result leaves some out, a small sum warns
    /// that the map shows the level badly. A level with exactly the average profile has no direction, so its shares are
    /// undefined (NaN).
    /// </remarks>
    public ReadOnlyNumericMatrix<double> SquaredCosines { get; }
}

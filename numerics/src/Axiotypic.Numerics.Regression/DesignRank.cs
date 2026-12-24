// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>The number of independent columns in a design, and the columns that are combinations of others.</summary>
/// <remarks>
/// <para>
/// The columns are taken in design order, so an intercept comes first. Each one is rebuilt as closely as possible from
/// the columns already kept. It is a combination of them if the size of what is left is at most the tolerance times
/// the size of the column plus the sizes of the pieces that rebuild it. Size is the square root of the sum of squares,
/// and a piece is a kept column times its coefficient.
/// </para>
/// <para>
/// The rule does not depend on the units of a column. The calculation rounds by up to about 1e-15 of the same sizes, so
/// if what is left is within about 1% of the default limit, a change of units can change the answer. If two columns
/// repeat each other, the later one is reported.
/// This is a separate check from those of the fits: <see cref="RankDeficient"/> can disagree with it for a nearly
/// dependent design.
/// </para>
/// </remarks>
public sealed class DesignRank
{
    /// <summary>The tolerance of <see cref="Create"/> unless the caller chooses another.</summary>
    /// <remarks>It suits columns with about 15 correct digits.</remarks>
    public const double DefaultTolerance = 1e-13;

    private readonly ColumnCombinations _combinations;

    private DesignRank(DesignSchema schema, double tolerance, ColumnCombinations combinations)
    {
        (Schema, Tolerance, _combinations) = (schema, tolerance, combinations);
        var aliased = new DesignColumn[combinations.Aliased.Length];
        for (var i = 0; i < aliased.Length; i++)
        {
            aliased[i] = schema.Columns[combinations.Aliased[i]];
        }

        AliasedColumns = Array.AsReadOnly(aliased);
    }

    /// <summary>Gets the schema of the design.</summary>
    public DesignSchema Schema { get; }

    /// <summary>Gets the number of independent columns, which is never more than the number of rows.</summary>
    public int Rank => Schema.ColumnCount - AliasedColumns.Count;

    /// <summary>Gets the tolerance that decided the result.</summary>
    public double Tolerance { get; }

    /// <summary>Gets each column that is a combination of the columns before it, in design order.</summary>
    /// <remarks>It is empty if every column is independent. A column of zeros is always in it.</remarks>
    public IReadOnlyList<DesignColumn> AliasedColumns { get; }

    /// <summary>Counts the independent columns of a design and finds those that are combinations of others.</summary>
    /// <param name="design">A design without missing values. It can have more columns than rows.</param>
    /// <param name="tolerance">
    /// The largest share of a column and its pieces that can be left over in a combination. Raise it if the data were
    /// rounded to fewer digits. Lower it to tell apart columns that are very close together. Rounding alone can leave
    /// about 1e-15.
    /// </param>
    /// <exception cref="ArgumentException">The design has missing values.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is not between 0 and 1, exclusive.</exception>
    public static DesignRank Create(DesignMatrix design, double tolerance = DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (tolerance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance));
        }

        if (design.Missing.Count != 0)
        {
            throw new ArgumentException("The design has missing values.", nameof(design));
        }

        return new DesignRank(design.Schema, tolerance, AliasedColumnSearch.Find(design.AsTensorSpan(), tolerance));
    }

    /// <summary>Says for each row of a contrast whether the data can estimate it.</summary>
    /// <param name="contrast">A contrast from the schema of the design.</param>
    /// <returns>One answer for each row, in the order of the contrast.</returns>
    /// <remarks>
    /// <para>
    /// If a column is a combination of others, many sets of coefficients fit the data equally well. A contrast is
    /// estimable if they all give it the same value. With an intercept and a column for every group, the difference
    /// between two groups is estimable and the coefficient of one group is not. If every column is independent, every
    /// contrast is estimable.
    /// </para>
    /// <para>
    /// The rule compares the contrast's entry for each aliased column with the value that the kept columns imply: the
    /// sum of each kept column's entry times its coefficient in the combination. The two can differ by the tolerance
    /// times (a + b × c). Here a is the sum of the absolute values of that entry and of the terms of the sum, b is the
    /// size of the column plus the sizes of its pieces, and c is the standard error of the contrast on the kept
    /// columns if the residuals have a standard deviation of 1.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The contrast belongs to a different schema.</exception>
    public bool[] AreEstimable(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        if (contrast.Schema != Schema)
        {
            throw new ArgumentException("Use a contrast from the schema of the design.", nameof(contrast));
        }

        var result = new bool[contrast.RowCount];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = _combinations.IsEstimable(contrast.RowSpan(i), Tolerance);
        }

        return result;
    }
}

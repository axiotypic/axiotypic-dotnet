// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Multiple correspondence analysis, a map of the categories of several factors and of the rows that have
/// them.</summary>
/// <remarks>
/// <para>
/// This is <see cref="CorrespondenceAnalysis"/> of the matrix of zeros and ones in a <see cref="CompleteIndicator"/>, with
/// each row multiplied by its frequency. Two categories are close if mostly the same observations have them. Two rows are close
/// if they have the same categories, and a difference counts for more if few observations have one of the two categories.
/// </para>
/// <para>
/// With J categories of Q factors, the total inertia is (J − Q)/Q, whatever the data. It therefore says nothing about how
/// strongly the factors are related. If no two factors were related, each dimension would have an inertia of 1/Q.
/// </para>
/// <para>
/// The category points and the inertias depend only on the two-way tables of the factors, which are in
/// <see cref="CompleteIndicator.CrossProducts"/>. Two sets of data with the same two-way tables have the same category points,
/// even if their full tables differ. A model such as <see cref="LogLinear"/> can show a relation between three factors.
/// </para>
/// <para>
/// See <see href="https://doi.org/10.1201/9781315369983">Greenacre (2017)</see>, and
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>, section 15.4.
/// </para>
/// </remarks>
public sealed class MultipleCorrespondenceAnalysis
{
    private readonly double[] _singularValues;

    private MultipleCorrespondenceAnalysis(CompleteIndicator indicator, MapOptions options, IndependenceResiduals source,
        long total, int categories)
    {
        Indicator = indicator;
        Options = options;
        Rank = source.Rank;
        TotalInertia = (double)(categories - indicator.Axes.Count) / indicator.Axes.Count;
        _singularValues = new double[source.SingularValues.Length];
        TensorPrimitives.Divide(source.SingularValues, Math.Sqrt(total), _singularValues);
        RetainedInertia = TensorPrimitives.SumOfSquares<double>(_singularValues.AsSpan(0, source.Dimensions));
        Rows = new Coordinates(source.Rows, total, source.Dimensions);
        Categories = new Coordinates(source.Columns, total, source.Dimensions);
    }

    /// <summary>Analyzes two or more factors.</summary>
    /// <param name="indicator">The data. <see cref="CompleteIndicator.Merge"/> makes the work smaller if rows repeat.</param>
    /// <param name="options">The number of dimensions, the rank tolerance and what to do with a level that no observation has. If
    /// it is null, the result keeps every dimension, and such a level is refused.</param>
    /// <param name="cancellationToken">A token that can stop the work before and after the decomposition, but not during it.</param>
    /// <exception cref="ArgumentException">
    /// There is only one factor. Or no observation has some level, and the options do not say to leave it out. Or the map needs
    /// more memory than <see cref="MapOptions.MaxWorkspaceBytes"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its range.</exception>
    /// <exception cref="InvalidOperationException">The decomposition did not converge.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    /// <exception cref="OverflowException">The number of observations times the number of factors does not fit in
    /// Int64.</exception>
    public static MultipleCorrespondenceAnalysis Fit(CompleteIndicator indicator, MapOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(indicator);
        options ??= new MapOptions();
        options.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        var factors = indicator.Axes.Count;
        if (factors < 2)
            throw new ArgumentException("A map needs at least two factors.", nameof(indicator));

        var total = checked(indicator.Total * factors);
        var active = new List<int>(indicator.ColumnCount);
        var blocks = new int[factors];
        for (var column = 0; column < indicator.ColumnCount; column++)
        {
            var axis = indicator.AxisByColumn[column];
            if (column == 0 || axis != indicator.AxisByColumn[column - 1])
                blocks[axis] = active.Count;
            if (indicator.ColumnTotals[column] > 0)
                active.Add(column);
            else if (!options.OmitEmptyLevels)
            {
                throw new ArgumentException($"No observation has level {indicator.LevelByColumn[column]} of axis {axis}. Set " +
                    $"{nameof(MapOptions.OmitEmptyLevels)} to leave it out.", nameof(indicator));
            }
        }

        // Every row has one entry for each factor, so its total is the frequency times the number of factors.
        var rowTotals = Array.ConvertAll(indicator.Frequencies.ToArray(), frequency => frequency * factors);
        var source = IndependenceResiduals.Create(
            (row, column) => indicator.Columns(row)[indicator.AxisByColumn[column]] == column ? indicator.Frequencies[row] : 0,
            total, rowTotals, [.. Enumerable.Range(0, indicator.RowCount)], indicator.ColumnTotals.ToArray(), [.. active], blocks,
            options, nameof(indicator), cancellationToken);
        return new MultipleCorrespondenceAnalysis(indicator, options, source, total, active.Count);
    }

    /// <summary>Gets the data, which give the meaning of each point.</summary>
    public CompleteIndicator Indicator { get; }

    /// <summary>Gets the requested controls.</summary>
    public MapOptions Options { get; }

    /// <summary>Gets the singular values in descending order, including those of dimensions that the result leaves out.</summary>
    /// <remarks>
    /// The square of each is the inertia of its dimension. None is above 1. Their number is J − Q for J categories with
    /// observations of Q factors, or one fewer than the number of rows if that is smaller. Those after the first
    /// <see cref="Rank"/> count as zero.
    /// </remarks>
    public ReadOnlySpan<double> SingularValues => _singularValues;

    /// <summary>Gets the number of singular values above the largest one times <see cref="MapOptions.RankTolerance"/>.</summary>
    public int Rank { get; }

    /// <summary>Gets (J − Q)/Q for J categories with observations of Q factors, which is the sum of the inertias of all
    /// dimensions.</summary>
    public double TotalInertia { get; }

    /// <summary>Gets the part of <see cref="TotalInertia"/> on the dimensions that the result keeps.</summary>
    /// <remarks>The share of the first dimensions is often small, even for factors that are closely related.</remarks>
    public double RetainedInertia { get; }

    /// <summary>Gets the points of the rows of <see cref="Indicator"/>.</summary>
    /// <remarks>
    /// The principal coordinate of a row is the average of the standard coordinates of its categories.
    /// <see cref="CompleteIndicator.RowByInput"/> finds the row of an observation.
    /// </remarks>
    public Coordinates Rows { get; }

    /// <summary>Gets the points of the columns of <see cref="Indicator"/>, which are the categories.</summary>
    /// <remarks>
    /// The principal coordinate of a category is the average of the standard coordinates of the observations that have it. The
    /// squared distance of a category from the average is N/n − 1, if n of the N observations have it. So a rare category is
    /// always far from the average.
    /// </remarks>
    public Coordinates Categories { get; }
}

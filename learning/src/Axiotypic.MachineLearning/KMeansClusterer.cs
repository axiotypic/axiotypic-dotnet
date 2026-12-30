// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Divides rows into clusters around centers, so that the squared distances to the centers are small.</summary>
/// <remarks>
/// <para>An iteration assigns every row to its closest center. If several centers are equally close, the one with the
/// lowest number wins. Each center then moves to the mean of its rows, and the next iteration begins. The sum of squared
/// distances does not grow from one iteration to the next, apart from rounding. It can stop at a sum that other centers
/// would improve, which is why <see cref="Starts"/> matters.</para>
/// <para>A start ends when no row changes its cluster, or when the sum falls by no more than <see cref="Tolerance"/>
/// allows. The fit compares the starts that end within <see cref="MaxIterations"/> and keeps the smallest sum. If two are
/// equal, it keeps the earlier one.</para>
/// <para>A center can lose all its rows. It then moves to the training row that is farthest from its own center, or to
/// the first of them if several are equally far. Rows that are now closer to it join its cluster, and so do rows that are
/// as close if its number is lower. A fitted model therefore has at least one training row in every cluster.</para>
/// <para>The memory for distances does not grow with the number of rows or clusters. Each worker holds at most 65,536 at
/// a time (512 KiB). A fit also keeps the closest center of each row and its distance.</para>
/// </remarks>
public sealed class KMeansClusterer
{
    private readonly double[]? _initialCenters;
    private readonly int _columns;

    internal KMeansClusterer(int clusters, int starts, double tolerance, int maxIterations)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clusters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(starts);
        if (!(tolerance >= 0 && tolerance < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance,
                "The tolerance must be at least 0 and less than 1.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxIterations);
        ClusterCount = clusters;
        Starts = starts;
        Tolerance = tolerance;
        MaxIterations = maxIterations;
    }

    internal KMeansClusterer(Tensor<double> initialCenters, double tolerance, int maxIterations)
        : this(Check(initialCenters), 1, tolerance, maxIterations)
    {
        _initialCenters = new double[initialCenters.FlattenedLength];
        _columns = (int)initialCenters.Lengths[1];
        initialCenters.FlattenTo(_initialCenters);
    }

    // The columns of the initial centers, or null if the fit chooses them from the rows.
    internal int? InitialColumns => _initialCenters is null ? null : _columns;

    /// <summary>Number of clusters.</summary>
    public int ClusterCount { get; }

    /// <summary>Number of times that a fit starts from other first centers. It is 1 if the plan has its own centers.</summary>
    public int Starts { get; }

    /// <summary>Largest share of the sum of squared distances that the last iteration of a start can remove.</summary>
    public double Tolerance { get; }

    /// <summary>Largest number of iterations for one start.</summary>
    public int MaxIterations { get; }

    /// <summary>Finds the centers of the clusters in the training rows.</summary>
    /// <remarks>The seed in the options decides the first centers. The number of workers does not change the result. The
    /// fit reads the features in place if their rows are adjacent in memory, and copies them otherwise.</remarks>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the fit between blocks of rows.</param>
    /// <returns>The centers, which can assign new rows to clusters.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, a value is not finite, there are fewer
    /// different rows than clusters, or the columns do not match the initial centers.</exception>
    /// <exception cref="InvalidOperationException">No start ended within the largest number of iterations.</exception>
    /// <exception cref="OverflowException">The sum of squared distances is outside the finite double range. Or a cluster
    /// still needs a row for its center, but the other rows differ from their centers by so little that every squared
    /// distance is zero.</exception>
    public KMeansModel Fit(Tensor<double> features, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        var view = features.AsReadOnlyTensorSpan();
        CheckFeatures(view);
        return FitChecked(DenseData.TryGetValues(view, out _) ? features : Copy(view), run, cancellationToken);
    }

    /// <summary>Finds the centers of the clusters in a borrowed, possibly strided matrix.</summary>
    /// <remarks>The fit copies the features, because its workers cannot share a borrowed span. To avoid the copy, pass a
    /// tensor to <see cref="Fit"/>.</remarks>
    /// <inheritdoc cref="Fit"/>
    public KMeansModel FitSpan(in ReadOnlyTensorSpan<double> features, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        CheckFeatures(features);
        return FitChecked(Copy(features), run, cancellationToken);
    }

    /// <summary>Copies numeric features to double precision with checked conversion, and fits them. Values can
    /// round.</summary>
    /// <typeparam name="T">Numeric type of the feature values.</typeparam>
    /// <inheritdoc cref="Fit"/>
    public KMeansModel FitNumeric<T>(Tensor<T> features, FitOptions? options = null,
        CancellationToken cancellationToken = default) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        var (rows, columns) = CheckShape(features.Lengths);
        var values = NumericInput.Features(features.AsReadOnlyTensorSpan(), rows, columns, acceptsMissingFeatures: false,
            cancellationToken);
        return FitChecked(Tensor.Create(values, [rows, columns]), run, cancellationToken);
    }

    private KMeansModel FitChecked(Tensor<double> features, FitOptions options, CancellationToken cancellationToken)
    {
        var model = KMeansSolver.Fit(features, this, _initialCenters, options, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return model;
    }

    private void CheckFeatures(in ReadOnlyTensorSpan<double> features)
    {
        _ = CheckShape(features.Lengths);
        DenseData.CheckFeatures(features);
    }

    private (int Rows, int Columns) CheckShape(ReadOnlySpan<nint> features)
    {
        var shape = DenseData.TrainingShape(features);
        if (_initialCenters is not null && shape.Columns != _columns)
        {
            throw new ArgumentException($"Expected {_columns} features per row, as in the initial centers.", nameof(features));
        }

        return shape.Rows >= ClusterCount ? shape : throw new ArgumentException(
            $"{ClusterCount} clusters need at least as many rows. There are {shape.Rows}.", nameof(features));
    }

    private static Tensor<double> Copy(in ReadOnlyTensorSpan<double> features)
    {
        var values = new double[checked((int)features.FlattenedLength)];
        features.FlattenTo(values);
        return Tensor.Create(values, features.Lengths);
    }

    private static int Check(Tensor<double> initialCenters)
    {
        if (initialCenters.Rank != 2 || initialCenters.FlattenedLength == 0)
        {
            throw new ArgumentException("Expected a matrix with at least one center and one feature.", nameof(initialCenters));
        }

        for (var center = 0; center < initialCenters.Lengths[0]; center++)
        {
            for (var column = 0; column < initialCenters.Lengths[1]; column++)
            {
                if (!double.IsFinite(initialCenters[center, column]))
                {
                    throw new ArgumentException($"Center {center}, column {column} must be finite.", nameof(initialCenters));
                }
            }
        }

        return checked((int)initialCenters.Lengths[0]);
    }
}

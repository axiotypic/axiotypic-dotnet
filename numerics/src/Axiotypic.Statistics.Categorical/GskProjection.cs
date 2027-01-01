// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Separates exact constraints on functions of counts from the directions that vary.</summary>
internal static class GskProjection
{
    private const double Tolerance = 1e-12;

    // The fitted coefficient of a scaled column is Scale times the original coefficient, less Center.
    internal readonly record struct Column(double Scale, double Center);

    internal static FitResult<GskFit> Fit(TableEstimate functions, DesignMatrix design)
    {
        var rank = DesignRank.Find(design);
        if (rank.Rank == 0)
            return new RankDeficient();

        var n = design.RowCount;
        var errors = new double[n];
        var spectrum = Decompose(functions.Covariance, errors, nameof(functions));
        var eigenvalues = spectrum.Eigenvalues;
        var fixedCount = 0;
        while (fixedCount < n && eigenvalues[fixedCount] <= Tolerance * eigenvalues[^1])
            fixedCount++;

        var retained = n - fixedCount;
        var response = functions.Values.ToArray();
        var columns = new double[rank.Rank][];
        var units = new Column[rank.Rank];
        for (var j = 0; j < rank.Rank; j++)
        {
            columns[j] = new double[n];
            for (var i = 0; i < n; i++)
                columns[j][i] = design[i, rank.IndependentColumns[j].Index];
            units[j] = fixedCount == 0 ? new Column(1, 0) : Standardize(columns[j], response);
        }

        var ids = Enumerable.Range(0, retained).ToArray();
        TableRestriction? restriction = null;
        ObservationCovariance covariance;
        if (fixedCount == 0)
        {
            covariance = new ObservationCovariance(ids, functions.Covariance);
        }
        else
        {
            // For V = D U Λ Uᵀ D, Uᵀ D⁻¹ takes the covariance to Λ. A zero eigenvalue fixes that
            // component of the response exactly. Dropping the component alone would lose its equation.
            var vectors = spectrum.GetEigenvectors();
            response = Project(response, vectors, errors, fixedCount);
            for (var j = 0; j < columns.Length; j++)
                columns[j] = Project(columns[j], vectors, errors, fixedCount);

            restriction = Constraints(columns, response, fixedCount, nameof(design));
            var free = rank.Rank - (restriction?.Count ?? 0);
            var reduced = new double[free][];
            for (var j = 0; j < free; j++)
                reduced[j] = new double[retained];

            var row = new double[rank.Rank];
            var weights = new double[free];
            var diagonal = new double[checked(retained * retained)];
            for (var i = 0; i < retained; i++)
            {
                var index = fixedCount + i;
                diagonal[i * retained + i] = eigenvalues[index];
                for (var j = 0; j < row.Length; j++)
                    row[j] = columns[j][index];
                if (restriction is null)
                    row.CopyTo(weights.AsSpan());
                else
                    response[index] -= restriction.Reduce(row, weights);
                for (var j = 0; j < free; j++)
                    reduced[j][i] = weights[j];
            }

            columns = reduced;
            response = response[fixedCount..];
            covariance = new ObservationCovariance(ids, new ReadOnlyTensorSpan<double>(diagonal, [retained, retained]));
            if (free == 0)
            {
                // The equations determine every mean. Only the goodness of fit remains to be measured.
                var squares = 0.0;
                for (var i = 0; i < retained; i++)
                {
                    var residual = response[i] / Math.Sqrt(eigenvalues[fixedCount + i]);
                    squares += residual * residual;
                }

                return new GskFit(functions, design, rank, units, restriction, null, retained, squares);
            }
        }

        var builder = new DesignMatrixBuilder(retained);
        for (var j = 0; j < columns.Length; j++)
            builder.Continuous($"x{j}", columns[j]);
        var spec = new RegressionSpec(builder.Build(), Response.Gaussian(response), Link.Identity);
        var result = GeneralizedLeastSquares.Fit(spec, ids, covariance, CovarianceScale.Known);
        return result.Value switch
        {
            GlsFit fit => new GskFit(functions, design, rank, units, restriction, fit, retained, fit.SumOfSquares),
            RankDeficient => new RankDeficient(),
            NotConverged failure => failure,
            _ => throw new InvalidOperationException("Expected complete projected functions."),
        };
    }

    // Work in units of each function's own standard error so that changing a unit cannot change the retained rank.
    internal static SymmetricEigenDecomposition Decompose(ReadOnlyTensorSpan<double> covariance, double[] errors, string parameter)
    {
        var n = errors.Length;
        var correlations = new double[checked(n * n)];
        for (var i = 0; i < n; i++)
        {
            errors[i] = Math.Sqrt(covariance[i, i]);
            if (!(errors[i] > 0) || !double.IsFinite(errors[i]))
                throw new ArgumentException($"Function {i} needs a finite positive variance.", parameter);
            correlations[i * n + i] = 1;
            for (var j = 0; j < i; j++)
            {
                var entry = covariance[i, j] / errors[i] / errors[j];
                if (!(Math.Abs(entry) <= 1 + Tolerance))
                    throw new ArgumentException("The covariance is indefinite.", parameter);
                correlations[i * n + j] = correlations[j * n + i] = entry;
            }
        }

        var spectrum = SymmetricEigenDecomposition.Create(new ReadOnlyTensorSpan<double>(correlations, [n, n]));
        if (spectrum.Eigenvalues[0] < -Tolerance * spectrum.Eigenvalues[^1])
            throw new ArgumentException("The covariance is indefinite.", parameter);
        return spectrum;
    }

    // The restriction compares weights on different coefficients. Give each independent column a
    // largest magnitude of one before taking those comparisons. A constant column can also absorb
    // a common shift, so that small differences survive projection onto the varying directions.
    private static Column Standardize(double[] column, double[] response)
    {
        var scale = TensorPrimitives.MaxMagnitude<double>(column);
        PinnedPrimitives.Divide(column, scale, column);
        if (column.AsSpan().ContainsAnyExcept(1.0))
            return new Column(scale, 0);

        var center = Math.Clamp(0.0, TensorPrimitives.Min<double>(response), TensorPrimitives.Max<double>(response));
        PinnedPrimitives.Subtract(response, center, response);
        return new Column(scale, center);
    }

    private static double[] Project(double[] values, NumericMatrix<double> vectors, double[] errors, int fixedCount)
    {
        var standardized = new DoubleDouble[values.Length];
        var size = 0.0;
        for (var i = 0; i < values.Length; i++)
        {
            standardized[i] = (DoubleDouble)values[i] / errors[i];
            size = double.Hypot(size, standardized[i].High);
        }

        var result = new double[values.Length];
        for (var j = 0; j < result.Length; j++)
        {
            DoubleDouble sum = 0;
            for (var i = 0; i < values.Length; i++)
                sum += standardized[i] * vectors[i, j];

            if (!double.IsFinite(size) || !double.IsFinite(sum.High))
                throw new OverflowException("A projected function or design column overflowed.");
            // A tiny entry of a null eigenvector can be the only term in a dot product. Test the
            // whole column before normalizing a fixed equation. A varying direction measures residuals.
            result[j] = j < fixedCount && Math.Abs(sum.High) <= Tolerance * size ? 0 : sum.High;
        }

        return result;
    }

    private static TableRestriction? Constraints(double[][] columns, double[] response, int count, string parameter)
    {
        var rows = new List<double>();
        var targets = new List<double>();
        for (var i = 0; i < count; i++)
        {
            if (columns.All(column => column[i] == 0))
            {
                if (response[i] != 0)
                    throw new ArgumentException("The design cannot reproduce a fixed combination of functions.", parameter);
                continue;
            }

            foreach (var column in columns)
                rows.Add(column[i]);
            targets.Add(response[i]);
        }

        return targets.Count == 0 ? null
            : TableRestriction.Create(columns.Length, [.. rows], [.. targets], parameter);
    }
}

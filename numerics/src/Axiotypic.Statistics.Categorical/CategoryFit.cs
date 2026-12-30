// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The largest joint likelihood of the classes, with the coefficients that give it.</summary>
public sealed class CategoryFit
{
    private readonly int[] _rows;
    private readonly double[] _coefficients;
    private readonly double[] _probabilities;
    private readonly double[] _fitted;

    internal CategoryFit(CategoricalResponseSpec spec, CategoryFitOptions options, TableCoding coding, long bytes, int[] rows,
        MultinomialSolver solver)
    {
        (Spec, Options, Coding, EstimatedWorkspaceBytes, _rows) = (spec, options, coding, bytes, rows);
        _coefficients = solver.Coefficients;
        Iterations = solver.Iterations;
        Deviance = solver.Deviance;
        var classes = spec.Classes.LevelCount;
        ParameterCount = spec.Design.ColumnCount * (classes - 1);
        DegreesOfFreedom = (rows.Length * (classes - 1)) - ParameterCount;
        _probabilities = new double[spec.Response.Counts.Length];
        _fitted = new double[_probabilities.Length];
        Array.Fill(_probabilities, double.NaN);

        for (var i = 0; i < rows.Length; i++)
        {
            var trials = spec.Response.Trials[rows[i]];
            for (var k = 0; k < classes; k++)
            {
                var cell = (rows[i] * classes) + k;
                _probabilities[cell] = solver.Probabilities[(i * classes) + k];
                _fitted[cell] = trials * _probabilities[cell];
                var score = solver.Scores[(i * classes) + k];
                // A fitted count of zero with no observation has no residual.
                Pearson += score == 0 ? 0 : score * score / _fitted[cell];
            }
        }

        LogLikelihood = SaturatedLogLikelihood(spec.Response) - (Deviance / 2);
        MaximumScaledScoreError = ScoreError(spec, rows, solver.Scores, _fitted);
    }

    /// <summary>Gets the counts, the class labels and the predictors.</summary>
    public CategoricalResponseSpec Spec { get; }

    /// <summary>Gets the requested controls.</summary>
    public CategoryFitOptions Options { get; }

    /// <summary>Gets how the coefficients compare the classes.</summary>
    public TableCoding Coding { get; }

    /// <summary>Gets the estimated simultaneous buffer size used for admission, in bytes.</summary>
    public long EstimatedWorkspaceBytes { get; }

    /// <summary>Gets the number of iterations.</summary>
    public int Iterations { get; }

    /// <summary>Gets the number of design columns times one less than the number of classes.</summary>
    public int ParameterCount { get; }

    /// <summary>Gets the residual degrees of freedom. Each profile with trials gives one less than the number of classes.</summary>
    public int DegreesOfFreedom { get; }

    /// <summary>Gets the residual deviance, relative to a separate probability for each class in each profile.</summary>
    public double Deviance { get; }

    /// <summary>Gets the sum over the cells of the squared difference between the counts, divided by the fitted count.</summary>
    /// <remarks>It is infinite if someone chose a class whose probability is too small for a double.</remarks>
    public double Pearson { get; }

    /// <summary>Gets the log likelihood, including the multinomial coefficient of each profile.</summary>
    public double LogLikelihood { get; }

    /// <summary>Gets the largest error of the score equations.</summary>
    /// <remarks>
    /// The estimates make the sum of each design column times the observed less the fitted counts of a class zero. This is the
    /// largest such sum, divided by the larger of one and the sum of the sizes of the terms with either count. It first divides
    /// each column by a power of two near its largest entry.
    /// </remarks>
    public double MaximumScaledScoreError { get; }

    /// <summary>Gets the fitted probabilities, by profile and then by class.</summary>
    /// <remarks>They are undefined (NaN) for a profile with no trials.</remarks>
    public ReadOnlySpan<double> Probabilities => _probabilities;

    /// <summary>Gets the fitted counts in the same order, zero for a profile with no trials.</summary>
    public ReadOnlySpan<double> FittedCounts => _fitted;

    /// <summary>Gets the coefficients of one class, in the column order of the design.</summary>
    /// <remarks>
    /// With a reference class they give the log odds of this class against the reference, whose own coefficients are zero. With
    /// sum coding the coefficients of all classes add up to zero for each column. In both codings, subtract the
    /// coefficients of two classes to compare them.
    /// </remarks>
    /// <param name="key">The key of the class.</param>
    /// <exception cref="ArgumentException">The classes have another key type or no such key.</exception>
    public CoefficientVector GetCoefficients<T>(T key) where T : notnull, IEquatable<T>
    {
        var position = Spec.Classes.Levels<T>().IndexOf(key);
        if (position < 0)
            throw new ArgumentException("The key is not one of the classes.", nameof(key));

        var width = Spec.Design.ColumnCount;
        var values = _coefficients.AsSpan(position * width, width).ToArray();
        if (Coding.ReferenceIndex is { } reference)
            TensorPrimitives.Subtract(values, _coefficients.AsSpan(reference * width, width), values);
        return Spec.Design.Schema.BindCoefficients(values);
    }

    /// <summary>Gets the information about the coefficients of two classes, by design column.</summary>
    /// <remarks>
    /// This is the negative second derivative of the log likelihood. It treats the coefficients of every class as free, so all
    /// the blocks together are singular. Leave out the blocks of the reference to get the information of its coding.
    /// </remarks>
    internal double[] GetInformation(int first, int second)
    {
        var (classes, width) = (Spec.Classes.LevelCount, Spec.Design.ColumnCount);
        var result = new double[width * width];
        foreach (var row in _rows)
        {
            var probabilities = _probabilities.AsSpan(row * classes, classes);
            var others = 0.0;
            for (var k = 0; k < classes; k++)
                others += k == first ? 0 : probabilities[k];
            var weight = _fitted[(row * classes) + first] * (first == second ? others : -probabilities[second]);
            var values = Spec.Design.RowSpan(row);
            for (var j = 0; j < width; j++)
            {
                var target = result.AsSpan(j * width, width);
                TensorPrimitives.MultiplyAdd(values, weight * values[j], target, target);
            }
        }

        return result;
    }

    // The multinomial log probability at the observed proportions. Each term is y log(y) - y - log(y!), and the counts of a
    // profile add up to its trials.
    private static double SaturatedLogLikelihood(MultinomialResponse response)
    {
        var counts = Response.Poisson<int>(response.Counts);
        var trials = Response.Poisson<int>(response.Trials);
        var sum = 0.0;
        for (var i = 0; i < counts.Count; i++)
            sum += counts.SaturatedLogLikelihood(i);
        for (var i = 0; i < trials.Count; i++)
            sum -= trials.SaturatedLogLikelihood(i);
        return sum;
    }

    // The scores are in the order of the rows, and the fitted counts in that of the response.
    internal static double ScoreError(CategoricalResponseSpec spec, int[] rows, ReadOnlySpan<double> scores,
        ReadOnlySpan<double> fitted)
    {
        var (classes, width) = (spec.Classes.LevelCount, spec.Design.ColumnCount);
        var largest = 0.0;
        for (var j = 0; j < width; j++)
        {
            var scale = 0.0;
            foreach (var row in rows)
                scale = Math.Max(scale, Math.Abs(spec.Design[row, j]));
            scale = Math.ScaleB(1, Math.ILogB(scale));
            for (var k = 0; k < classes; k++)
            {
                double sum = 0, size = 0;
                for (var i = 0; i < rows.Length; i++)
                {
                    var value = spec.Design[rows[i], j] / scale;
                    sum += value * scores[(i * classes) + k];
                    var cell = (rows[i] * classes) + k;
                    size += Math.Abs(value) * (spec.Response.Counts[cell] + fitted[cell]);
                }

                largest = Math.Max(largest, Math.Abs(sum) / Math.Max(1, size));
            }
        }

        return largest;
    }
}

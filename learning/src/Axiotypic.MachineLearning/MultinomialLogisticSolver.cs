// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

// Minimizes F(b, W) = Σᵢ [log Σₖ exp(sᵢₖ) − sᵢ,yᵢ] + (λ/2) Σₖ ‖wₖ‖², where sᵢₖ = bₖ + xᵢ·wₖ is the score of class k for
// row i, and yᵢ is the class of that row.
//
// Adding a constant to every score of a row changes no probability. The penalty settles this for the slopes: at the
// minimum, those of each feature add up to zero. Nothing settles it for the intercepts, so they are made to add up to zero.
//
// L-BFGS searches for the slopes only. Every evaluation first finds the best intercepts for its slopes, by Newton's method.
// If the features separate a rare class well, its intercept hardly changes the loss. A search for the slopes and the
// intercepts together took more iterations on such problems.
//
// As in LogisticSolver, the solver works with the scaled columns zᵢⱼ of LogisticDesign. The slopes vₖⱼ for those come from
// free parameters: multiply each by its element of _ratios, and then subtract the mean over the classes. Let class k have
// nₖ of the n rows. With slopes of zero, the second derivatives of the loss for one column are proportional to
// diag(nₖ) − nₖ nₗ / n. For ratios proportional to 1 / √nₖ, those for the free parameters become 1 − √(nₖ nₗ) / n. So
// they are 1 in every direction but one, however rare a class is. That direction changes no slope, and the gradient has no
// part in it. Without the mean, it would change every class by the same slope. Only the penalty would limit that, and
// L-BFGS would need many iterations for it.
//
// The error bound is that of LogisticSolver. Let g be the gradient of F with respect to W, at the intercepts that are best
// for these slopes. Let D be W minus the exact slopes, and mark the exact fit with a star:
//
// 1. The gradient of the exact fit is zero, so g·D = Σᵢ (pᵢ − pᵢ*)·(sᵢ − sᵢ*) + λ ‖D‖².
// 2. Each term is the divergence KL(pᵢ, pᵢ*) + KL(pᵢ*, pᵢ). Let tᵢ be half the sum of the absolute differences between
//    pᵢ and pᵢ*. No probability of the row differs by more than tᵢ. By Pinsker's inequality, the term is at least 4 tᵢ².
// 3. So 4 Σᵢ tᵢ² ≤ ‖g‖ ‖D‖ − λ ‖D‖², which is at most ‖g‖² / (4λ) for any D.
//
// The root mean square of tᵢ over n rows is therefore at most ‖g‖ / (4 √(λ n)).
internal sealed class MultinomialLogisticSolver
{
    // How many pairs of steps and gradients L-BFGS keeps.
    private const int HistorySize = 10;

    private const int MaxInterceptEvaluations = 200;

    // A whole step of Newton's method lowers the loss if its elements differ by at most this.
    private const double CloseRange = 0.1;

    // Far below any second derivative that matters, and far enough from the smallest number to divide by.
    private const double WeakLink = 1e-280;

    private readonly CancellationToken _cancellationToken;
    private readonly LogisticDesign _design;
    private readonly int[] _labels;
    private readonly int[] _counts;
    private readonly int _rows;
    private readonly int _columns;
    private readonly int _classes;

    // How many times larger the factor of a column is for each class than in the design, and the same multiple of the
    // gradient that gives the error bound. These and the slopes have one class after another.
    private readonly double[] _ratios;
    private readonly double[] _boundFactors;

    // The slopes and intercepts that the loss is measured from.
    private readonly double[] _baseSlopes;
    private readonly double[] _baseIntercepts;
    private readonly double[] _step;
    private readonly double[] _slopes;

    // How far the best intercepts of the latest slopes are from those of the base.
    private readonly double[] _shifts;
    private readonly double[] _excess;

    // These have all rows of the first class before those of the next.
    private readonly double[] _baseScores;
    private readonly double[] _baseProbabilities;
    private readonly double[] _slopeMoves;
    private readonly double[] _moves;
    private readonly double[] _scores;
    private readonly double[] _probabilities;
    private readonly double[] _residuals;
    private readonly int[] _likeliest;

    internal MultinomialLogisticSolver(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> labels, int classes,
        double penalty, CancellationToken cancellationToken)
        : this(new DenseLogisticDesign(features, Math.Sqrt(penalty),
            CurvatureRoot(labels, classes, features.Lengths[1], nameof(features)), cancellationToken), labels, classes, cancellationToken)
    {
    }

    internal MultinomialLogisticSolver(SparseMatrix<double> features, ReadOnlySpan<int> labels, int classes, double penalty,
        CancellationToken cancellationToken)
        : this(new SparseLogisticDesign(features, Math.Sqrt(penalty),
            CurvatureRoot(labels, classes, features.ColumnCount, nameof(features)), cancellationToken), labels, classes, cancellationToken)
    {
    }

    private MultinomialLogisticSolver(LogisticDesign design, ReadOnlySpan<int> labels, int classes,
        CancellationToken cancellationToken)
    {
        (_rows, _columns, _classes) = (design.Rows, design.Columns, classes);
        _cancellationToken = cancellationToken;
        _labels = labels.ToArray();
        _counts = CountRows(labels, classes);
        _design = design;
        var (parameters, cells) = (classes * _columns, classes * _rows);
        _ratios = new double[parameters];
        _boundFactors = new double[parameters];
        SetRatios();
        _baseSlopes = new double[parameters];
        _step = new double[parameters];
        _slopes = new double[parameters];
        _baseIntercepts = new double[classes];
        _shifts = new double[classes];
        _excess = new double[classes];
        _baseScores = new double[cells];
        _baseProbabilities = new double[cells];
        _slopeMoves = new double[cells];
        _moves = new double[cells];
        _scores = new double[cells];
        _probabilities = new double[cells];
        _residuals = new double[cells];
        _likeliest = new int[_rows];
        for (var k = 0; k < classes; k++)
        {
            // With slopes of zero, the best probabilities are the shares of the classes.
            _baseIntercepts[k] = Math.Log(_counts[k]);
        }
    }

    // The square root of the most rows of any class. This runs before the design copies the features, so it also checks that
    // the arrays with one element per class and row, or class and column, are not too long.
    private static double CurvatureRoot(ReadOnlySpan<int> labels, int classes, nint columns, string parameter)
    {
        if ((long)classes * Math.Max(labels.Length, columns) > Array.MaxLength)
        {
            throw new ArgumentException("The classes times the rows or columns exceed the maximum array length.", parameter);
        }

        return Math.Sqrt(CountRows(labels, classes).Max());
    }

    private static int[] CountRows(ReadOnlySpan<int> labels, int classes)
    {
        var counts = new int[classes];
        foreach (var label in labels)
        {
            counts[label]++;
        }

        return counts;
    }

    // The factor of a column is 1 / √(m s² + λ) in the design, for the standard deviation s and the most rows m of any
    // class. It should be 1 / √(nₖ s² + λ) for class k. BoundFactors has √(m s² / λ + 1).
    private void SetRatios()
    {
        var largest = _counts.Max();
        for (var k = 0; k < _classes; k++)
        {
            var share = (double)_counts[k] / largest;
            for (var j = 0; j < _columns; j++)
            {
                var (i, factor) = (k * _columns + j, _design.BoundFactors[j]);
                var own = factor == 0 ? 0 : Math.Sqrt(share * (factor - 1) * (factor + 1) + 1);
                _ratios[i] = factor == 0 ? 1 : double.IsFinite(own) ? factor / own : 1 / Math.Sqrt(share);
                _boundFactors[i] = own;
            }
        }
    }

    internal MultinomialLogisticClassificationModel Solve(MultinomialLogisticClassifier settings)
    {
        var point = new double[_classes * _columns];
        var target = GradientTolerance(settings.Tolerance);

        // The change in the loss is measured from the start of a search. If that is far away, the change is large, and
        // rounding hides the last small steps. So the first search stops while a step still changes the loss by far more
        // than rounding, and the next one measures from there.
        var gradientTolerance = Math.Max(target, 1e-6 * Math.Sqrt(_rows));
        var iterations = 0;
        var bound = MoveBase(point);
        while (!(bound <= settings.Tolerance))
        {
            var previous = bound;
            var converged = false;
            if (iterations < settings.MaxIterations)
            {
                var result = Lbfgs.Minimize(Evaluate, point, new LbfgsOptions
                {
                    HistorySize = HistorySize,
                    GradientTolerance = gradientTolerance,
                    MaxIterations = settings.MaxIterations - iterations,
                    MaxEvaluations = int.MaxValue,
                });
                iterations += result.Iterations;
                converged = result.Converged;
                result.Point.Span.CopyTo(point);
                bound = MoveBase(point);
            }

            if (bound <= settings.Tolerance)
            {
                break;
            }

            // If rounding or the iteration limit stopped the search, going on helps only for as long as the bound falls.
            if (!converged && !(bound < previous / 2 && iterations < settings.MaxIterations))
            {
                // A factor that many columns share can be far too small for some of them. Go on from here without sharing.
                if (iterations < settings.MaxIterations && SeparateFactors(point))
                {
                    gradientTolerance = target = GradientTolerance(settings.Tolerance);
                    bound = MoveBase(point);
                    continue;
                }

                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The multinomial logistic fit did not reach its tolerance of {settings.Tolerance:G3}. The error bound was {bound:G3} at iteration {iterations}. Put the features on one scale, or try a larger penalty, tolerance or iteration limit."));
            }

            // Rounding can leave the bound just above the tolerance after the target is met. Then ask for more.
            target = gradientTolerance > target ? target : target / 4;
            gradientTolerance = target;
        }

        return CreateModel(point, settings, iterations, bound);
    }

    private MultinomialLogisticClassificationModel CreateModel(ReadOnlySpan<double> point,
        MultinomialLogisticClassifier settings, int iterations, double bound)
    {
        var slopes = new double[_classes * _columns];
        WriteSlopes(point, slopes);
        for (var i = 0; i < slopes.Length; i++)
        {
            // The factor of a column can overflow if the penalty and the values are tiny. A slope of zero stays zero.
            slopes[i] = slopes[i] == 0 ? 0 : slopes[i] * _design.Factors[i % _columns];
        }

        if (!TensorPrimitives.IsFiniteAll<double>(slopes))
        {
            throw new InvalidOperationException(
                "A slope of the multinomial logistic fit is too large for a double. Put the features on one scale, or try " +
                "a larger penalty.");
        }

        var intercepts = new double[_classes];
        PinnedPrimitives.Subtract(_baseIntercepts, PinnedPrimitives.Sum<double>(_baseIntercepts) / _classes, intercepts);
        return new MultinomialLogisticClassificationModel(settings.Classes, intercepts, _design.Centers, slopes,
            settings.Penalty, iterations, bound);
    }

    // L-BFGS stops when no element of the gradient is larger than this. The bound is then within the tolerance.
    private double GradientTolerance(double tolerance) =>
        4 * tolerance * Math.Sqrt(_rows) / PinnedPrimitives.Norm<double>(_boundFactors);

    // Gives each column a factor of its own, and changes the point so that its slopes stay the same. Returns false if the
    // columns have their own factors already.
    internal bool SeparateFactors(Span<double> point)
    {
        // Undo the factors before the design changes them.
        var factors = _design.Factors.ToArray();
        if (!_design.SeparateFactors(new double[_columns]))
        {
            return false;
        }

        PinnedPrimitives.Multiply(point, _ratios, point);
        SetRatios();
        for (var i = 0; i < point.Length; i++)
        {
            var j = i % _columns;
            point[i] = point[i] == 0 ? 0 : point[i] * (factors[j] / _design.Factors[j]) / _ratios[i];
        }

        return true;
    }

    // Measures the loss from these slopes and their best intercepts from now on. Returns the error bound, which is
    // infinite if the best intercepts were not found.
    internal double MoveBase(ReadOnlySpan<double> point)
    {
        PinnedPrimitives.Add(_baseIntercepts, _shifts, _baseIntercepts);
        _shifts.AsSpan().Clear();
        WriteSlopes(point, _slopes);
        _slopes.CopyTo(_baseSlopes, 0);
        WriteScores(_slopes, _baseIntercepts, _baseScores);
        _slopeMoves.AsSpan().Clear();
        var solved = SolveIntercepts();
        PinnedPrimitives.Add(_baseIntercepts, _shifts, _baseIntercepts);
        _shifts.AsSpan().Clear();
        _scores.CopyTo(_baseScores, 0);
        _probabilities.CopyTo(_baseProbabilities, 0);
        for (var i = 0; i < _rows; i++)
        {
            _likeliest[i] = 0;
            for (var k = 1; k < _classes; k++)
            {
                if (_baseScores[k * _rows + i] > _baseScores[_likeliest[i] * _rows + i])
                {
                    _likeliest[i] = k;
                }
            }
        }

        if (!solved)
        {
            return double.PositiveInfinity;
        }

        WriteSlopeGradient(_step);
        var sum = 0.0;
        for (var i = 0; i < _step.Length; i++)
        {
            // If the penalty is zero on the scale of a column, the factor is infinite. A gradient of zero still counts as
            // zero, so the bound is zero wherever L-BFGS cannot go on.
            var term = _step[i] == 0 ? 0 : _step[i] * _boundFactors[i];
            sum += term * term;
        }

        return Math.Sqrt(sum / _rows) / 4;
    }

    // How much the loss is above that of the base, and its gradient, for the best intercepts. The derivatives with respect
    // to those are zero, so a small change in them does not change the gradient for the slopes.
    internal double Evaluate(ReadOnlySpan<double> point, Span<double> gradient)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        WriteSlopes(point, _slopes);
        PinnedPrimitives.Subtract(_slopes, _baseSlopes, _step);
        WriteScores(_step, [], _slopeMoves);
        if (!SolveIntercepts())
        {
            // The step was far too long. The line search tries a shorter one.
            return double.PositiveInfinity;
        }

        // Once the steps are small, the difference of two losses would only be rounding error, and the line search would
        // fail. This keeps the digits of a small one.
        var change = Softmax.LossChange(_baseScores, _baseProbabilities, _moves, _labels, _likeliest);
        for (var i = 0; i < _step.Length; i++)
        {
            change += _design.Penalties[i % _columns] * _step[i] * (_baseSlopes[i] + _step[i] / 2);
        }

        WriteSlopeGradient(gradient);
        return change;
    }

    // Finds the intercepts that give each class probabilities that add up to its number of rows. Returns false if a score
    // is not finite, or if this takes too many steps.
    private bool SolveIntercepts()
    {
        var solved = MoveScores() && TrySolveIntercepts();
        if (!solved)
        {
            _shifts.AsSpan().Clear();
        }

        return solved;
    }

    private bool TrySolveIntercepts()
    {
        var steps = new double[_classes];
        var previous = double.NegativeInfinity;
        for (var evaluations = 0; evaluations < MaxInterceptEvaluations;)
        {
            SolveNewton(_excess, steps);
            var range = TensorPrimitives.Max<double>(steps) - TensorPrimitives.Min<double>(steps);
            if (range > CloseRange)
            {
                var tried = TakeStep(steps, range, MaxInterceptEvaluations - evaluations);
                if (tried == 0)
                {
                    return false;
                }

                (evaluations, previous) = (evaluations + tried, double.NegativeInfinity);
                continue;
            }

            // Here a whole step lowers the loss, and the range of the next one is of the order of the square of this one.
            // So the loss promises to fall by far less each time, until only rounding is left.
            var slope = PinnedPrimitives.Dot<double>(_excess, steps);
            if (range == 0 || slope < previous / 4)
            {
                return true;
            }

            (evaluations, previous) = (evaluations + 1, slope);
            PinnedPrimitives.Add(_shifts, steps, _shifts);
            if (!MoveScores() || range < 1e-8)
            {
                return TensorPrimitives.IsFiniteAll<double>(_scores);
            }
        }

        return false;
    }

    // Moves the shifts along a step of Newton's method. Returns how many lengths this tried, or 0 if none of them would do.
    //
    // Let F' be the derivative of the loss with respect to the length t, and D = −F' at the start. For this step, F'' starts
    // at D or less. Let r be the largest difference between two elements of the step. The third central moment of a random
    // number is at most its variance times its range, so F'' grows by at most a factor exp(rt). Then F' is at most
    // D ((exp(rt) − 1) / r − 1), and the loss falls at least until t = log(1 + r) / r.
    //
    // This length is safe but can be far too short, for example if one row is far from the others. So double it for as long
    // as F' stays below −D/2, and halve the last interval if F' gets above D/4. For a length up to twice one where F' is
    // below −D/2, a value of at most D/4 means that the loss has fallen, because the loss is convex.
    private int TakeStep(ReadOnlySpan<double> step, double range, int limit)
    {
        var origin = _shifts.ToArray();
        var slope = PinnedPrimitives.Dot<double>(_excess, step);
        var (lower, upper) = (0.0, double.PositiveInfinity);
        var length = Math.Log(1 + range) / range;
        for (var tried = 1; tried <= limit; tried++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            PinnedPrimitives.MultiplyAdd(step, length, origin, _shifts);
            if (!MoveScores())
            {
                return 0;
            }

            var next = PinnedPrimitives.Dot<double>(_excess, step);
            if (next >= slope / 2 && next <= -slope / 4)
            {
                return tried;
            }

            (lower, upper) = next < slope / 2 ? (length, upper) : (lower, length);
            length = double.IsFinite(upper) ? lower / 2 + upper / 2 : 2 * length;
        }

        return 0;
    }

    // Sets the scores, probabilities and residuals for the current shifts of the intercepts, and how far the probabilities
    // of each class add up to more than its number of rows. Returns false if a score is not finite.
    private bool MoveScores()
    {
        for (var k = 0; k < _classes; k++)
        {
            PinnedPrimitives.Add(OfClass(_slopeMoves, k), _shifts[k], OfClass(_moves, k));
        }

        PinnedPrimitives.Add(_moves, _baseScores, _scores);
        if (!TensorPrimitives.IsFiniteAll<double>(_scores))
        {
            return false;
        }

        Softmax.ToProbabilities(_scores, _labels, _probabilities, _residuals);
        for (var k = 0; k < _classes; k++)
        {
            _excess[k] = Stats.SumChecked<double>(OfClass(_residuals, k), SummationCompensation.KahanBabushkaNeumaier);
        }

        return true;
    }

    // The second derivatives with respect to the intercepts are −cₖₗ off the diagonal, where cₖₗ = Σᵢ pᵢₖ pᵢₗ. Each row of
    // them adds up to zero. Elimination then needs no subtraction, so it stays accurate even if the cₖₗ differ by many
    // orders of magnitude, as they do for classes that the features separate well.
    private void SolveNewton(ReadOnlySpan<double> excess, Span<double> steps)
    {
        var links = new double[_classes * _classes];
        for (var k = 0; k < _classes; k++)
        {
            for (var l = k + 1; l < _classes; l++)
            {
                links[k * _classes + l] = links[l * _classes + k] =
                    PinnedPrimitives.Dot<double>(OfClass(_probabilities, k), OfClass(_probabilities, l));
            }
        }

        excess.CopyTo(steps);
        var totals = new double[_classes];
        for (var k = 0; k < _classes - 1; k++)
        {
            for (var l = k + 1; l < _classes; l++)
            {
                totals[k] += links[k * _classes + l];
            }

            if (totals[k] < WeakLink)
            {
                // Every row is certain whether it is in this class. If all are right, no step is needed. Otherwise the
                // excess is a whole number apart from rounding, and the loss is a straight line that has no best step. A
                // weak link then gives a step in the right direction that is far too long.
                totals[k] = Math.Abs(steps[k]) < 0.5 ? 0 : WeakLink;
                links.AsSpan(k * _classes + k + 1, _classes - k - 1).Fill(totals[k] / (_classes - k - 1));
            }

            for (var l = k + 1; l < _classes && totals[k] > 0; l++)
            {
                var share = links[k * _classes + l] / totals[k];
                steps[l] += share * steps[k];
                for (var other = k + 1; other < _classes; other++)
                {
                    links[l * _classes + other] += share * links[k * _classes + other];
                }
            }
        }

        steps[^1] = 0;
        for (var k = _classes - 2; k >= 0; k--)
        {
            var sum = -steps[k];
            for (var l = k + 1; l < _classes; l++)
            {
                sum += links[k * _classes + l] * steps[l];
            }

            steps[k] = totals[k] > 0 ? sum / totals[k] : 0;
        }

        PinnedPrimitives.Subtract(steps, PinnedPrimitives.Sum<double>(steps) / _classes, steps);
    }

    // Turns the free parameters into slopes for the scaled columns. Those of each column add up to zero.
    private void WriteSlopes(ReadOnlySpan<double> point, Span<double> slopes)
    {
        PinnedPrimitives.Multiply(point, _ratios, slopes);
        Span<double> means = new double[_columns];
        for (var k = 0; k < _classes; k++)
        {
            PinnedPrimitives.MultiplyAdd(slopes.Slice(k * _columns, _columns), 1.0 / _classes, means, means);
        }

        for (var k = 0; k < _classes; k++)
        {
            PinnedPrimitives.Subtract(slopes.Slice(k * _columns, _columns), means, slopes.Slice(k * _columns, _columns));
        }
    }

    private void WriteScores(ReadOnlySpan<double> slopes, ReadOnlySpan<double> intercepts, Span<double> scores)
    {
        for (var k = 0; k < _classes; k++)
        {
            var destination = OfClass(scores, k);
            _design.Multiply(slopes.Slice(k * _columns, _columns), destination);
            if (!intercepts.IsEmpty)
            {
                PinnedPrimitives.Add(destination, intercepts[k], destination);
            }
        }
    }

    // Zᵀrₖ + ρvₖ for each class, times the ratios. Over the classes, both parts add up to zero, so subtracting the mean
    // from the slopes needs nothing here.
    private void WriteSlopeGradient(Span<double> gradient)
    {
        for (var k = 0; k < _classes; k++)
        {
            var part = gradient.Slice(k * _columns, _columns);
            _design.MultiplyTransposed(OfClass(_residuals, k), part);
            PinnedPrimitives.MultiplyAdd(_slopes.AsSpan(k * _columns, _columns), _design.Penalties, part, part);
        }

        PinnedPrimitives.Multiply(gradient, _ratios, gradient);
    }

    private Span<double> OfClass(Span<double> values, int position) => values.Slice(position * _rows, _rows);
}

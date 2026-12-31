// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Builds calculations from model expressions and supplies their derivatives to the sampler.</summary>
/// <remarks>
/// Most functions act on each element separately. A reduction such as <see cref="Sum"/> combines the whole
/// vector into one number. When a calculation in the log density is invalid, the sampler generally rejects that
/// choice of parameter values. The individual functions describe exceptions and how they handle boundary values.
/// </remarks>
public static partial class Functions
{
    /// <summary>Returns the larger of each pair of values. A single value pairs with every element.</summary>
    /// <remarks>At a tie the gradient gives half the weight to each operand.</remarks>
    /// <exception cref="ArgumentException">The lengths differ and neither is 1, or the models or groups differ.</exception>
    public static Expr Max(Expr left, Expr right) => Expr.Binary(Operation.Max, left, right);

    /// <summary>Returns the smaller of each pair of values. A single value pairs with every element.</summary>
    /// <remarks>At a tie the gradient gives half the weight to each operand.</remarks>
    /// <exception cref="ArgumentException">The lengths differ and neither is 1, or the models or groups differ.</exception>
    public static Expr Min(Expr left, Expr right) => Expr.Binary(Operation.Min, left, right);

    /// <summary>Limits each value to a range. Any of the three arguments can be a single value.</summary>
    /// <remarks>
    /// Computes <c>Min(Max(value, lower), upper)</c>. If the limits cross, the upper limit wins. Each comparison
    /// splits the gradient equally at a tie. If all three are equal, the value and lower limit each get a quarter
    /// and the upper limit gets half. Outside the limits the derivative with respect to the value is zero, so the
    /// No-U-Turn Sampler (NUTS) can get stuck there.
    /// </remarks>
    /// <exception cref="ArgumentException">The vector lengths, models or groups differ.</exception>
    public static Expr Clip(Expr value, Expr lower, Expr upper)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(lower);
        ArgumentNullException.ThrowIfNull(upper);
        return Min(Max(value, lower), upper);
    }

    /// <summary>Returns the nonnegative square root of each element.</summary>
    /// <remarks>
    /// A negative input rejects the position. At zero the right slope is infinite. The gradient uses zero there
    /// so that a zero variance or a clipped value can have a finite gradient.
    /// </remarks>
    public static Expr Sqrt(Expr value) => Expr.Unary(Operation.Sqrt, value);

    /// <summary>Computes e raised to each input, for example to turn a log rate into a rate.</summary>
    /// <remarks>Adding ln(2) to a log rate doubles the rate. For exp(x) − 1 near zero use <see cref="Expm1"/>.</remarks>
    public static Expr Exp(Expr value) => Expr.Unary(Operation.Exp, value);

    /// <summary>Computes exp(x) − 1 for each element, preserving small changes near x = 0.</summary>
    /// <remarks>The derivative is exp(x), even where the value rounds to −1. An overflow rejects the position.</remarks>
    public static Expr Expm1(Expr value) => Expr.Unary(Operation.Expm1, value);

    /// <summary>Computes ln(1 + exp(x)) for each element without overflow for large positive x.</summary>
    /// <remarks>
    /// For large negative x the result is close to zero. For large positive x it is close to x. This gives a smooth
    /// alternative to taking the larger of zero and x. The derivative is <see cref="Logistic"/> of x.
    /// </remarks>
    public static Expr Softplus(Expr value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return LogAddExp(value, 0);
    }

    /// <summary>Computes ln(1 − exp(x)) for each element, including x close to zero.</summary>
    /// <remarks>
    /// If x is the log probability of an event, the result is the log probability that it does not occur.
    /// A positive input rejects the position. Zero gives minus infinity, the logarithm of zero. See
    /// <see cref="LogAddExp"/> for where a fit allows this value.
    /// </remarks>
    public static Expr Log1mExp(Expr value) => Expr.Unary(Operation.Log1mExp, value);

    /// <summary>Computes the natural logarithm of each positive value, undoing <see cref="Exp"/>.</summary>
    /// <remarks>
    /// Multiplication becomes addition on this scale. For example, add log likelihoods for independent observations.
    /// For an exponential, <see cref="Logistic"/>, <see cref="Phi"/>, <see cref="InverseCloglog"/> or the complement
    /// of any of these three probabilities, the logarithm uses the original argument, even through <see cref="Gather"/>.
    /// This keeps a finite logarithm where a probability rounds to zero.
    /// </remarks>
    public static Expr Log(Expr value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return KnownLogarithm(value)?.WithNamesOf(value) ?? Expr.Unary(Operation.Log, value);
    }

    // Finds the logarithm of a value from the argument that gave the value. Null means that only the value is known.
    internal static Expr? KnownLogarithm(Expr value)
    {
        var resolved = ResolveProbability(value);
        return resolved.Operation switch
        {
            Operation.Exp => resolved.Left,
            Operation.Logistic => LogLogistic(resolved.Left!),
            Operation.Phi => LogPhi(resolved.Left!),
            Operation.InverseCloglog => LogInverseCloglog(resolved.Left!),
            Operation.CloglogSurvival => Expr.Unary(Operation.LogCloglogSurvival, resolved.Left!),
            _ => null,
        };
    }

    // Move lookups inside the link so Log, counts and predictions can use the predictor before the probability rounds.
    internal static Expr ResolveProbability(Expr value)
    {
        var original = value;
        Stack<Expr>? path = null;
        var hasComplement = false;
        while (value.Operation == Operation.Gather ||
            (value.Operation == Operation.Subtract && value.Left is { Operation: Operation.Constant, Data: [1.0] }))
        {
            (path ??= new()).Push(value);
            hasComplement |= value.Operation == Operation.Subtract;
            value = value.Operation == Operation.Gather ? value.Left! : value.Right!;
        }

        var link = value.Operation;
        if (path is null || (link is not (Operation.Logistic or Operation.Phi or Operation.InverseCloglog)
            && (link != Operation.Exp || hasComplement)))
        {
            return original;
        }

        var input = value.Left!;
        while (path.TryPop(out var step))
        {
            if (step.Operation == Operation.Gather)
            {
                // The original lookup already checked and copied the indices.
                input = new Expr(Operation.Gather, step.Length, input, indices: step.Indices, dimension: step.GroupDimension);
            }
            else if (link is Operation.InverseCloglog or Operation.CloglogSurvival)
            {
                // This link is asymmetric. Negating the predictor would give a different probability.
                link = link == Operation.InverseCloglog ? Operation.CloglogSurvival : Operation.InverseCloglog;
            }
            else
            {
                input = -input;
            }
        }

        return Expr.Unary(link, input);
    }

    // Take the exponential after a lookup so that unused rows cannot overflow during prediction.
    internal static Expr ValueFromLog(Expr value, Expr? logarithm) =>
        logarithm is null || value.Operation == Operation.Exp ? value : Exp(logarithm);

    /// <summary>Returns ln(p) given the log odds ln(p / (1 − p)) of success.</summary>
    /// <remarks>Works even when <see cref="Logistic"/> would round the probability to zero.</remarks>
    public static Expr LogLogistic(Expr value) => Expr.Unary(Operation.LogLogistic, value);

    /// <summary>Returns ln(1 − p) given the log odds ln(p / (1 − p)) of success.</summary>
    /// <remarks>Works even when <see cref="Logistic"/> would round the probability to one.</remarks>
    public static Expr Log1mLogistic(Expr value) => LogLogistic(-value);

    /// <summary>Converts log odds x to a probability p = 1 / (1 + exp(−x)).</summary>
    /// <remarks>
    /// The odds p / (1 − p) compare the probability of success with the probability of failure. Even odds give
    /// x = 0 and p = 0.5. At x = ln(3) the odds are three to one, so p = 0.75.
    /// </remarks>
    /// <example>
    /// Define a line on the log odds scale. Each increase of one in x multiplies the odds by exp(slope).
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// var model = new Model();
    /// var intercept = model.Parameter("intercept", new Normal(0, 1));
    /// var slope = model.Parameter("slope", new Normal(0, 1));
    /// double[] x = [-1, 0, 1];
    /// var p = Functions.Logistic(intercept + slope * x);
    /// model.Observe("hits", new Binomial(p), Response.Binomial([2, 4, 8], 10));
    /// model.Deterministic("oddsRatio", Functions.Exp(slope));
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let model = Model()
    /// let intercept = model.Parameter("intercept", Normal(0., 1.))
    /// let slope = model.Parameter("slope", Normal(0., 1.))
    /// let x = [| -1.; 0.; 1. |]
    /// let p = Functions.Logistic(intercept + slope * x)
    /// let hits = Response.Binomial(ReadOnlySpan [| 2; 4; 8 |], 10)
    /// model.Observe("hits", Binomial(p), hits)
    /// model.Deterministic("oddsRatio", Functions.Exp slope) |&gt; ignore
    /// </code>
    /// </example>
    public static Expr Logistic(Expr value) => Expr.Unary(Operation.Logistic, value);

    /// <summary>Inverts the complementary log-log link, returning 1 − exp(−exp(x)) for each x.</summary>
    /// <remarks>
    /// The link maps a probability p to ln(−ln(1 − p)). At x = 0 the probability is about 0.632.
    /// The slope is exp(x − exp(x)). <see cref="Binomial"/> and <see cref="Log"/> use x directly, even through
    /// <see cref="Gather"/> and a complement. For the log probability of failure use <c>Log(1 - InverseCloglog(x))</c>.
    /// It equals −exp(x), which overflows above about 710.
    /// </remarks>
    /// <example>
    /// <code language="csharp">
    /// var model = new Model();
    /// var x = model.Parameter("x", new Normal(0, 1));
    /// model.Observe("hits", new Binomial(Functions.InverseCloglog(x)), Response.Binomial([3], 5));
    /// model.Deterministic("logP", Functions.LogInverseCloglog(x));
    /// </code>
    /// <code language="fsharp">
    /// let model = Model()
    /// let x = model.Parameter("x", Normal(0., 1.))
    /// model.Observe("hits", Binomial(Functions.InverseCloglog x), Response.Binomial([| 3 |], 5))
    /// model.Deterministic("logP", Functions.LogInverseCloglog x) |&gt; ignore
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The expression is null.</exception>
    public static Expr InverseCloglog(Expr value) => Expr.Unary(Operation.InverseCloglog, value);

    /// <summary>Returns ln(1 − exp(−exp(x))) even where <see cref="InverseCloglog"/> rounds to zero or one.</summary>
    /// <remarks>
    /// For small probabilities the result approaches x and its derivative approaches one.
    /// See <see cref="InverseCloglog"/> for examples.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The expression is null.</exception>
    public static Expr LogInverseCloglog(Expr value) => Expr.Unary(Operation.LogInverseCloglog, value);

    /// <summary>Returns the probability that a standard normal value is below each x.</summary>
    /// <remarks>
    /// This is the cumulative distribution function of a normal distribution with mean 0 and standard deviation 1. It
    /// is often written Φ, and its inverse is the probit. At x = 0 the result is 0.5, and at x = 1.96 it is about
    /// 0.975. For another mean and standard deviation, use <c>Phi((x - mean) / standardDeviation)</c>. The derivative
    /// is the standard normal density at x.
    /// <para>
    /// To get the probability of a value above x, use <c>Phi(-x)</c>. It equals <c>1 - Phi(x)</c>, but the subtraction
    /// loses digits as <c>Phi(x)</c> approaches 1, and gives zero for x above about 8.3. The result itself rounds to
    /// zero for x below about −38.5. <see cref="LogPhi"/> gives its logarithm there.
    /// </para>
    /// <para>
    /// <see cref="Binomial"/> and <see cref="Log"/> use x itself if they receive <c>Phi(x)</c>, <c>1 - Phi(x)</c> or a
    /// <see cref="Gather"/> of either one. They then stay accurate where the probability rounds to 0 or 1.
    /// </para>
    /// </remarks>
    /// <example>
    /// In a signal detection task a person says whether each trial contains a signal. The sensitivity d measures how
    /// far apart the two kinds of trial are for this person. A larger bias b means fewer answers of "yes" to both.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// using Axiotypic.Statistics.Modeling;
    /// var model = new Model();
    /// var d = model.Parameter("d", new Normal(1, 1));
    /// var b = model.Parameter("b", new Normal(0, 1));
    /// model.Observe("hits", new Binomial(Functions.Phi(d / 2 - b)), Response.Binomial([60], 100));
    /// model.Observe("falseAlarms", new Binomial(Functions.Phi(-d / 2 - b)), Response.Binomial([11], 100));
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    /// open Axiotypic.Statistics.Modeling
    ///
    /// let model = Model()
    /// let d = model.Parameter("d", Normal(1., 1.))
    /// let b = model.Parameter("b", Normal(0., 1.))
    /// let hits = Response.Binomial(ReadOnlySpan [| 60 |], 100)
    /// let falseAlarms = Response.Binomial(ReadOnlySpan [| 11 |], 100)
    /// model.Observe("hits", Binomial(Functions.Phi(d / 2. - b)), hits)
    /// model.Observe("falseAlarms", Binomial(Functions.Phi(-d / 2. - b)), falseAlarms)
    /// </code>
    /// </example>
    public static Expr Phi(Expr value) => Expr.Unary(Operation.Phi, value);

    /// <summary>
    /// Returns the natural logarithm of the probability that a standard normal value is below each x.
    /// </summary>
    /// <remarks>
    /// This is the logarithm of <see cref="Phi"/>. It stays accurate where the probability rounds to zero, which
    /// happens below about −38.5. At x = −40 the result is about −804.6. For the logarithm of the probability of a
    /// value above x, use <c>LogPhi(-x)</c>. The derivative is the standard normal density at x divided by
    /// <c>Phi(x)</c>. For large negative x it is close to −x. The result overflows for x below about −1.9e154, and a
    /// fit then rejects the position.
    /// </remarks>
    /// <example>
    /// A sensor gives normal readings with an unknown mean and a standard deviation of 2. It cannot report more than
    /// 10, and shows that limit instead. Two readings are at the limit, so all we know is that each is 10 or more.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// var model = new Model();
    /// var mean = model.Parameter("mean", new Normal(8, 5));
    /// model.Observe("readings", new Normal(mean, 2), [7.9, 9.2, 8.4]);
    /// model.AddLogDensity(2 * Functions.LogPhi((mean - 10) / 2));
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// let mean = model.Parameter("mean", Normal(8., 5.))
    /// model.Observe("readings", Normal(mean, 2.), [| 7.9; 9.2; 8.4 |])
    /// model.AddLogDensity(2. * Functions.LogPhi((mean - 10.) / 2.))
    /// </code>
    /// </example>
    public static Expr LogPhi(Expr value) => Expr.Unary(Operation.LogPhi, value);

    /// <summary>Computes the natural logarithm of the gamma function on the positive real line.</summary>
    /// <remarks>
    /// The gamma function extends factorials. For a positive integer n, Γ(n) = (n − 1)!, so the result at 4
    /// is ln(6). Taking the logarithm directly avoids forming a factorial that could overflow.
    /// The derivative is the digamma function. A value that is not positive has no result, so the density rejects
    /// the position. Differences of large values lose digits.
    /// </remarks>
    public static Expr LogGamma(Expr value) => Expr.Unary(Operation.LogGamma, value);

    /// <summary>Sums all elements into a single value.</summary>
    public static Expr Sum(Expr value) => Expr.Unary(Operation.Sum, value);

    /// <summary>Returns the running totals, each from the first element through the current one.</summary>
    /// <remarks>For example, [2, −1, 4] gives [2, 1, 5]. Each value contributes to its own total and all later ones.</remarks>
    public static Expr CumulativeSum(Expr value) => Expr.Unary(Operation.CumulativeSum, value);

    /// <summary>Joins scalars and vectors in the given order, without repeating single values.</summary>
    /// <remarks>
    /// The result does not keep the array. One expression returns that expression. Joining several drops their
    /// element names and group dimensions.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The array or an expression is null.</exception>
    /// <exception cref="ArgumentException">The array is empty or the expressions belong to different models.</exception>
    /// <exception cref="OverflowException">The combined length exceeds <see cref="int.MaxValue"/>.</exception>
    public static Expr Concat(params Expr[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length == 0)
        {
            throw new ArgumentException("Supply at least one expression.", nameof(values));
        }

        return Join(values);

        // A balanced tree avoids copying every earlier element for each new vector.
        static Expr Join(ReadOnlySpan<Expr> parts)
        {
            if (parts.Length == 1)
            {
                return parts[0] ?? throw new ArgumentNullException(nameof(values));
            }

            var split = parts.Length / 2;
            var left = Join(parts[..split]);
            var right = Join(parts[split..]);
            return new Expr(Operation.Concat, checked(left.Length + right.Length), left, right);
        }
    }

    /// <summary>Adds up numbers that are stored as natural logarithms, and returns the logarithm of the total.</summary>
    /// <remarks>
    /// Use this to sum over mutually exclusive possibilities. For example, log probabilities ln(0.2) and ln(0.3)
    /// give ln(0.5). To multiply probabilities instead, use <see cref="Sum"/> on their logarithms.
    /// <para>
    /// This is ln(exp(x₁) + exp(x₂) + …), without the exponentials that round to zero below about −745 or overflow above
    /// about 709. It suits probabilities, whose logarithms are often that far from zero. The derivative for each element
    /// is its share of the total. The shares add up to one, and equal elements have equal shares.
    /// </para>
    /// <para>
    /// An element can be minus infinity, the logarithm of zero, for something that is impossible. It then has a share of
    /// zero. See <see cref="LogAddExp"/> for the operations that can pass it on. If every element is minus infinity, so is
    /// the result.
    /// </para>
    /// </remarks>
    /// <param name="value">The logarithms. One element gives that element.</param>
    /// <returns>One value.</returns>
    public static Expr LogSumExp(Expr value) => Expr.Unary(Operation.LogSumExp, value);

    /// <summary>
    /// Adds pairs of numbers that are stored as natural logarithms, and returns the logarithm of each total.
    /// </summary>
    /// <remarks>
    /// This is ln(exp(x) + exp(y)) for each pair of elements. As with <see cref="LogSumExp"/>, the calculation
    /// avoids exponentiating large positive inputs directly.
    /// A single value pairs with every element of the other operand. For more than two operands, combine two
    /// and then add the next one to the result.
    /// <para>
    /// A fit normally rejects a position where any value is infinite. It allows minus infinity in the operands of this
    /// function and of <see cref="LogSumExp"/> if it comes from <see cref="Log"/> or <see cref="Log1mExp"/> of zero
    /// or from the likelihood of a count. It can pass through <see cref="Sum"/>, <see cref="Gather"/>,
    /// <see cref="Concat"/>, an addition, or a subtraction of a finite value on the way. If a sum of finite values
    /// overflows, the fit rejects the position.
    /// Any other use of the same expression in the density rejects the position, and so do plus infinity and
    /// NaN. An output from <see cref="Model.Deterministic"/> does not reject a position, but it cannot store minus
    /// infinity. Sampling then throws <see cref="ArithmeticException"/>. Record the <see cref="Exp"/> of the expression
    /// instead.
    /// </para>
    /// <para>
    /// In an output, in <see cref="Model.Calculate"/> and in the likelihood of an update, the logarithm of zero can
    /// also pass through other operations, such as a product or a quotient. An overflow cannot, because the total could
    /// then leave out a term that matters. If any step on the way to this function overflows or divides by zero, the
    /// method that calculates the values throws <see cref="ArithmeticException"/>, even where the total would have been
    /// right.
    /// </para>
    /// <para>
    /// A probability that rounds to zero counts as impossible too, even if its true logarithm is the largest term. The
    /// total then leaves it out without a warning. Add the logarithms of small factors instead of taking
    /// <see cref="Log"/> of their product. The derivative through a term of minus infinity is zero. Where a probability
    /// is exactly zero but still changes with a parameter, the gradient leaves out that change.
    /// </para>
    /// </remarks>
    /// <param name="left">The first logarithms.</param>
    /// <param name="right">The second logarithms.</param>
    /// <returns>One value for each pair.</returns>
    /// <exception cref="ArgumentException">The lengths differ, and neither is 1.</exception>
    public static Expr LogAddExp(Expr left, Expr right) => Expr.Binary(Operation.LogAddExp, left, right);

    /// <summary>Looks up one value per observation using a fitted group dimension, allowing repeated keys.</summary>
    public static Expr ByRow(GroupIndex groups, Expr effect)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(effect);
        if (!effect.HasGroupsOf(groups))
        {
            throw new ArgumentException("Use an effect on the fitted group dimension.", nameof(effect));
        }

        CheckRows(groups);
        return Gather(effect, groups.Codes);
    }

    internal static void CheckRows(GroupIndex groups)
    {
        if (groups.RowCount == 0)
        {
            throw new InvalidOperationException("TrainingDataRequired. A file does not keep the group of each training row. " +
                "Use Map to look up the keys of new rows.");
        }
    }

    /// <summary>Looks up one value for each zero-based index, in the order supplied.</summary>
    /// <remarks>The expression copies the indices. For values [10, 20, 30], indices [2, 0, 2] give [30, 10, 30].</remarks>
    /// <exception cref="ArgumentNullException">The expression is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The list is empty or an index lies outside the vector.</exception>
    public static Expr Gather(Expr values, ReadOnlySpan<int> indices)
    {
        ArgumentNullException.ThrowIfNull(values);
        var copy = indices.ToArray();
        if (copy.Length == 0 || Array.Exists(copy, i => i < 0 || i >= values.Length))
        {
            throw new ArgumentOutOfRangeException(nameof(indices));
        }

        // A single coefficient can be an exponential or an inverse link inside a packed vector. Keep
        // its argument available to Log and the count likelihoods even if the value rounded to an endpoint.
        if (copy.Length == 1 && values.Operation == Operation.Concat)
        {
            var index = copy[0];
            var part = values;
            while (part.Operation == Operation.Concat)
            {
                var left = part.Left!;
                if (index < left.Length)
                {
                    part = left;
                }
                else
                {
                    index -= left.Length;
                    part = part.Right!;
                }
            }

            if (part.Length == 1 && ResolveProbability(part).Operation is Operation.Exp or Operation.Logistic
                or Operation.Phi or Operation.InverseCloglog or Operation.CloglogSurvival)
            {
                return part;
            }
        }

        return new Expr(Operation.Gather, copy.Length, values, indices: copy);
    }

    /// <summary>Returns one weighted sum per design row, using the coefficients as weights.</summary>
    /// <remarks>
    /// For a row [1, x] and coefficients [a, b], the result is a + b x. This copies the design values and
    /// computes only the matrix product. A regression can also have an offset, group effects and a link function.
    /// </remarks>
    /// <exception cref="ArgumentException">The schemas differ or the design has missing or nonfinite values.</exception>
    public static Expr Dot(DesignMatrix design, CoefficientExpr coefficients)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (design.Schema != coefficients.Schema)
        {
            throw new ArgumentException("The coefficients belong to a different schema.", nameof(coefficients));
        }

        CheckMissing(design.Missing, nameof(design));
        return Dot(design.AsTensorSpan(), coefficients.Values);
    }

    /// <summary>Multiplies a fixed matrix by a vector expression, returning one value per row.</summary>
    /// <remarks>
    /// Copies the matrix entries. The result for row i is the sum over columns j of matrix[i, j] times vector[j].
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The matrix is empty, has rank other than two, has a nonfinite entry or lacks one column per vector element.
    /// </exception>
    public static Expr Dot(ReadOnlyTensorSpan<double> matrix, Expr vector)
    {
        ArgumentNullException.ThrowIfNull(vector);
        if (matrix.Rank != 2 || matrix.Lengths[0] == 0 || matrix.Lengths[1] != vector.Length)
        {
            throw new ArgumentException("Supply a nonempty matrix with one column per vector element.", nameof(matrix));
        }

        // Store by column. A design has many rows and few columns, so the product and its
        // transpose each run as one long pass per column.
        var rows = checked((int)matrix.Lengths[0]);
        var data = new double[checked(rows * vector.Length)];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < vector.Length; j++)
            {
                var x = matrix[i, j];
                if (!double.IsFinite(x))
                {
                    throw new ArgumentException($"Non-finite design value at row {i}, column {j}.", nameof(matrix));
                }

                data[(j * rows) + i] = x;
            }
        }

        return new Expr(Operation.Dot, rows, vector, data: data);
    }

    /// <summary>Selects a column by schema identity and copies its encoded values.</summary>
    public static Expr DesignColumn(DesignMatrix design, DesignColumn column)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(column);
        if (column.Index < 0 || column.Index >= design.ColumnCount ||
            !ReferenceEquals(column, design.Schema.Columns[column.Index]))
        {
            throw new ArgumentException("The column belongs to a different schema.", nameof(column));
        }

        CheckMissing(design.Missing, nameof(design));
        var values = new double[design.RowCount];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = design[i, column.Index];
        }

        return Expr.Constant(values);
    }

    internal static void CheckMissing(IReadOnlyList<MissingObservation> missing, string parameterName)
    {
        if (missing.Count != 0)
        {
            throw new ArgumentException($"Missing '{missing[0].Input}' at row {missing[0].Row}.", parameterName);
        }
    }
}

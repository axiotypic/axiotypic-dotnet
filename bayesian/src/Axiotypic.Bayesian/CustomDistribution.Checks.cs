// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using Quadrature = Axiotypic.Numerics.Integration.Integrate;

namespace Axiotypic.Bayesian;

public sealed partial class CustomDistribution
{
    // How far the total can be from one. The integration itself is far more precise.
    private const double TotalTolerance = 1e-6;

    private const int CheckedDraws = 100_000;

    // How often draws that match the density fail. The bound of Dvoretzky, Kiefer and Wolfowitz with the constant of
    // Massart (1990), https://doi.org/10.1214/aop/1176990746, gives the largest difference for this chance.
    private const double FalseAlarm = 1e-7;

    private static readonly IntegrationOptions s_precise = new() { AbsoluteTolerance = 1e-11, RelativeTolerance = 1e-9 };

    /// <summary>Checks that the density adds up to one over all possible values. It does not look at the draws.</summary>
    /// <remarks>
    /// Use it in a test, with an example that has one fixed value for each input. It integrates the density that a parameter
    /// has on its unconstrained coordinate. A heavy tail, and a density that is infinite at a limit of the support, are both
    /// smooth there. The total can differ from one by up to 0.000001.
    /// <para>
    /// The check looks for the mass in many short intervals. It can miss a peak that is narrow and far from zero on that
    /// coordinate, such as a normal distribution with a mean of 1,000 and a standard deviation of 0.1. The total is then
    /// below one, so the check fails and does not pass by mistake. Choose inputs that give values of ordinary size.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The density does not add up to one, the total cannot be calculated, or an input is not a single fixed value.
    /// </exception>
    public void CheckDensity() => Shares([]);

    /// <summary>Checks that the density adds up to one and that 100,000 draws match it.</summary>
    /// <remarks>
    /// Use it in a test, with an example that has one fixed value for each input. It compares the share of draws below many
    /// limits with the density. It finds a difference of more than about 0.01 in such a share. A correct distribution fails
    /// for fewer than one seed in a million, and the same seed always gives the same answer. The check does not look at the
    /// mean that you supply.
    /// </remarks>
    /// <param name="seed">The seed of the draws.</param>
    /// <exception cref="InvalidOperationException">
    /// There is no draw function, the draws do not match the density, or <see cref="CheckDensity"/> finds a problem.
    /// </exception>
    /// <exception cref="ArithmeticException">A draw is not a value that the support allows.</exception>
    public void CheckDraws(ulong seed)
    {
        CheckFixedInputs();
        if (_draw is null)
        {
            throw new InvalidOperationException(
                $"The distribution '{Name}' has no way to draw. Use CheckDensity to check its density alone.");
        }

        var inputs = Array.ConvertAll(Inputs, input => CompiledModel.Evaluator(input)(0));
        var rng = InferenceStreams.Create(seed, InferenceOperation.Prior, 0, 0);
        var draws = new double[CheckedDraws];
        for (var i = 0; i < draws.Length; i++)
        {
            draws[i] = Draw(inputs, rng);
            if (double.IsNaN(draws[i]))
            {
                throw new ArithmeticException($"The distribution '{Name}' drew a value that is not {Range}, at draw {i}.");
            }
        }

        Array.Sort(draws);
        var allowed = Math.Sqrt(Math.Log(2 / FalseAlarm) / (2 * draws.Length)) + TotalTolerance;
        var count = 0;
        foreach (var (limit, expected) in Shares(draws))
        {
            while (count < draws.Length && draws[count] <= limit)
            {
                count++;
            }

            var actual = (double)count / draws.Length;
            if (Math.Abs(actual - expected) > allowed)
            {
                var value = PosteriorVariable.FromCoordinate(limit, Support.Transform);
                throw new InvalidOperationException($"The draws of '{Name}' do not match its density. A share of {actual:F3} " +
                    $"of the draws is at most {value:G6}, and the density gives {expected:F3}.");
            }
        }
    }

    // Returns the share of the density up to each of many limits on the unconstrained coordinate. Sorted draws add limits
    // where the values are, so that a narrow peak is not missed.
    private List<(double Limit, double Share)> Shares(double[] draws)
    {
        CheckFixedInputs();
        var coordinate = new Expr(Operation.Parameter, 1, owner: new object());
        var log = CompiledModel.Evaluator(LogDensity(coordinate, Support.Values(coordinate)));

        // A position without a density is one that a fit rejects, so it adds nothing. An example is a value that overflows.
        double Density(double u) => log(u) is var value && double.IsNaN(value) ? 0 : Math.Exp(value);

        var shares = new List<(double, double)>();
        double total = 0, error = 0, start = double.NegativeInfinity;
        foreach (var limit in Limits(draws).Append(double.PositiveInfinity))
        {
            // Measure an infinite tail in units of its finite limit, or its start is too far away to tell points apart.
            var tail = double.IsInfinity(start) ? limit : start;
            var part = double.IsFinite(start) && double.IsFinite(limit)
                ? Quadrature.GaussKronrod(Density, start, limit, s_precise)
                : Quadrature.GaussKronrod(x => Density(tail * x) * Math.Abs(tail), 1, double.PositiveInfinity, s_precise);
            if (!double.IsFinite(part.Value))
            {
                throw new InvalidOperationException($"The density of '{Name}' is infinite, or too steep to add up, near " +
                    $"{PosteriorVariable.FromCoordinate(double.IsFinite(limit) ? limit : start, Support.Transform):G6}.");
            }

            total += part.Value;
            error += part.EstimatedAbsoluteError;
            start = limit;
            shares.Add((limit, total));
        }

        if (error > TotalTolerance / 2)
        {
            throw new InvalidOperationException(
                $"The density of '{Name}' cannot be added up precisely enough to check it. The estimate is {total:G6}.");
        }

        // This also refuses a total that is not a number.
        if (!(Math.Abs(total - 1) <= TotalTolerance))
        {
            throw new InvalidOperationException($"The density of '{Name}' adds up to {total:G6} and not to 1. A constant or a " +
                "factor may be wrong, or the check may have missed a narrow peak. Try inputs that give values of ordinary size.");
        }

        shares.RemoveAt(shares.Count - 1);
        return shares;
    }

    private static SortedSet<double> Limits(double[] draws)
    {
        // Steps of 1/4 near zero find a peak that is not too narrow. Powers of two find any scale around zero.
        var limits = new SortedSet<double> { 0 };
        for (var i = 1; i <= 160; i++)
        {
            limits.Add(i / 4.0);
            limits.Add(-i / 4.0);
        }

        for (var i = -60; i <= 60; i++)
        {
            limits.Add(Math.ScaleB(1, i));
            limits.Add(-Math.ScaleB(1, i));
        }

        var first = Array.FindIndex(draws, double.IsFinite);
        if (first < 0)
        {
            return limits;
        }

        for (var i = first; i < draws.Length; i += CheckedDraws / 200)
        {
            limits.Add(draws[i]);
        }

        // A few values in 100,000 lie beyond the smallest and the largest draw. Look for them near those draws first.
        var width = (draws[^1] - draws[first]) / 64;
        limits.Add(draws[^1]);
        for (var i = 0; i <= 12; i++)
        {
            limits.Add(draws[first] - Math.ScaleB(width, i));
            limits.Add(draws[^1] + Math.ScaleB(width, i));
        }

        limits.RemoveWhere(limit => !double.IsFinite(limit));
        return limits;
    }

    private void CheckFixedInputs()
    {
        foreach (var input in Inputs)
        {
            if (input.Length != 1 || !DensityGraph.UsesOnly(input, null, []))
            {
                throw new InvalidOperationException($"To check '{Name}', create it with one fixed number for each input.");
            }
        }
    }
}

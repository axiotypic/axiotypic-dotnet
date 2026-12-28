// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Optimization;

/// <summary>
/// Solves the 154 problems of Alefeld, Potra and Shi (1995) and the 45 of Chandrupatla (1997), as SciPy's test utilities
/// define them. THIRD-PARTY-NOTICES.txt has SciPy's license.
/// </summary>
public sealed class RootFindingProblemTests
{
    // The smallest root other than zero is 1.2e-6. The absolute tolerance therefore adds no more than the relative one.
    private static readonly ScalarSolverOptions s_options = new() { AbsoluteTolerance = 1e-20, RelativeTolerance = 1e-14 };

    private static readonly JsonElement s_problems =
        ReferenceFile.Load("root_finding_problems.json").GetProperty("problems");

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    [Theory]
    [MemberData(nameof(Problems))]
    public void BothMethods_FindThePublishedRoot(string name)
    {
        var problem = ReferenceFile.Find(s_problems, name);
        var lower = problem.GetProperty("lower").GetDouble();
        var upper = problem.GetProperty("upper").GetDouble();
        var root = problem.GetProperty("root").GetDouble();
        var function = Function(
            problem.GetProperty("function").GetString()!, ReferenceFile.Doubles(problem.GetProperty("arguments")));

        // Some mistakes in a function, such as a wrong scale, would leave its root in place.
        CheckValue(lower, "lowerValue");
        CheckValue(upper, "upperValue");

        CheckRoot(RootFinding.Brent(function, lower, upper, s_options));
        CheckRoot(RootFinding.Bisection(function, lower, upper, s_options));

        void CheckValue(double x, string property)
        {
            var expected = problem.GetProperty(property).GetDouble();
            Assert.Equal(expected, function(x), 1e-9 * Math.Abs(expected));
        }

        void CheckRoot(ScalarSolverResult result)
        {
            Assert.Equal(SolverStatus.Converged, result.Status);
            Assert.Equal(function(result.X), result.Value);

            // Near a root of zero, x^19 and x exp(-1/x²) round to exactly zero, so no search can come closer.
            if (root == 0 && result.Value == 0)
            {
                return;
            }

            // Rounding of the function can move its change of sign by a further 2e-14, which the script checks.
            Assert.Equal(root, result.X, s_options.AbsoluteTolerance + (s_options.RelativeTolerance + 2e-14) * Math.Abs(root));
        }
    }

    private static Func<double, double> Function(string name, double[] arguments)
    {
        var n = arguments.Length > 0 ? arguments[0] : 0;
        return name switch
        {
            "aps.01" => x => Math.Sin(x) - x / 2,
            "aps.02" => Poles,
            "aps.03" => x => n * x * Math.Exp(arguments[1] * x),
            "aps.04" => x => Math.Pow(x, n) - arguments[1],
            "aps.05" => x => Math.Sin(x) - 0.5,
            "aps.06" => x => 2 * x * Math.Exp(-n) - 2 * Math.Exp(-n * x) + 1,
            "aps.07" => x => (1 + Math.Pow(1 - n, 2)) * x - Math.Pow(1 - n * x, 2),
            "aps.08" => x => x * x - Math.Pow(1 - x, n),
            "aps.09" => x => (1 + Math.Pow(1 - n, 4)) * x - Math.Pow(1 - n * x, 4),
            "aps.10" => x => Math.Exp(-n * x) * (x - 1) + Math.Pow(x, n),
            "aps.11" => x => (n * x - 1) / ((n - 1) * x),
            "aps.12" => x => Math.Pow(x, 1 / n) - Math.Pow(n, 1 / n),
            "aps.13" or "fun7" => x => x * Math.Exp(-1 / (x * x)),
            "aps.14" => x => n / 20 * (x > 0 ? x / 1.5 + Math.Sin(x) - 1 : -1),
            "aps.15" => x => x < 0 ? -0.859 : x > 0.002 / (1 + n) ? Math.E - 1.859 : Math.Exp((n + 1) * x * 500) - 1.859,
            "fun1" => x => x * x * x - 2 * x - 5,
            "fun2" => x => 1 - 1 / (x * x),
            "fun3" => x => Math.Pow(x - 3, 3),
            "fun4" => x => 6 * Math.Pow(x - 2, 5),
            "fun5" => x => Math.Pow(x, 9),
            "fun6" => x => Math.Pow(x, 19),
            "fun8" => Reaction,
            "fun9" => x => Math.Exp(x) - 2 - 0.01 / (x * x) + 0.000002 / (x * x * x),
            _ => throw new ArgumentException("Unknown function.", nameof(name)),
        };

        static double Poles(double x)
        {
            var sum = 0.0;
            for (var i = 1; i <= 20; i++)
            {
                sum += Math.Pow(2 * i - 5, 2) / Math.Pow(x - i * i, 3);
            }

            return -2 * sum;
        }

        static double Reaction(double x)
        {
            const double Xi = 0.61489;
            var decay = (1 - Xi) * Math.Exp(-x);
            return -3062 * decay / (Xi + decay) - 1013 + 1628 / x;
        }
    }
}

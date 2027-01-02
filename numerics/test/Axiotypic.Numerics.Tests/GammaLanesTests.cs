// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>Functions that take several arguments at once, with neighbors that need another formula.</summary>
public sealed class GammaLanesTests
{
    // Four roundings, as for the scalar corrections.
    private const double Tolerance = 4.0 / (1L << 52);

    // mpmath 1.4.1, 80 digits, at the exact binary inputs. The exponent changes at 0x1.6a09e, just below √2.
    private static readonly (double X, double Log)[] s_logs =
    [
        (2.2250738585072014e-308, -708.3964185322641),
        (1e-100, -230.25850929940458),
        (0.25, -1.3862943611198906),
        (0.5, -0.6931471805599453),
        (0.707106590270996, -0.34657386027537135),
        (0.7071065902709961, -0.3465738602753712),
        (0.9999999999999999, -1.1102230246251565e-16),
        (1, 0),
        (1.0000000000000002, 2.2204460492503128e-16),
        (1.414213180541992, 0.34657332028457394),
        (1.4142131805419922, 0.3465733202845741),
        (1.5, 0.4054651081081644),
        (2, 0.6931471805599453),
        (10, 2.302585092994046),
        (1e100, 230.25850929940458),
        (1.7976931348623157e308, 709.782712893384),
    ];

    // mpmath 1.4.1, 400 digits: ln(1 + µ) and µ - ln(1 + µ).
    private static readonly (double Mu, double Log, double Deviance)[] s_deviances =
    [
        (-0.5, -0.6931471805599453, 0.19314718055994531),
        (-0.49999999999999994, -0.6931471805599452, 0.19314718055994526),
        (-0.3, -0.35667494393873234, 0.056674943938732375),
        (-0.001, -0.0010005003335835335, 5.003335835335002e-07),
        (-1e-9, -1.0000000005000001e-09, 5.000000003333334e-19),
        (-1e-150, -1e-150, 5e-301),
        (1e-150, 1e-150, 5e-301),
        (1e-9, 9.999999995e-10, 4.999999996666667e-19),
        (0.001, 0.0009995003330835331, 4.996669164668332e-07),
        (0.3, 0.26236426446749106, 0.03763573553250894),
        (0.49999999999999994, 0.40546510810816433, 0.0945348918918356),
        (0.5, 0.4054651081081644, 0.09453489189183562),
    ];

    [Fact]
    public void LogarithmsMatchBesideAnyOtherArgument()
    {
        CheckLanes([.. s_logs.Select(c => c.X)], GammaLanes.Log, [.. s_logs.Select(c => c.Log)]);
    }

    [Fact]
    public void CorrectionsMatchBesideAnyOtherArgument()
    {
        double[] z = [.. LogGammaTests.Corrections.Select(c => c.Z)];
        CheckLanes(z, GammaLanes.StirlingError, [.. LogGammaTests.Corrections.Select(c => c.Stirling)]);
        CheckLanes(z, GammaLanes.DigammaRemainder, [.. LogGammaTests.Corrections.Select(c => c.Remainder)]);
    }

    [Fact]
    public void LogarithmsNearOneKeepTheSmallDifferenceFromTheirArgument()
    {
        // Every second argument uses the ratio, and its lane must not change the others.
        (double Mu, double Ratio, double Log, double Deviance)[] cases =
        [
            .. s_deviances.Zip(s_logs, (near, far) => new[]
            {
                (near.Mu, 0, near.Log, near.Deviance),
                (double.NaN, far.X, far.Log, double.NaN),
            }).SelectMany(pair => pair),
        ];
        double[] index = [.. Enumerable.Range(0, cases.Length)];
        CheckLanes(index, i => Evaluate(i).Log, [.. cases.Select(c => c.Log)]);
        CheckLanes(index, i => Vector.ConditionalSelect(Near(i), Evaluate(i).Deviance, Vector<double>.Zero),
            [.. cases.Select(c => double.IsNaN(c.Mu) ? 0 : c.Deviance)]);

        (Vector<double> Log, Vector<double> Deviance) Evaluate(Vector<double> i)
        {
            var log = GammaLanes.LogOnePlus(Take(i, c => c.Mu), Take(i, c => c.Ratio), Near(i), out var deviance);
            return (log, deviance);
        }

        Vector<long> Near(Vector<double> i) =>
            Vector.LessThanOrEqual(Vector.Abs(Take(i, c => c.Mu)), new Vector<double>(0.5));

        Vector<double> Take(
            Vector<double> i, Func<(double Mu, double Ratio, double Log, double Deviance), double> part) =>
            Make(lane => part(cases[(int)i[lane]]));
    }

    // Puts every pair of arguments in every pair of neighboring lanes. A lane must also have the same bits each time.
    private static void CheckLanes(double[] x, Func<Vector<double>, Vector<double>> function, double[] expected)
    {
        Assert.SkipUnless(GammaLanes.IsHardwareAccelerated, "The vector functions need fused multiply-add.");
        var alone = new double[x.Length];
        for (var i = 0; i < x.Length; i++)
        {
            alone[i] = function(new Vector<double>(x[i]))[0];
            Assert.Equal(expected[i], alone[i], Tolerance * Math.Abs(expected[i]));
        }

        for (var i = 0; i < x.Length; i++)
        {
            for (var step = 1; step < x.Length; step++)
            {
                var results = function(Make(lane => x[(i + (lane * step)) % x.Length]));
                for (var lane = 0; lane < Vector<double>.Count; lane++)
                {
                    Assert.Equal(alone[(i + (lane * step)) % x.Length], results[lane]);
                }
            }
        }
    }

    private static Vector<double> Make(Func<int, double> value) =>
        new([.. Enumerable.Range(0, Vector<double>.Count).Select(value)]);
}

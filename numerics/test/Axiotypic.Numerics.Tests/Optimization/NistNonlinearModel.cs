// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Optimization;

/// <summary>One NIST StRD nonlinear regression problem in its published parameterisation.</summary>
internal sealed class NistNonlinearModel
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("nist_nonlinear.json").GetProperty("cases");
    private readonly string _name;
    private readonly double[] _x;
    private readonly double[] _y;

    public NistNonlinearModel(string name)
    {
        var entry = ReferenceFile.Find(s_cases, name);
        _name = name;
        _x = ReferenceFile.Doubles(entry.GetProperty("x"));
        _y = ReferenceFile.Doubles(entry.GetProperty("y"));
        if (name == "Nelson")
        {
            // The response in the data file is untransformed. The model fits log(y).
            for (var i = 0; i < _y.Length; i++)
            {
                _y[i] = Math.Log(_y[i]);
            }
        }

        FirstStart = ReferenceFile.Doubles(entry.GetProperty("start1"));
        SecondStart = ReferenceFile.Doubles(entry.GetProperty("start2"));
        Parameters = ReferenceFile.Doubles(entry.GetProperty("parameters"));
        StandardErrors = ReferenceFile.Doubles(entry.GetProperty("standardErrors"));
        Sigma = entry.GetProperty("sigma").GetDouble();
        DegreesOfFreedom = entry.GetProperty("df").GetInt32();
        ResidualSumOfSquares = entry.GetProperty("residualSS").GetDouble();
    }

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);

    public double[] FirstStart { get; }
    public double[] SecondStart { get; }
    public double[] Parameters { get; }
    public double[] StandardErrors { get; }
    public double Sigma { get; }
    public int DegreesOfFreedom { get; }
    public double ResidualSumOfSquares { get; }
    public int Observations => _y.Length;

    public void Evaluate(ReadOnlySpan<double> point, Span<double> residuals, Span<double> jacobian)
    {
        for (var i = 0; i < Observations; i++)
        {
            var row = jacobian.Slice(i * point.Length, point.Length);
            residuals[i] = Predict(point, i, row) - _y[i];
        }
    }

    // One prediction and its partial derivatives. Parameters follow the NIST order,
    // even where two data sets use different orderings for sums of exponentials.
    private double Predict(ReadOnlySpan<double> p, int i, Span<double> d)
    {
        var x = _x[i];
        switch (_name)
        {
            case "Misra1a":
            case "BoxBOD":
                var decay = Math.Exp(-p[1] * x);
                d[0] = 1 - decay;
                d[1] = p[0] * x * decay;
                return p[0] * d[0];

            case "Misra1b":
                var reciprocal = 1 / (1 + p[1] * x / 2);
                d[0] = 1 - reciprocal * reciprocal;
                d[1] = p[0] * x * reciprocal * reciprocal * reciprocal;
                return p[0] * d[0];

            case "Misra1c":
                var inverseRoot = 1 / Math.Sqrt(1 + 2 * p[1] * x);
                d[0] = 1 - inverseRoot;
                d[1] = p[0] * x * inverseRoot * inverseRoot * inverseRoot;
                return p[0] * d[0];

            case "Misra1d":
                var divisor = 1 + p[1] * x;
                d[0] = p[1] * x / divisor;
                d[1] = p[0] * x / (divisor * divisor);
                return p[0] * d[0];

            case "Chwirut1":
            case "Chwirut2":
                var denominator = p[1] + p[2] * x;
                var attenuation = Math.Exp(-p[0] * x) / denominator;
                d[0] = -x * attenuation;
                d[1] = -attenuation / denominator;
                d[2] = x * d[1];
                return attenuation;

            case "Gauss1":
            case "Gauss2":
            case "Gauss3":
                d[0] = Math.Exp(-p[1] * x);
                d[1] = -x * p[0] * d[0];
                return p[0] * d[0] + Peak(p[2..], x, d[2..]) + Peak(p[5..], x, d[5..]);

            case "Lanczos1":
            case "Lanczos2":
            case "Lanczos3":
                var sum = 0.0;
                for (var j = 0; j < p.Length; j += 2)
                {
                    d[j] = Math.Exp(-p[j + 1] * x);
                    d[j + 1] = -x * p[j] * d[j];
                    sum += p[j] * d[j];
                }

                return sum;

            case "DanWood":
                d[0] = Math.Pow(x, p[1]);
                d[1] = p[0] * d[0] * Math.Log(x);
                return p[0] * d[0];

            case "Kirby2":
            case "Hahn1":
            case "Thurber":
                return Rational(p, x, d);

            case "Nelson":
                var time = _x[2 * i];
                var temperature = _x[2 * i + 1];
                d[0] = 1;
                d[1] = -time * Math.Exp(-p[2] * temperature);
                d[2] = -p[1] * temperature * d[1];
                return p[0] + p[1] * d[1];

            case "MGH17":
                d[0] = 1;
                d[1] = Math.Exp(-x * p[3]);
                d[2] = Math.Exp(-x * p[4]);
                d[3] = -x * p[1] * d[1];
                d[4] = -x * p[2] * d[2];
                return p[0] + p[1] * d[1] + p[2] * d[2];

            case "Roszman1":
                var offset = x - p[3];
                var factor = -1 / (Math.PI * (offset * offset + p[2] * p[2]));
                d[0] = 1;
                d[1] = -x;
                d[2] = offset * factor;
                d[3] = p[2] * factor;
                return p[0] - p[1] * x - Math.Atan(p[2] / offset) / Math.PI;

            case "ENSO":
                d[0] = 1;
                (d[2], d[1]) = Math.SinCos(Math.Tau * x / 12);
                return p[0] + p[1] * d[1] + p[2] * d[2]
                    + Harmonic(p[3..], x, d[3..]) + Harmonic(p[6..], x, d[6..]);

            case "MGH09":
                var bottom = x * (x + p[2]) + p[3];
                d[0] = x * (x + p[1]) / bottom;
                d[1] = p[0] * x / bottom;
                d[3] = -p[0] * d[0] / bottom;
                d[2] = x * d[3];
                return p[0] * d[0];

            case "MGH10":
                var shifted = x + p[2];
                d[0] = Math.Exp(p[1] / shifted);
                d[1] = p[0] * d[0] / shifted;
                d[2] = -d[1] * p[1] / shifted;
                return p[0] * d[0];

            case "Rat42":
            case "Rat43":
                var shape = p.Length == 3 ? 1 : p[3];
                var z = p[1] - p[2] * x;
                var tail = Math.Exp(-Math.Abs(z));
                var logDenominator = Math.Max(0, z) + Math.Log(1 + tail);
                d[0] = Math.Exp(-logDenominator / shape);
                var response = p[0] * d[0];
                d[1] = -response * (z >= 0 ? 1 : tail) / ((1 + tail) * shape);
                d[2] = -x * d[1];
                if (p.Length == 4)
                {
                    d[3] = response * logDenominator / (shape * shape);
                }

                return response;

            case "Eckerle4":
                var distance = (x - p[2]) / p[1];
                d[0] = Math.Exp(-0.5 * distance * distance) / p[1];
                d[1] = p[0] * d[0] * (distance * distance - 1) / p[1];
                d[2] = p[0] * d[0] * distance / p[1];
                return p[0] * d[0];

            case "Bennett5":
                var argument = p[1] + x;
                d[0] = Math.Pow(argument, -1 / p[2]);
                d[1] = -p[0] * d[0] / (p[2] * argument);
                d[2] = p[0] * d[0] * Math.Log(argument) / (p[2] * p[2]);
                return p[0] * d[0];

            default:
                throw new InvalidOperationException(_name);
        }
    }

    private static double Peak(ReadOnlySpan<double> p, double x, Span<double> d)
    {
        var t = (x - p[1]) / p[2];
        d[0] = Math.Exp(-t * t);
        d[1] = 2 * p[0] * d[0] * t / p[2];
        d[2] = t * d[1];
        return p[0] * d[0];
    }

    private static double Harmonic(ReadOnlySpan<double> p, double x, Span<double> d)
    {
        var angle = Math.Tau * x / p[0];
        (d[2], d[1]) = Math.SinCos(angle);
        d[0] = (p[1] * d[2] - p[2] * d[1]) * angle / p[0];
        return p[1] * d[1] + p[2] * d[2];
    }

    private static double Rational(ReadOnlySpan<double> p, double x, Span<double> d)
    {
        // Both polynomials have the same degree. The denominator has constant term one.
        var degree = p.Length / 2;
        var top = p[degree];
        var bottom = p[^1];
        for (var k = degree - 1; k >= 0; k--)
        {
            top = top * x + p[k];
            bottom = bottom * x + (k == 0 ? 1 : p[degree + k]);
        }

        var value = top / bottom;
        d[0] = 1 / bottom;
        for (var k = 1; k <= degree; k++)
        {
            d[k] = x * d[k - 1];
            d[degree + k] = -value * d[k];
        }

        return value;
    }
}

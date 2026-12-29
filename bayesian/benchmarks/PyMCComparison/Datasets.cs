// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

// Both libraries read these values from one file, so a rounded or reordered input cannot separate them. Six decimals
// make the values the same on every machine, where the last digits of Math.Sin and Math.Log can differ.
internal static class Datasets
{
    // Mean 1 and variance 1/3, which makes the visits negative binomial with precision 3.
    private static readonly GammaDistribution s_gamma = new(3, 3);

    internal static Dictionary<string, object> Create(string directory)
    {
        var radon = Read(directory, "radon.json");
        return new()
        {
            ["schools"] = new
            {
                y = new double[] { 28, 8, -3, 7, -1, 1, 18, 12 },
                sigma = new double[] { 15, 10, 16, 11, 9, 11, 10, 18 },
            },
            ["radon"] = new
            {
                county = radon.GetProperty("county"),
                floor = radon.GetProperty("floor"),
                y = radon.GetProperty("logRadon"),
            },
            ["logistic"] = Logistic(),
            ["items"] = Items(),
            ["visits"] = Visits(),
            ["growth"] = Growth(),
            ["curve"] = Curve(),
            ["volatility"] = new { y = Read(directory, "returns.json").GetProperty("percent") },
        };
    }

    private static JsonElement Read(string directory, string name) =>
        JsonElement.Parse(File.ReadAllText(Path.Combine(directory, name)));

    // 10,000 yes or no outcomes and 20 predictors. Neighboring predictors have correlation 0.5.
    private static object Logistic()
    {
        const int Rows = 10_000;
        const int Predictors = 20;
        var random = new Philox(501);
        var x = new double[Rows][];
        var y = new int[Rows];
        for (var i = 0; i < Rows; i++)
        {
            x[i] = new double[Predictors + 1];
            x[i][0] = 1;
            var eta = -0.5;
            for (var j = 1; j <= Predictors; j++)
            {
                var fresh = NormalDistribution.Standard.Sample(random);
                x[i][j] = Math.Round(j == 1 ? fresh : (0.5 * x[i][j - 1]) + (Math.Sqrt(0.75) * fresh), 6);
                eta += x[i][j] * (j % 2 == 0 ? 0.3 : -0.2) / Math.Sqrt(j);
            }

            y[i] = random.NextDouble() < Share(eta) ? 1 : 0;
        }

        return new { x, y };
    }

    // 400 pupils answer the same 25 test items.
    private static object Items()
    {
        const int Pupils = 400;
        const int Questions = 25;
        var random = new Philox(502);
        var ability = Normals(random, Pupils, 1.1);
        var difficulty = Normals(random, Questions, 0.8);
        var pupil = new List<int>();
        var item = new List<int>();
        var y = new List<int>();
        for (var i = 0; i < Pupils; i++)
        {
            for (var j = 0; j < Questions; j++)
            {
                pupil.Add(i);
                item.Add(j);
                y.Add(random.NextDouble() < Share(0.4 + ability[i] - difficulty[j]) ? 1 : 0);
            }
        }

        return new { pupil, item, y, pupils = Pupils, items = Questions };
    }

    // Monthly visits to 40 clinics over 50 months. The counts vary more than a Poisson.
    private static object Visits()
    {
        const int Clinics = 40;
        const int Months = 50;
        var random = new Philox(503);
        var level = Normals(random, Clinics, 0.5);
        double[] effect = [0.25, -0.15, 0.1, 0.0];
        var clinic = new List<int>();
        var x = new List<double[]>();
        var y = new List<int>();
        for (var i = 0; i < Clinics; i++)
        {
            for (var t = 0; t < Months; t++)
            {
                var row = Normals(random, effect.Length, 1);
                var log = 1.8 + level[i];
                for (var j = 0; j < row.Length; j++)
                {
                    log += effect[j] * row[j];
                }

                clinic.Add(i);
                x.Add(row);
                y.Add(random.NextPoisson(Math.Exp(log) * s_gamma.Sample(random)));
            }
        }

        return new { clinic, x, y, clinics = Clinics };
    }

    // Vocabulary scores out of 60 for 300 children, like the GrowthCurve sample.
    private static object Growth()
    {
        const int Children = 300;
        const int Words = 60;
        var random = new Philox(504);
        var age = new double[Children];
        var score = new int[Children];
        for (var i = 0; i < Children; i++)
        {
            age[i] = 24 + Math.Floor(73 * random.NextDouble());
            var months = age[i] - 24;
            var share = Share(-3 + (0.065 * months) + (0.6 * Math.Sin(months / 14)));
            for (var n = 0; n < Words; n++)
            {
                // An urn gives beta-binomial counts with a concentration of 12.
                score[i] += random.NextDouble() < ((share * 12) + score[i]) / (12 + n) ? 1 : 0;
            }
        }

        return new { age, score, words = Words };
    }

    // 200 noisy readings of a smooth curve.
    private static object Curve()
    {
        const int Readings = 200;
        var random = new Philox(505);
        var x = new double[Readings];
        var y = new double[Readings];
        for (var i = 0; i < Readings; i++)
        {
            x[i] = Math.Round(10 * (i + random.NextDouble()) / Readings, 6);
            y[i] = Math.Round(Math.Sin(1.3 * x[i]) + (0.5 * Math.Cos(2.9 * x[i]))
                + (0.3 * NormalDistribution.Standard.Sample(random)), 6);
        }

        return new { x, y };
    }

    private static double Share(double logit) => 1 / (1 + Math.Exp(-logit));

    private static double[] Normals(Philox random, int count, double scale) =>
        [.. Enumerable.Range(0, count).Select(_ => Math.Round(scale * NormalDistribution.Standard.Sample(random), 6))];
}

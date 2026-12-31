// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace RefitTest;

/// <summary>A published model. Without a simulator, <see cref="Model.Simulate"/> makes the new data.</summary>
internal sealed record Source(string Name, Func<double[], Model> Build, Func<JointDraw, int, Philox, double[]>? Make = null);

/// <summary>Published data. Only data that an article generates at random depend on the seed.</summary>
internal sealed record Observed(string Name, Func<int, double[]> Y);

/// <summary>A model and a dataset. Own data are the ones that the source gives to this model.</summary>
internal sealed record Pair(string Set, Source Model, Observed Data);

/// <summary>Models and data from posteriordb and from Yao, Vehtari and Gelman (2022), https://arxiv.org/abs/2006.12335.</summary>
internal sealed class Published(string folder)
{
    static double Z(IRandomSource r) => NormalDistribution.Standard.Sample(r);
    static double[] Fill(int n, Func<int, double> f) => [.. Enumerable.Range(0, n).Select(f)];
    static double Cauchy(IRandomSource r) => Math.Tan(Math.PI * (r.NextDouble() - 0.5));

    // Stan's default for a positive parameter without a prior: flat on the value, sampled on the log scale.
    static Expr FlatScale(Model m, string name, Dimension? d = null)
    {
        var log = m.FreeParameter("log_" + name, d);
        m.AddLogDensity(Sum(log));
        return m.Deterministic(name, Exp(log), d);
    }

    // Stan's ordered vector: the first value and the logarithms of the gaps.
    static Expr[] Ordered(Model m, int k)
    {
        var low = m.FreeParameter("low");
        var logGap = m.FreeParameter("log_gap", new Dimension("gap", k - 1));
        m.AddLogDensity(Sum(logGap));
        var mu = new Expr[k];
        mu[0] = low;
        for (var i = 1; i < k; i++)
        {
            mu[i] = mu[i - 1] + Exp(logGap[i - 1]);
        }

        m.Deterministic("mu", Concat(mu), new Dimension("component", k));
        return mu;
    }

    // A uniform simplex by breaking a stick, as Stan does.
    static Expr[] Simplex(Model m, string name, int k)
    {
        var p = new Expr[k];
        Expr rest = 1.0;
        for (var i = 0; i < k - 1; i++)
        {
            var share = m.Parameter($"{name}_cut{i}", new Beta(1, k - 1 - i));
            p[i] = rest * share;
            rest *= 1 - share;
        }

        p[k - 1] = rest;
        m.Deterministic(name, Concat(p), new Dimension(name + "_part", k));
        return p;
    }

    static int Pick(IReadOnlyList<double> p, Philox r)
    {
        var u = r.NextDouble();
        for (var i = 0; i < p.Count - 1; i++)
        {
            if ((u -= p[i]) < 0)
            {
                return i;
            }
        }

        return p.Count - 1;
    }

    static double[] Values(JointDraw d, string name, int k) => Fill(k, i => d[name, i]);

    // ---- posteriordb models for one series y ----

    static Model ArK(double[] y)
    {
        const int K = 5;
        var m = new Model();
        var mean = m.Parameter("alpha", new Normal(0, 10)) + 0 * Expr.Constant(y.AsSpan(K..));
        var beta = m.Parameter("beta", new Normal(0, 10), new Dimension("lag", K));
        for (var k = 0; k < K; k++)
        {
            mean += beta[k] * Expr.Constant(y.AsSpan((K - 1 - k)..^(k + 1)));
        }

        m.Observe("y", new Normal(mean, m.Parameter("sigma", new HalfStudentT(1, 2.5))), y.AsSpan(K..));
        return m;
    }

    // The first five values have no model. New data keep zero there, near the published start.
    static double[] ArKMake(JointDraw d, int n, Philox r)
    {
        var y = new double[n];
        for (var t = 5; t < n; t++)
        {
            y[t] = d["alpha"] + Enumerable.Range(0, 5).Sum(k => d["beta", k] * y[t - 1 - k]) + d["sigma"] * Z(r);
        }

        return y;
    }

    static Model Arma(double[] y)
    {
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 10));
        var phi = m.Parameter("phi", new Normal(0, 2));
        var theta = m.Parameter("theta", new Normal(0, 2));
        var sigma = m.Parameter("sigma", new HalfStudentT(1, 2.5));
        var err = new Expr[y.Length];
        err[0] = y[0] - (mu + phi * mu);
        for (var t = 1; t < y.Length; t++)
        {
            err[t] = y[t] - (mu + phi * y[t - 1] + theta * err[t - 1]);
        }

        m.AddLogDensity(Sum(new Normal(Concat(err), sigma).LogDensities(new double[y.Length])));
        return m;
    }

    static double[] ArmaMake(JointDraw d, int n, Philox r)
    {
        double[] y = new double[n];
        double err = d["sigma"] * Z(r);
        y[0] = d["mu"] * (1 + d["phi"]) + err;
        for (var t = 1; t < n; t++)
        {
            var next = d["sigma"] * Z(r);
            y[t] = d["mu"] + d["phi"] * y[t - 1] + d["theta"] * err + next;
            err = next;
        }

        return y;
    }

    // The source gives the first standard deviation, 0.5, with the data.
    static Model Garch(double[] y)
    {
        var m = new Model();
        var mu = m.FreeParameter("mu");
        var alpha0 = FlatScale(m, "alpha0");
        var alpha1 = m.Parameter("alpha1", new Uniform(0, 1));
        var share = m.Parameter("share", new Uniform(0, 1));
        var beta1 = m.Deterministic("beta1", share * (1 - alpha1));
        m.AddLogDensity(Log(1 - alpha1));
        var variance = new Expr[y.Length];
        variance[0] = 0.25 + 0 * mu;
        for (var t = 1; t < y.Length; t++)
        {
            var gap = y[t - 1] - mu;
            variance[t] = alpha0 + alpha1 * gap * gap + beta1 * variance[t - 1];
        }

        m.AddLogDensity(Sum(new Normal(mu, Sqrt(Concat(variance))).LogDensities(y)));
        return m;
    }

    static double[] GarchMake(JointDraw d, int n, Philox r)
    {
        var y = new double[n];
        var variance = 0.25;
        for (var t = 0; t < n; t++)
        {
            y[t] = d["mu"] + Math.Sqrt(variance) * Z(r);
            var gap = y[t] - d["mu"];
            variance = d["alpha0"] + d["alpha1"] * gap * gap + d["beta1"] * variance;
        }

        return y;
    }

    static Expr Forward(double[] y, Expr[] start, Expr[][] move, Expr[] mu, Expr[] sigma)
    {
        var k = mu.Length;
        Expr[] rows = [.. Enumerable.Range(0, k).Select(j => new Normal(mu[j], sigma[j]).LogDensities(y))];
        var into = Enumerable.Range(0, k).Select(j => Concat([.. Enumerable.Range(0, k).Select(i => Log(move[i][j]))])).ToArray();
        var at = Concat([.. Enumerable.Range(0, k).Select(j => start[j] + rows[j][0])]);
        for (var t = 1; t < y.Length; t++)
        {
            at = Concat([.. Enumerable.Range(0, k).Select(j => LogSumExp(at + into[j]) + rows[j][t])]);
        }

        return LogSumExp(at);
    }

    static Model HmmExample(double[] y)
    {
        var m = new Model();
        Expr[][] move = [Simplex(m, "theta1", 2), Simplex(m, "theta2", 2)];
        var logs = m.FreeParameter("log_mu", new Dimension("gap", 2));
        m.AddLogDensity(Sum(logs));
        Expr low = Exp(logs[0]), high = low + Exp(logs[1]);
        m.Deterministic("mu", Concat(low, high), new Dimension("component", 2));
        m.AddLogDensity(-0.5 * (low - 3) * (low - 3) - 0.5 * (high - 10) * (high - 10));
        m.AddLogDensity(Forward(y, [0.0, 0.0], move, [low, high], [1.0, 1.0]));
        return m;
    }

    static double[] Chain(int n, Philox r, IReadOnlyList<double> start, double[][] move, double[] mu, double[] sigma)
    {
        var state = Pick(start, r);
        return Fill(n, t =>
        {
            state = t == 0 ? state : Pick(move[state], r);
            return mu[state] + sigma[state] * Z(r);
        });
    }

    static double[] HmmExampleMake(JointDraw d, int n, Philox r) =>
        Chain(n, r, [0.5, 0.5], [Values(d, "theta1", 2), Values(d, "theta2", 2)], Values(d, "mu", 2), [1, 1]);

    static Model HmmGaussian(double[] y)
    {
        const int K = 3;
        var m = new Model();
        var start = Simplex(m, "pi1", K).Select(p => Log(p)).ToArray();
        Expr[][] move = [.. Enumerable.Range(0, K).Select(i => Simplex(m, $"A{i}", K))];
        var mu = Ordered(m, K);
        var sigma = FlatScale(m, "sigma", new Dimension("state", K));
        m.AddLogDensity(Forward(y, start, move, mu, [sigma[0], sigma[1], sigma[2]]));
        return m;
    }

    static double[] HmmGaussianMake(JointDraw d, int n, Philox r) =>
        Chain(n, r, Values(d, "pi1", 3), [Values(d, "A0", 3), Values(d, "A1", 3), Values(d, "A2", 3)], Values(d, "mu", 3), Values(d, "sigma", 3));

    static Model TwoNormals(double[] y, bool ordered)
    {
        var m = new Model();
        Expr[] mu;
        if (ordered)
        {
            mu = Ordered(m, 2);
            m.AddLogDensity((mu[0] * mu[0] + mu[1] * mu[1]) / -8);
        }
        else
        {
            var both = m.Parameter("mu", new Normal(0, 2), new Dimension("component", 2));
            mu = [both[0], both[1]];
        }

        var sigma = m.Parameter("sigma", new HalfNormal(2), new Dimension("scale", 2));
        var theta = m.Parameter("theta", new Beta(5, 5));
        m.AddLogDensity(Sum(LogAddExp(Log(theta) + new Normal(mu[0], sigma[0]).LogDensities(y), Log(1 - theta) + new Normal(mu[1], sigma[1]).LogDensities(y))));
        return m;
    }

    static double[] TwoNormalsMake(JointDraw d, int n, Philox r) => Fill(n, _ =>
    {
        var k = r.NextDouble() < d["theta"] ? 0 : 1;
        return d["mu", k] + d["sigma", k] * Z(r);
    });

    static Model KnownScale(double[] y)
    {
        var m = new Model();
        var theta = m.Parameter("theta", new Uniform(0, 1));
        var mu = m.Parameter("mu", new Normal(0, 10), new Dimension("component", 2));
        m.AddLogDensity(Sum(LogAddExp(Log(theta) + new Normal(mu[0], 1).LogDensities(y), Log(1 - theta) + new Normal(mu[1], 1).LogDensities(y))));
        return m;
    }

    static double[] KnownScaleMake(JointDraw d, int n, Philox r) => Fill(n, _ => d["mu", r.NextDouble() < d["theta"] ? 0 : 1] + Z(r));

    static Model FiveNormals(double[] y)
    {
        const int K = 5;
        var m = new Model();
        var theta = Simplex(m, "theta", K);
        var mu = m.Parameter("mu", new Normal(0, 10), new Dimension("component", K));
        var sigma = m.Parameter("sigma", new Uniform(0, 10), new Dimension("scale", K));
        var parts = Enumerable.Range(0, K).Select(k => Log(theta[k]) + new Normal(mu[k], sigma[k]).LogDensities(y));
        m.AddLogDensity(Sum(parts.Aggregate(LogAddExp)));
        return m;
    }

    static double[] FiveNormalsMake(JointDraw d, int n, Philox r)
    {
        var theta = Values(d, "theta", 5);
        return Fill(n, _ =>
        {
            var k = Pick(theta, r);
            return d["mu", k] + d["sigma", k] * Z(r);
        });
    }

    // ---- posteriordb models with two published forms ----

    static Expr Effects(Model m, string name, Expr mean, Expr scale, Dimension d, bool centered) => centered
        ? m.Parameter(name, new Normal(mean, scale), d)
        : m.Deterministic(name, mean + scale * m.Parameter(name + "_raw", new Normal(0, 1), d), d);

    static Model EightSchools(double[] y, double[] sigma, bool centered)
    {
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 5));
        var tau = m.Parameter("tau", new HalfStudentT(1, 5));
        m.Observe("y", new Normal(Effects(m, "theta", mu, tau, new Dimension("school", y.Length), centered), Expr.Constant(sigma)), y);
        return m;
    }

    static Model Radon(double[] y, JsonElement d, string kind, bool centered)
    {
        int[] county = [.. Doubles(d, "county_idx").Select(c => (int)c - 1)];
        var floor = Expr.Constant(Doubles(d, "floor_measure"));
        var counties = new Dimension("county", d.GetProperty("J").GetInt32());
        var m = new Model();
        var sigma = m.Parameter("sigma_y", new HalfNormal(1));
        Expr mean;
        if (kind == "slope")
        {
            mean = m.Parameter("alpha", new Normal(0, 10)) + Varying("beta") * floor;
        }
        else
        {
            mean = Varying("alpha");
            mean = kind switch
            {
                "intercept" => mean + floor * m.Parameter("beta", new Normal(0, 10)),
                "both" => mean + floor * Varying("beta"),
                "hierarchical" => mean + Expr.Constant(Doubles(d, "log_uppm")) * m.Parameter("beta1", new Normal(0, 10)) + floor * m.Parameter("beta2", new Normal(0, 10)),
                _ => mean,
            };
        }

        m.Observe("y", new Normal(mean, sigma), y);
        return m;

        Expr Varying(string name) => Effects(m, name, m.Parameter("mu_" + name, new Normal(0, 10)), m.Parameter("sigma_" + name, new HalfNormal(1)), counties, centered)[county];
    }

    // The centered form of the source takes the mean of the effects away from each one. The other form does not.
    static Model Seeds(double[] y, JsonElement d, bool centered)
    {
        double[] x1 = Doubles(d, "x1"), x2 = Doubles(d, "x2");
        var m = new Model();
        Expr Slope(string name) => m.Parameter(name, new Normal(0, 1));
        var sigma = m.Parameter("sigma", new HalfStudentT(1, 1));
        var c = m.Parameter("c", new Normal(0, sigma), new Dimension("plate", y.Length));
        var b = centered ? c - Sum(c) / y.Length : c;
        var eta = Slope("alpha0") + Slope("alpha1") * Expr.Constant(x1) + Slope("alpha2") * Expr.Constant(x2) + Slope("alpha12") * Expr.Constant(Fill(y.Length, i => x1[i] * x2[i])) + b;
        m.Observe("y", new Binomial(Logistic(eta)), Response.Binomial([.. y.Select(v => (int)v)], [.. Doubles(d, "N").Select(v => (int)v)]));
        return m;
    }

    // Flat priors on the coefficients. The other form of the source takes the means from the predictors first.
    static Model Interaction(double[] y, double[] x1, double[] x2, bool centered, bool flatScale)
    {
        if (centered)
        {
            double a = x1.Average(), b = x2.Average();
            x1 = Fill(y.Length, i => x1[i] - a);
            x2 = Fill(y.Length, i => x2[i] - b);
        }

        var both = Fill(y.Length, i => x1[i] * x2[i]);
        var m = new Model();
        var beta = m.FreeParameter("beta", new Dimension("coefficient", 4));
        var sigma = flatScale ? FlatScale(m, "sigma") : m.Parameter("sigma", new HalfStudentT(1, 2.5));
        m.Observe("y", new Normal(beta[0] + beta[1] * Expr.Constant(x1) + beta[2] * Expr.Constant(x2) + beta[3] * Expr.Constant(both), sigma), y);
        return m;
    }

    // ---- posteriordb models for one predictor x and one outcome y ----

    static Model Dugongs(double[] y, double[] x)
    {
        var m = new Model();
        var alpha = m.Parameter("alpha", new Normal(0, 1000));
        var beta = m.Parameter("beta", new Normal(0, 1000));
        var lambda = m.Parameter("lambda", new Uniform(0.5, 1));
        var tau = m.Parameter("tau", new Gamma(0.0001, 0.0001));
        m.Observe("y", new Normal(alpha - beta * Exp(Log(lambda) * Expr.Constant(x)), 1 / Sqrt(tau)), y);
        return m;
    }

    static Model GaussianCurve(double[] y, double[] x)
    {
        var m = new Model();
        var rho = m.Parameter("rho", new Gamma(25, 4));
        var alpha = m.Parameter("alpha", new HalfNormal(2));
        m.ObserveGaussianProcess("y", x, y, rho, alpha * alpha, noiseVariance: m.Parameter("sigma", new HalfNormal(1)));
        return m;
    }

    // Normal priors of the source: the intercept around the mean of its own data, and a slope of about 1/30.
    static Model Kilpisjarvi(double[] y, double[] x)
    {
        var m = new Model();
        m.Observe("y", new Normal(m.Parameter("alpha", new Normal(9.31290322580645, 100)) + m.Parameter("beta", new Normal(0, 0.0333333333333333)) * Expr.Constant(x),
            FlatScale(m, "sigma")), y);
        return m;
    }

    // ---- Gelman and colleagues, Bayesian Workflow: a page of common failures and their repairs ----
    // https://avehtari.github.io/Bayesian-Workflow/problems/problems.html

    static readonly double[] s_ten = [.. Sorted(10, 6_300_000)];
    static readonly double[] s_thousand = [.. Sorted(1000, 6_300_001)];
    static readonly double[] s_twenty = [.. Sorted(20, 6_300_002)];

    static double[] Sorted(int n, ulong seed)
    {
        var r = new Philox(seed);
        return [.. Fill(n, _ => Z(r)).Order()];
    }

    // Sections 2, 3 and 9: the predictor separates the outcomes.
    static Model Separated(double[] y, string prior)
    {
        var m = new Model();
        Expr Coefficient(string name) => prior switch
        {
            "flat" => m.FreeParameter(name),
            "cauchy" => m.Parameter(name, new StudentT(1, 0, 10)),
            _ => m.Parameter(name, new Normal(0, 1)),
        };
        var eta = Coefficient("alpha") + Coefficient("beta") * Expr.Constant(s_ten);
        if (prior == "unused")
        {
            _ = m.FreeParameter("gamma");
        }

        m.Observe("y", new Binomial(Logistic(eta)), Response.Bernoulli([.. y.Select(v => (int)v)]));
        return m;
    }

    // Section 4: an intercept and a column of ones.
    static Model Competing(double[] y, bool both)
    {
        var m = new Model();
        var eta = m.Parameter("alpha", new Normal(0, 10)) + m.Parameter("beta2", new Normal(0, 10)) * Expr.Constant(s_thousand);
        if (both)
        {
            eta += m.Parameter("beta1", new Normal(0, 10));
        }

        m.Observe("y", new Binomial(Logistic(eta)), Response.Bernoulli([.. y.Select(v => (int)v)]));
        return m;
    }

    // Section 5: a year that is not centered.
    static Model Year(double[] y, double[] x, bool centered)
    {
        var mean = centered ? x.Average() : 0;
        var m = new Model();
        m.Observe("y", new Normal(m.Parameter("alpha", new Normal(0, 100)) + m.Parameter("beta", new Normal(0, 100)) * Expr.Constant([.. x.Select(v => v - mean)]),
            m.Parameter("sigma", new HalfNormal(1))), y);
        return m;
    }

    // Section 8: a predictor in the thousands, so most starting points are far away.
    static Model FarStarts(double[] y, double unit)
    {
        var m = new Model();
        var eta = m.Parameter("alpha", new Normal(0, 10)) + m.Parameter("beta", new Normal(0, 10)) * Expr.Constant([.. s_twenty.Select(v => v * unit)]);
        m.Observe("y", new Poisson(Exp(eta)), Response.Poisson([.. y.Select(v => (int)v)]));
        return m;
    }

    // ---- Yao, Vehtari and Gelman ----

    // Section 3, example iii: a flat prior and one center for data that have two.
    static Model OneCenter(double[] y)
    {
        var m = new Model();
        m.Observe("y", new StudentT(1, m.FreeParameter("mu"), 1), y);
        return m;
    }

    static double[] Centers(int seed, double other)
    {
        var r = new Philox((ulong)(6_000_000 + seed));
        return Fill(100, i => (i < 50 ? 10 : other) + Cauchy(r));
    }

    // Section 6.2: normal noise for data with outliers. The inputs do not depend on the seed, so new data keep them.
    static readonly double[] s_inputs = Inputs();

    static double[] Inputs()
    {
        var r = new Philox(6_100_000);
        return Fill(100, _ => Z(r));
    }

    static Model Curve(double[] y)
    {
        var m = new Model();
        Expr Scale(string name) => m.Parameter(name, new HalfStudentT(1, 3));
        Expr alpha = Scale("alpha"), sigma = Scale("sigma");
        m.ObserveGaussianProcess("y", s_inputs, y, Scale("rho"), alpha * alpha, noiseVariance: sigma * sigma);
        return m;
    }

    static double[] Neal(int seed, double outliers)
    {
        var r = new Philox((ulong)(6_200_000 + seed));
        return Fill(100, i =>
        {
            var x = s_inputs[i];
            return 0.3 + 0.4 * x + 0.5 * Math.Sin(2.7 * x) + 1.1 / (1 + x * x) + (r.NextDouble() < outliers ? 1 : 0.1) * Z(r);
        });
    }

    // ---- What to fit ----

    JsonElement Load(string name)
    {
        using var zip = ZipFile.OpenRead(Path.Combine(folder, "posterior_database", "data", "data", name + ".json.zip"));
        using var stream = zip.Entries.Single(e => e.Name == name + ".json").Open();
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }

    static double[] Doubles(JsonElement d, string name) => [.. d.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())];

    internal IEnumerable<Pair> Pairs()
    {
        // Every posteriordb model whose only measurements are one series y, with every such dataset.
        (Source Model, string Data)[] series =
        [
            (new("arK", ArK, ArKMake), "arK"), (new("arma11", Arma, ArmaMake), "arma"), (new("garch11", Garch, GarchMake), "garch"),
            (new("hmm_example", HmmExample, HmmExampleMake), "hmm_example"), (new("hmm_gaussian", HmmGaussian, HmmGaussianMake), "hmm_gaussian_simulated"),
            (new("low_dim_gauss_mix", y => TwoNormals(y, true), TwoNormalsMake), "low_dim_gauss_mix"),
            (new("low_dim_gauss_mix_collapse", y => TwoNormals(y, false), TwoNormalsMake), "low_dim_gauss_mix_collapse"),
            (new("normal_mixture", KnownScale, KnownScaleMake), "normal_2"), (new("normal_mixture_k", FiveNormals, FiveNormalsMake), "normal_5"),
        ];
        foreach (var (model, own) in series)
        {
            foreach (var (_, name) in series)
            {
                var y = Doubles(Load(name), "y");
                yield return new(name == own ? "own" : "other", model, new(name, _ => y));
            }
        }

        yield return new("own", new("one_center", OneCenter), new("one center", s => Centers(s, 10)));
        yield return new("other", new("one_center", OneCenter), new("two centers", s => Centers(s, -10)));
        yield return new("own", new("curve", Curve, null), new("no outliers", s => Neal(s, 0)));
        yield return new("other", new("curve", Curve, null), new("outliers", s => Neal(s, 0.05)));

        // Every posteriordb model for the smaller radon data, eight schools and seeds that has both forms, and two regressions.
        foreach (var centered in new[] { true, false })
        {
            var suffix = centered ? "_centered" : "_noncentered";
            var schools = Load("eight_schools");
            yield return new("form", new("eight_schools" + suffix, y => EightSchools(y, Doubles(schools, "sigma"), centered)), new("eight_schools", _ => Doubles(schools, "y")));
            var radon = Load("radon_mn");
            foreach (var (kind, name) in new[] { ("pooled", "radon_partially_pooled"), ("intercept", "radon_variable_intercept"), ("slope", "radon_variable_slope"),
                ("both", "radon_variable_intercept_slope"), ("hierarchical", "radon_hierarchical_intercept") })
            {
                yield return new("form", new(name + suffix, y => Radon(y, radon, kind, centered)), new("radon_mn", _ => Doubles(radon, "log_radon")));
            }

            var seedsData = Load("seeds_data");
            yield return new("form", new(centered ? "seeds_centered_model" : "seeds_stanified_model", y => Seeds(y, seedsData, centered)), new("seeds_data", _ => Doubles(seedsData, "n")));
            var kid = Load("kidiq_with_mom_work");
            yield return new("form", new(centered ? "kidscore_interaction_c" : "kidscore_interaction", y => Interaction(y, Doubles(kid, "mom_hs"), Doubles(kid, "mom_iq"), centered, centered)),
                new("kidiq", _ => Doubles(kid, "kid_score")));
        }

        // Every posteriordb pair of one predictor and one outcome with at most 100 rows, and the models that are not plain regressions.
        (string Data, string X, string Y)[] lines = [("dugongs_data", "x", "Y"), ("gp_pois_regr", "x", "y"), ("kilpisjarvi_mod", "x", "y"),
            ("one_comp_mm_elim_abs", "times", "C_hat"), ("soil_carbon", "ts", "eCO2mean")];
        foreach (var (own, build) in new (string, Func<double[], double[], Model>)[] { ("dugongs_data", Dugongs), ("gp_pois_regr", GaussianCurve), ("kilpisjarvi_mod", Kilpisjarvi) })
        {
            foreach (var (name, x, y) in lines)
            {
                var d = Load(name);
                yield return new(name == own ? "own" : "other", new(own switch { "dugongs_data" => "dugongs_model", "gp_pois_regr" => "gp_regr", _ => "kilpisjarvi" }, v => build(v, Doubles(d, x))),
                    new(name, _ => Doubles(d, y)));
            }
        }

        var halves = new Observed("separated", _ => Fill(10, i => i < 5 ? 0 : 1));
        foreach (var prior in new[] { "flat", "unused", "cauchy", "normal" })
        {
            yield return new("book", new("logit_" + prior, y => Separated(y, prior)), halves);
        }

        foreach (var broken in new[] { true, false })
        {
            yield return new("book", new(broken ? "two_intercepts" : "one_intercept", y => Competing(y, broken)), new("ones", s =>
            {
                var r = new Philox((ulong)(6_400_000 + s));
                return Fill(1000, _ => 1 + Z(r) / 2 > 0 ? 1 : 0);
            }));
            var years = Load("kilpisjarvi_mod");
            yield return new("book", new(broken ? "year" : "year_centered", y => Year(y, Doubles(years, "x"), !broken)), new("kilpisjarvi", _ => Doubles(years, "y")));
            yield return new("book", new(broken ? "far_starts" : "near_starts", y => FarStarts(y, broken ? 1000 : 1)), new("counts", s =>
            {
                var r = new Philox((ulong)(6_500_000 + s));
                return [.. s_twenty.Select(x => (double)new PoissonDistribution(Math.Exp(x)).Sample(r))];
            }));
        }

        // Not in the plan. Model.Simulate simulates every draw, and stops if a stuck chain has an impossible rate. This version uses the chosen draw alone.
        yield return new("extra", new("far_starts_one_draw", y => FarStarts(y, 1000), (d, n, r) =>
            Fill(n, i => new PoissonDistribution(Math.Exp(d["alpha"] + d["beta"] * s_twenty[i] * 1000)).Sample(r))), new("counts", s =>
        {
            var r = new Philox((ulong)(6_500_000 + s));
            return [.. s_twenty.Select(x => (double)new PoissonDistribution(Math.Exp(x)).Sample(r))];
        }));
    }
}

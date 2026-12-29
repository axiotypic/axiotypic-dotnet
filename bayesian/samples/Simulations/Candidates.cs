// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

internal static class Candidates
{
    internal static Model Rate(int successes, int trials, bool ignoreData, bool omitJacobian)
    {
        var model = new Model();
        Expr p;
        if (omitJacobian)
        {
            // Broken control. Evaluating the beta density on the logit without the
            // change of variables gives Beta(1, 5) on the probability scale.
            var z = model.FreeParameter("logit");
            p = model.Deterministic("p", Logistic(z));
            model.AddLogDensity(LogLogistic(z) + (5 * LogLogistic(-z)));
        }
        else
        {
            p = model.Parameter("p", new Beta(2, 6));
        }

        if (!ignoreData)
        {
            model.Observe("successes", new Binomial(p), Response.Binomial([successes], [trials]));
        }

        return model;
    }

    internal static Model Tutoring(int[] successes, int[] trials, bool flexible)
    {
        var model = new Model();
        Expr Coefficient(string name) => model.Parameter(name, new Normal(0, 2));
        var intercept = Coefficient("intercept");
        var slope = Coefficient("slope");
        var treatment = Coefficient("treatment");
        var interaction = Coefficient("interaction");
        Expr bend = flexible ? Coefficient("bend") : 0;
        var rates = new Expr[6];
        for (var i = 0; i < rates.Length; i++)
        {
            var x = (i / 2) - 1;
            var baseline = intercept + (slope * x) + (x == 0 ? bend : 0);
            rates[i] = Logistic(baseline + ((treatment + (interaction * x)) * (i % 2)));
        }

        var q = model.Deterministic("q", Concat(rates));
        model.Deterministic("gain", ((rates[1] - rates[0]) + (rates[3] - rates[2]) + (rates[5] - rates[4])) / 3);
        model.Observe("passed", new Binomial(q), Response.Binomial(successes, trials));
        return model;
    }
}

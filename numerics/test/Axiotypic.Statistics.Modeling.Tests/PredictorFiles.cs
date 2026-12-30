// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Version 1 of a saved predictor, written out by hand. Every later version of the library must still read it.</summary>
internal static class PredictorFiles
{
    public const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private const string Coefficients = ""","elementType":"float64","coefficients":{"array":"coefficients"}""";

    private const string Line =
        """{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[""" +
        """{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}],"terms":[[0]],"columns":["Intercept","x"]""";

    // The log odds are 0.5 + 2 x.
    public const string Binomial =
        """{"format":"axiotypic.regression-predictor","version":1,"source":"estimate","family":"binomial","link":"logit","response":"passed","trials":""" +
        """{"name":"n","type":"int32"}""" + Coefficients +
        ""","covarianceFactor":{"array":"covarianceFactor"},"libraryVersion":"1.2.3","label":""" +
        """{"name":"pass rate","created":"2026-05-01T09:30:00.0000000+02:00","sourceSha256":"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"}""" +
        ""","schema":""" + Line + "}}";

    // The log of the rate is 0.5 + 2 x. There is no covariance, label or name of the response.
    public const string Poisson =
        """{"format":"axiotypic.regression-predictor","version":1,"source":"estimate","family":"poisson","link":"log","offset":""" +
        """{"kind":"logExposure","name":"hours","type":"float32"}""" + Coefficients +
        ""","libraryVersion":"1.2.3","schema":""" + Line + "}}";

    // The mean is 2 (3 + 1 + 0.5 (x / 2 - 1)), which is 7 + 0.5 x, plus the offset. The residual norm is 1 times 2 squared, and
    // the residual standard deviation is 4 / sqrt(4).
    public const string Gaussian =
        """{"format":"axiotypic.regression-predictor","version":1,"source":"estimate","family":"gaussian","link":"identity","response":"y","offset":""" +
        """{"kind":"fixed","name":"shift","type":"int32"}""" + Coefficients +
        ""","residualScale":2,"degreesOfFreedom":4,"residualNorm":1,"residualExponent":2""" +
        ""","solver":{"responseOrigin":3,"responseExponent":1,"weights":{"array":"weights"},"origins":{"array":"origins"}""" +
        ""","exponents":{"array":"exponents"},"covarianceFactor":{"array":"covarianceFactor"}}""" +
        ""","libraryVersion":"1.2.3","schema":""" + Line + "}}";

    // The first block has an intercept for each group. The second has a slope for each group, in a design of its own.
    public const string Mixed =
        """{"format":"axiotypic.regression-predictor","version":1,"source":"estimate","family":"gaussian","link":"identity","response":""" + "\"y\"" + Coefficients +
        ""","residualScale":1.5,"varying":[{"effects":{"array":"varying.0.effects"}},{"effects":{"array":"varying.1.effects"}}]""" +
        ""","checks":{"singular":true},"libraryVersion":"1.2.3","schema":""" + Line +
        ""","groups":[{"name":"g","type":"string","comparer":"ordinalIgnoreCase","keys":["b","a","unused"]}]""" +
        ""","designs":[{"intercept":true,"inputs":[],"terms":[],"columns":["Intercept"]}""" +
        """,{"intercept":false,"inputs":[{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}],"terms":[[0]],"columns":["x"]}]""" +
        ""","varying":[{"group":0,"design":0,"covariance":"unstructured"},{"group":0,"design":1,"covariance":"diagonal"}]}}""";

    public static Dictionary<string, (Array Values, int[] Shape)> BinomialArrays() => new()
    {
        ["coefficients"] = (new[] { 0.5, 2 }, [2]),
        ["covarianceFactor"] = (new[] { 1d, 0, 1, 2 }, [2, 2]),
    };

    public static Dictionary<string, (Array Values, int[] Shape)> PoissonArrays() => new()
    {
        ["coefficients"] = (new[] { 0.5, 2 }, [2]),
    };

    public static Dictionary<string, (Array Values, int[] Shape)> GaussianArrays() => new()
    {
        ["coefficients"] = (new[] { 7, 0.5 }, [2]),
        ["weights"] = (new[] { 1, 0.5 }, [2]),
        ["origins"] = (new[] { 0d, 1 }, [2]),
        ["covarianceFactor"] = (new[] { 1, 0, 0.5, 1 }, [2, 2]),
        ["exponents"] = (new[] { 0, 1 }, [2]),
    };

    // One row for each of the groups b, a and unused.
    public static Dictionary<string, (Array Values, int[] Shape)> MixedArrays() => new()
    {
        ["coefficients"] = (new[] { 7, 0.5 }, [2]),
        ["varying.0.effects"] = (new[] { 10d, 20, 0 }, [3, 1]),
        ["varying.1.effects"] = (new[] { 1d, -2, 0 }, [3, 1]),
    };

    public static byte[] BinomialFile() => Wrap(Binomial, BinomialArrays());

    public static byte[] PoissonFile() => Wrap(Poisson, PoissonArrays());

    public static byte[] GaussianFile() => Wrap(Gaussian, GaussianArrays());

    public static byte[] MixedFile() => Wrap(Mixed, MixedArrays());

    public static RegressionPredictor Load(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return RegressionPredictor.Load(stream);
    }

    public static byte[] Save(RegressionPredictor predictor)
    {
        using var stream = new MemoryStream();
        predictor.Save(stream);
        return stream.ToArray();
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Version 1 of a predictor from a posterior, written out by hand. Every later version of the library must read it.</summary>
internal static class PosteriorFiles
{
    private const string LineDesign =
        """true,"inputs":[{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}],"terms":[[0]],"columns":["Intercept","x"]""";

    private const string Line = """{"format":"axiotypic.design-schema","version":1,"intercept":""" + LineDesign;

    // The mean is 1 + 2 x + shift in the first draw and 3 + 4 x + shift in the second.
    public const string Gaussian =
        """{"format":"axiotypic.regression-predictor","version":1,"source":"posterior","family":"gaussian","link":"identity","response":"y","offset":""" +
        """{"kind":"fixed","name":"shift","type":"int32"},"elementType":"float64","draws":2,"coefficients":{"array":"coefficients"}""" +
        ""","residualScale":{"array":"residualScale"},"checks":{"divergences":3,"rHat":1.25,"bulkEffectiveSampleSize":40.5""" +
        ""","tailEffectiveSampleSize":30,"modelProved":true},"libraryVersion":"1.2.3","schema":""" + Line + "}}";

    // The log of the rate is 0.5 + 2 x in the first draw and -0.5 + x in the second. There are no diagnostics of the chains.
    public const string Poisson =
        """{"format":"axiotypic.regression-predictor","version":1,"source":"posterior","family":"poisson","link":"log","offset":""" +
        """{"kind":"logExposure","name":"hours","type":"float32"},"elementType":"float32","draws":2,"coefficients":{"array":"coefficients"}""" +
        ""","checks":{"divergences":0,"modelProved":true},"libraryVersion":"1.2.3","schema":""" + Line + "}}";

    // The log odds are 0.5 + 2 x in the first draw and -1 + x in the second. The first block adds an intercept and a slope for
    // each g, and the second adds an intercept for each h. The second draw has three times the weight of the first.
    public const string Grouped =
        """{"format":"axiotypic.regression-predictor","version":1,"source":"posterior","family":"binomial","link":"logit","response":"passed","trials":""" +
        """{"name":"n","type":"int32"},"elementType":"float32","draws":2,"coefficients":{"array":"coefficients"},"varying":[""" +
        """{"effects":{"array":"varying.0.effects"},"factor":{"array":"varying.0.factor"}},""" +
        """{"effects":{"array":"varying.1.effects"},"factor":{"array":"varying.1.factor"}}],"weights":{"array":"weights"}""" +
        ""","checks":{"divergences":0,"rHat":"Infinity","modelProved":false},"libraryVersion":"1.2.3","schema":""" + Line +
        ""","groups":[{"name":"g","type":"string","comparer":"ordinal","keys":["b","a","unused"]}""" +
        """,{"name":"h","type":"int32","comparer":"default","keys":[1,2]}]""" +
        ""","designs":[{"intercept":""" + LineDesign + """},{"intercept":true,"inputs":[],"terms":[],"columns":["Intercept"]}]""" +
        ""","varying":[{"group":0,"design":0,"covariance":"unstructured"},{"group":1,"design":1,"covariance":"diagonal"}]}}""";

    public static Dictionary<string, (Array Values, int[] Shape)> GaussianArrays() => new()
    {
        ["coefficients"] = (new[] { 1d, 2, 3, 4 }, [2, 2]),
        ["residualScale"] = (new[] { 0.5, 1 }, [2]),
    };

    public static Dictionary<string, (Array Values, int[] Shape)> PoissonArrays() => new()
    {
        ["coefficients"] = (new[] { 0.5f, 2, -0.5f, 1 }, [2, 2]),
    };

    // Each draw has the groups b, a and unused, and each group has an intercept and a slope.
    public static Dictionary<string, (Array Values, int[] Shape)> GroupedArrays() => new()
    {
        ["weights"] = (new[] { 0.25, 0.75 }, [2]),
        ["coefficients"] = (new[] { 0.5f, 2, -1, 1 }, [2, 2]),
        ["varying.0.effects"] = (new[] { 1, 0.5f, -1, 0, 0, 0, 2, -1, 0, 0.25f, 0.5f, 0.5f }, [2, 3, 2]),
        ["varying.0.factor"] = (new[] { 1, 0.5f, 2, 2, -1, 0.5f }, [2, 3]),
        ["varying.1.effects"] = (new[] { 0.25f, -0.5f, 1, -1 }, [2, 2, 1]),
        ["varying.1.factor"] = (new[] { 0.5f, 1 }, [2, 1]),
    };

    public static byte[] GaussianFile() => Wrap(Gaussian, GaussianArrays());

    public static byte[] PoissonFile() => Wrap(Poisson, PoissonArrays());

    public static byte[] GroupedFile() => Wrap(Grouped, GroupedArrays());
}

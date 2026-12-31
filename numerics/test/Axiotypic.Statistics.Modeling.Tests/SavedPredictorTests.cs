// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Text;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.Statistics.Modeling.PredictorFiles;
using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Modeling;

public sealed class SavedPredictorTests
{
    public static TheoryData<string> Files =>
        ["binomial", "poisson", "gaussian", "mixed", "gaussianPosterior", "poissonPosterior", "groupedPosterior"];

    [Theory]
    [MemberData(nameof(Files))]
    public void AFileHasTheDocumentedText(string name)
    {
        var bytes = FileOf(name);
        using var forwardOnly = new ForwardOnlyStream(bytes);
        var predictor = RegressionPredictor.Load(forwardOnly);
        Assert.Equal(bytes, Save(predictor));
        Assert.Equal((SavedTrainingData.None, "1.2.3"), (predictor.TrainingData, predictor.LibraryVersion));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void TheStartOfAFileSaysWhatItHolds(string name)
    {
        var bytes = FileOf(name);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.regression-predictor", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    // The library wrote these files while version 1 was the newest. Every later version of the library must read them.
    [Fact]
    public void FilesOfVersionOneStillLoad()
    {
        // The least-squares line through 1, 4 and 4 at x = -1, 0 and 1 is 3 + 1.5 x. The shift is added to it.
        ReadOnlyDataFrame points = [ReadOnlySeries.Create([1, 0], name: "shift"), ReadOnlySeries.Create([2d, -1], name: "x")];
        Check("line", [7, 1.5], points, 1e-12);

        // Site a had two visits in 4 hours, and b had nine in 3 hours.
        ReadOnlyDataFrame visits = [ReadOnlySeries.Create(["b", "a"], name: "site"), ReadOnlySeries.Create([2, 10], name: "hours")];
        Check("visits", [6, 5], visits, 1e-9);

        // Three scores per school have the means 1, 3, 5 and 7 and a variance of 1 within each school. The mean square between
        // schools is 3 (9 + 1 + 1 + 9) / 3 = 20, so each mean moves 1 / 20 of its distance to the mean of all, 4.
        ReadOnlyDataFrame schools = [ReadOnlySeries.Create(["West", "North", "South", "East"], name: "school")];
        Check("schools", [6.85, 1.15, 3.05, 4.95], schools, 1e-7);

        // Two draws of a Bayesian model have weights of 1/4 and 3/4. The log odds are 0.55 and 0.8, then -3.5 and -3. The numbers in
        // the file have 4 bytes.
        ReadOnlyDataFrame students = [ReadOnlySeries.Create([0.5, -2], name: "hours"), ReadOnlySeries.Create(["b", "a"], name: "class")];
        Check("classes", [Average(0.55, 0.8), Average(-3.5, -3)], students, 1e-7);

        static double Average(double first, double second) => (0.25 / (1 + Math.Exp(-first))) + (0.75 / (1 + Math.Exp(-second)));

        static void Check(string name, double[] expected, ReadOnlyDataFrame frame, double tolerance)
        {
            var bytes = File.ReadAllBytes(name + ".v1.predictor");
            var predictor = Load(bytes);
            Assert.Equal(bytes, Save(predictor));
            var means = predictor.Predict(frame);
            Assert.Equal(expected.Length, means.Length);
            for (var i = 0; i < means.Length; i++)
            {
                Assert.Equal(expected[i], means[i], tolerance);
            }
        }
    }

    [Fact]
    public void ALoadedPredictorDescribesItself()
    {
        var binomial = Load(BinomialFile());
        Assert.Equal((Family.Binomial, Link.Logit, "passed", PredictionScale.Probability), Facts(binomial));
        Assert.Equal((true, false), (binomial.HasCovariance, binomial.IsSingular));
        Assert.Equal(["x Double Predictor", "n Int32 Trials"], Inputs(binomial));
        Assert.Equal(("pass rate", new DateTimeOffset(2026, 5, 1, 9, 30, 0, TimeSpan.FromHours(2)), Hash),
            (binomial.Label!.Name, binomial.Label.Created, binomial.Label.SourceSha256));

        var poisson = Load(PoissonFile());
        Assert.Equal((Family.Poisson, Link.Log, null, PredictionScale.ExpectedCount), Facts(poisson));
        Assert.Equal((false, false), (poisson.HasCovariance, poisson.IsSingular));
        Assert.Null(poisson.Label);
        Assert.Equal(["x Double Predictor", "hours Single Exposure"], Inputs(poisson));

        var gaussian = Load(GaussianFile());
        Assert.Equal((Family.Gaussian, Link.Identity, "y", PredictionScale.Mean), Facts(gaussian));
        Assert.True(gaussian.HasCovariance);
        Assert.Equal(["x Double Predictor", "shift Int32 Offset"], Inputs(gaussian));

        var mixed = Load(MixedFile());
        Assert.Equal((false, true), (mixed.HasCovariance, mixed.IsSingular));
        Assert.Equal(["x Double Predictor", "g String Group"], Inputs(mixed));

        static (Family, Link, string?, PredictionScale) Facts(RegressionPredictor predictor) =>
            (predictor.Family, predictor.Link, predictor.ResponseName, predictor.DefaultScale);

        static IEnumerable<string> Inputs(RegressionPredictor predictor) =>
            predictor.Inputs.Select(input => $"{input.Name} {input.ItemType.Name} {input.Roles}");
    }

    [Fact]
    public void AListOfUsesDescribesAColumnOnce()
    {
        // The population has the key as a category, and the varying block has it as a group.
        var content = Replace(Mixed, """[{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}],"terms":[[0]],"columns":["Intercept","x"]""",
            """[{"name":"g","kind":"categorical","type":"string","comparer":"ordinalIgnoreCase","keys":["a","b"],"coding":"treatment","reference":0}],"terms":[[0]],"columns":["Intercept","g[b]"]""");
        var predictor = Load(Wrap(content, MixedArrays()));
        Assert.Equal([("g", PredictorInputRoles.Predictor | PredictorInputRoles.Group), ("x", PredictorInputRoles.Predictor)],
            predictor.Inputs.Select(input => (input.Name, input.Roles)));

        // 7 + 0.5 + 10 + 3 for b, and 7 + 20 - 6 for a.
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(["B", "a"], name: "g"), ReadOnlySeries.Create([3d, 3], name: "x")];
        Assert.Equal([20.5, 21], predictor.Predict(frame));
        var error = Assert.Throws<ArgumentException>(() => predictor.Predict(
            new ReadOnlyDataFrame([ReadOnlySeries.Create(["a", "unused"], name: "g"), ReadOnlySeries.Create([3d, 3], name: "x")])));
        Assert.StartsWith("Unknown level of 'g' at row 1.", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("UnknownFormat", "axiotypic.regression-predictor", "axiotypic.regression-fit")]
    [InlineData("UnknownVersion", "\"version\":1,\"source\"", "\"version\":2,\"source\"")]
    [InlineData("UnknownVersion", "\"version\":1,\"source\"", "\"version\":2,\"later\":0,\"source\"")]
    [InlineData("InvalidValue", "\"version\":1,\"source\"", "\"version\":\"1\",\"source\"")]
    [InlineData("MissingField", "\"source\":\"estimate\",", "")]
    [InlineData("UnknownType", "\"source\":\"estimate\"", "\"source\":\"Estimate\"")]
    [InlineData("UnknownField", "\"source\":\"estimate\"", "\"source\":\"posterior\"")] // The covariance.
    [InlineData("InvalidValue", "\"source\":\"estimate\"", "\"source\":1")]
    [InlineData("MissingField", "\"family\":\"binomial\",", "")]
    [InlineData("UnknownType", "\"family\":\"binomial\"", "\"family\":\"multinomial\"")]
    [InlineData("InvalidValue", "\"family\":\"binomial\"", "\"family\":\"poisson\"")]
    [InlineData("MissingField", "\"link\":\"logit\",", "")]
    [InlineData("UnknownType", "\"link\":\"logit\"", "\"link\":\"probit\"")]
    [InlineData("InvalidValue", "\"response\":\"passed\"", "\"response\":null")]
    [InlineData("InvalidValue", "\"response\":\"passed\"", "\"response\":\" \"")]
    [InlineData("InvalidValue", "\"response\":\"passed\"", "\"response\":\"n\"")]
    [InlineData("InvalidValue", "\"response\":\"passed\"", "\"response\":\"x\"")]
    [InlineData("InvalidValue", "\"trials\":{\"name\":\"n\",\"type\":\"int32\"}", "\"trials\":\"n\"")]
    [InlineData("InvalidValue", "\"trials\":{\"name\":\"n\"", "\"trials\":{\"name\":\"x\"")]
    [InlineData("InvalidValue", "\"trials\":{\"name\":\"n\"", "\"trials\":{\"name\":\"\"")]
    [InlineData("MissingField", "\"trials\":{\"name\":\"n\",", "\"trials\":{")]
    [InlineData("MissingField", "\"name\":\"n\",\"type\":\"int32\"", "\"name\":\"n\"")]
    [InlineData("UnknownField", "\"name\":\"n\",\"type\":\"int32\"", "\"name\":\"n\",\"type\":\"int32\",\"later\":0")]
    [InlineData("UnknownType", "\"name\":\"n\",\"type\":\"int32\"", "\"name\":\"n\",\"type\":\"string\"")]
    [InlineData("UnknownType", "\"name\":\"n\",\"type\":\"int32\"", "\"name\":\"n\",\"type\":\"System.Int32\"")]
    [InlineData("MissingField", "\"elementType\":\"float64\",", "")]
    [InlineData("InvalidValue", "\"elementType\":\"float64\"", "\"elementType\":\"float32\"")]
    [InlineData("InvalidReference", "\"coefficients\":{\"array\":\"coefficients\"}", "\"coefficients\":{\"array\":\"covarianceFactor\"}")]
    [InlineData("InvalidReference", "\"covarianceFactor\":{\"array\":\"covarianceFactor\"}", "\"covarianceFactor\":{\"array\":\"other\"}")]
    [InlineData("InvalidReference", ",\"covarianceFactor\":{\"array\":\"covarianceFactor\"}", "")] // Nothing uses the array.
    [InlineData("InvalidValue", "\"covarianceFactor\":{\"array\":\"covarianceFactor\"}", "\"covarianceFactor\":1")]
    [InlineData("UnknownField", "\"libraryVersion\"", "\"later\":0,\"libraryVersion\"")]
    [InlineData("UnknownField", "\"libraryVersion\"", "\"residualScale\":1,\"libraryVersion\"")]
    [InlineData("UnknownField", "\"libraryVersion\"", "\"degreesOfFreedom\":1,\"libraryVersion\"")]
    [InlineData("UnknownField", "\"libraryVersion\"", "\"solver\":{},\"libraryVersion\"")]
    [InlineData("UnknownField", "\"libraryVersion\"", "\"varying\":[],\"libraryVersion\"")]
    [InlineData("UnknownField", "\"libraryVersion\"", "\"checks\":{\"singular\":false},\"libraryVersion\"")]
    [InlineData("UnknownField", "\"libraryVersion\"", "\"draws\":4000,\"libraryVersion\"")]
    [InlineData("RepeatedField", "\"libraryVersion\":\"1.2.3\"", "\"libraryVersion\":\"1.2.3\",\"libraryVersion\":\"1.2.3\"")]
    [InlineData("MissingField", "\"libraryVersion\":\"1.2.3\",", "")]
    [InlineData("InvalidValue", "\"libraryVersion\":\"1.2.3\"", "\"libraryVersion\":1")]
    [InlineData("InvalidValue", "\"libraryVersion\":\"1.2.3\"", "\"libraryVersion\":\"\"")]
    [InlineData("InvalidValue", "\"offset\":", "\"offset\":null,\"offset2\":", true)]
    [InlineData("InvalidValue", "\"label\":{\"name\":\"pass rate\"", "\"label\":{\"name\":\"\"")]
    [InlineData("UnknownField", "\"label\":{\"name\":\"pass rate\"", "\"label\":{\"title\":\"pass rate\"")]
    [InlineData("InvalidValue", "2026-05-01T09:30:00.0000000+02:00", "2026-05-01")]
    [InlineData("InvalidValue", "2026-05-01T09:30:00.0000000+02:00", "2026-05-01T09:30:00.0000000Z")]
    [InlineData("InvalidValue", "2026-05-01T09:30:00.0000000+02:00", "2026-02-30T09:30:00.0000000+02:00")]
    [InlineData("InvalidValue", "\"sourceSha256\":\"0", "\"sourceSha256\":\"")]
    [InlineData("InvalidValue", "\"sourceSha256\":\"0", "\"sourceSha256\":\"g")]
    [InlineData("InvalidValue", "89abcdef\"", "89ABCDEF\"")]
    [InlineData("MissingField", "\"schema\":", "\"later\":")]
    [InlineData("UnknownFormat", "axiotypic.design-schema", "axiotypic.pipeline")]
    [InlineData("UnknownVersion", "\"version\":1,\"intercept\"", "\"version\":2,\"intercept\"")]
    [InlineData("DimensionMismatch", "\"columns\":[\"Intercept\",\"x\"]", "\"columns\":[\"Intercept\"]")]
    [InlineData("UnsupportedContent", "\"columns\":[\"Intercept\",\"x\"]", "\"columns\":[\"Intercept\",\"x\"],\"groups\":[{\"name\":\"g\",\"type\":\"int32\",\"comparer\":\"default\",\"keys\":[1]}]")]
    public void ABadBinomialFileFailsWithANamedError(string word, string old, string replacement, bool hasOffset = false)
    {
        var content = hasOffset ? Replace(Binomial, "\"trials\"", "\"offset\":{\"kind\":\"fixed\",\"name\":\"o\",\"type\":\"int8\"},\"trials\"") : Binomial;
        AssertWord(word, Change(word, content, old, replacement, BinomialArrays()));
    }

    [Fact]
    public void SinglePrecisionIsForAPosteriorOnly()
    {
        var arrays = PoissonArrays();
        arrays["coefficients"] = (new[] { 0.5f, 2 }, [2]);
        AssertWord("UnknownType", Wrap(Poisson, arrays));
        AssertWord("InvalidValue", Wrap(Replace(Poisson, "\"elementType\":\"float64\"", "\"elementType\":\"float32\""), arrays));
    }

    [Theory]
    [InlineData("InvalidValue", "\"offset\":{\"kind\":\"logExposure\",\"name\":\"hours\",\"type\":\"float32\"}", "\"offset\":\"logExposure\"")]
    [InlineData("UnknownType", "\"kind\":\"logExposure\"", "\"kind\":\"rate\"")]
    [InlineData("MissingField", "\"kind\":\"logExposure\",", "")]
    [InlineData("MissingField", "\"name\":\"hours\",", "")]
    [InlineData("InvalidValue", "\"name\":\"hours\"", "\"name\":\"x\"")]
    [InlineData("InvalidValue", "\"name\":\"hours\"", "\"name\":\" \"")]
    [InlineData("MissingField", "\"name\":\"hours\",\"type\":\"float32\"", "\"name\":\"hours\"")]
    [InlineData("UnknownType", "\"type\":\"float32\"", "\"type\":\"float128\"")]
    [InlineData("UnknownField", "\"type\":\"float32\"", "\"type\":\"float32\",\"unit\":\"hour\"")]
    [InlineData("UnknownField", "\"offset\"", "\"trials\":{\"name\":\"n\",\"type\":\"int32\"},\"offset\"")]
    [InlineData("InvalidValue", "\"family\":\"poisson\",\"link\":\"log\"", "\"family\":\"binomial\",\"link\":\"logit\"")] // An exposure.
    public void ABadPoissonFileFailsWithANamedError(string word, string old, string replacement) =>
        AssertWord(word, Change(word, Poisson, old, replacement, PoissonArrays()));

    [Theory]
    [InlineData("InvalidValue", "\"residualScale\":2", "\"residualScale\":2.0000000000000004")]
    [InlineData("InvalidValue", "\"residualScale\":2", "\"residualScale\":-2")]
    [InlineData("InvalidValue", "\"residualScale\":2", "\"residualScale\":\"NaN\"")]
    [InlineData("MissingField", "\"residualScale\":2,", "")]
    [InlineData("InvalidValue", "\"degreesOfFreedom\":4", "\"degreesOfFreedom\":0")]
    [InlineData("InvalidValue", "\"degreesOfFreedom\":4", "\"degreesOfFreedom\":3")]
    [InlineData("InvalidValue", "\"degreesOfFreedom\":4", "\"degreesOfFreedom\":4.5")]
    [InlineData("MissingField", "\"degreesOfFreedom\":4,", "")]
    [InlineData("MissingField", "\"residualNorm\":1,", "")]
    [InlineData("InvalidValue", "\"residualNorm\":1", "\"residualNorm\":2")]
    [InlineData("InvalidValue", "\"residualNorm\":1", "\"residualNorm\":\"NaN\"")]
    [InlineData("MissingField", ",\"residualExponent\":2", "")]
    [InlineData("LimitExceeded", "\"residualExponent\":2", "\"residualExponent\":2147483647")]
    [InlineData("UnknownField", "\"solver\":", "\"covarianceFactor\":1,\"solver\":")] // It belongs in the solver.
    [InlineData("MissingField", ",\"covarianceFactor\":{\"array\":\"covarianceFactor\"}", "")]
    [InlineData("MissingField", "\"responseOrigin\":3,", "")]
    [InlineData("InvalidValue", "\"responseOrigin\":3", "\"responseOrigin\":\"NaN\"")]
    [InlineData("MissingField", "\"responseExponent\":1,", "")]
    [InlineData("LimitExceeded", "\"responseExponent\":1", "\"responseExponent\":1024")]
    [InlineData("InvalidReference", "\"weights\":{\"array\":\"weights\"}", "\"weights\":{\"array\":\"weights\"},\"smallWeights\":{\"array\":\"weights\"}")]
    [InlineData("MissingField", "\"origins\":{\"array\":\"origins\"},", "")]
    [InlineData("MissingField", "\"exponents\":{\"array\":\"exponents\"},", "")]
    [InlineData("UnknownField", "\"solver\":{", "\"solver\":{\"standardErrors\":1,")]
    [InlineData("InvalidValue", "\"kind\":\"fixed\"", "\"kind\":\"logExposure\"")]
    public void ABadGaussianFileFailsWithANamedError(string word, string old, string replacement) =>
        AssertWord(word, Change(word, Gaussian, old, replacement, GaussianArrays()));

    [Theory]
    [InlineData("MissingField", "\"residualScale\":1.5,", "")]
    [InlineData("InvalidValue", "\"residualScale\":1.5", "\"residualScale\":-1.5")]
    [InlineData("UnknownField", "\"residualScale\":1.5", "\"residualScale\":1.5,\"degreesOfFreedom\":4")]
    [InlineData("UnknownField", "\"residualScale\":1.5", "\"residualScale\":1.5,\"solver\":{}")]
    [InlineData("UnknownField", "\"residualScale\":1.5", "\"residualScale\":1.5,\"covarianceFactor\":0")]
    [InlineData("MissingField", "\"varying\":[{\"effects\":{\"array\":\"varying.0.effects\"}},{\"effects\":{\"array\":\"varying.1.effects\"}}],", "")]
    [InlineData("DimensionMismatch", ",{\"effects\":{\"array\":\"varying.1.effects\"}}", "")]
    [InlineData("MissingField", "{\"effects\":{\"array\":\"varying.0.effects\"}}", "{}")]
    [InlineData("UnknownField", "{\"effects\":{\"array\":\"varying.0.effects\"}}", "{\"effects\":{\"array\":\"varying.0.effects\"},\"factor\":1}")]
    [InlineData("InvalidReference", "\"array\":\"varying.1.effects\"", "\"array\":\"varying.0.effects\"")]
    [InlineData("MissingField", "\"checks\":{\"singular\":true},", "")]
    [InlineData("MissingField", "\"singular\":true", "")]
    [InlineData("InvalidValue", "\"singular\":true", "\"singular\":1")]
    [InlineData("UnknownField", "\"singular\":true", "\"singular\":true,\"divergences\":0")]
    [InlineData("UnsupportedContent", "\"keys\":[\"b\",\"a\",\"unused\"]}", "\"keys\":[\"b\",\"a\",\"unused\"]},{\"name\":\"h\",\"type\":\"int32\",\"comparer\":\"default\",\"keys\":[1]}")]
    [InlineData("InvalidValue", "\"name\":\"g\"", "\"name\":\"y\"")] // The response has this name.
    public void ABadMixedFileFailsWithANamedError(string word, string old, string replacement) =>
        AssertWord(word, Change(word, Mixed, old, replacement, MixedArrays()));

    [Theory]
    [InlineData("InvalidValue", "binomial", "coefficients", double.NaN)]
    [InlineData("InvalidValue", "binomial", "covarianceFactor", double.PositiveInfinity)]
    [InlineData("InvalidValue", "gaussian", "coefficients", double.NaN)]
    [InlineData("InvalidValue", "gaussian", "weights", double.NaN)]
    [InlineData("InvalidValue", "gaussian", "origins", double.NegativeInfinity)]
    [InlineData("InvalidValue", "gaussian", "origins", 1)] // The intercept has none.
    [InlineData("InvalidValue", "gaussian", "covarianceFactor", double.NaN)]
    [InlineData("InvalidValue", "mixed", "coefficients", double.NaN)]
    [InlineData("InvalidValue", "mixed", "varying.0.effects", double.NaN)]
    [InlineData("InvalidValue", "mixed", "varying.1.effects", double.PositiveInfinity)]
    public void ABadNumberInAnArrayFailsWithANamedError(string word, string file, string array, double value)
    {
        var (content, arrays) = PartsOf(file);
        ((double[])arrays[array].Values)[0] = value;
        AssertWord(word, Wrap(content, arrays));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void AnArrayOfAnotherShapeOrTypeFailsWithANamedError(string file)
    {
        foreach (var name in PartsOf(file).Arrays.Keys)
        {
            var (content, arrays) = PartsOf(file);
            var (values, shape) = arrays[name];
            arrays[name] = (values, [1, .. shape]);
            AssertWord("DimensionMismatch", Wrap(content, arrays));
            arrays[name] = values switch
            {
                double[] numbers => (Array.ConvertAll(numbers, value => (float)value), shape),
                float[] numbers => (Array.ConvertAll(numbers, value => (double)value), shape),
                _ => (Array.ConvertAll((int[])values, value => (double)value), shape),
            };
            AssertWord("UnknownType", Wrap(content, arrays));
            arrays.Remove(name);
            AssertWord("InvalidReference", Wrap(content, arrays));
        }
    }

    [Fact]
    public void AGaussianExponentOutsideTheRangeOfADoubleFails()
    {
        var arrays = GaussianArrays();
        arrays["exponents"] = (new[] { 0, 1024 }, [2]);
        AssertWord("LimitExceeded", Wrap(Gaussian, arrays));
        arrays["exponents"] = (new[] { 1, 1 }, [2]);
        AssertWord("InvalidValue", Wrap(Gaussian, arrays));
    }

    [Fact]
    public void AnInterceptAloneHasNoSolver()
    {
        var content = Replace(Replace(Gaussian, ""","inputs":[{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}],"terms":[[0]],"columns":["Intercept","x"]""",
            ""","inputs":[],"terms":[],"columns":["Intercept"]"""),
            ""","solver":{"responseOrigin":3,"responseExponent":1,"weights":{"array":"weights"},"origins":{"array":"origins"},"exponents":{"array":"exponents"},"covarianceFactor":{"array":"covarianceFactor"}}""", "");
        Dictionary<string, (Array Values, int[] Shape)> arrays = new() { ["coefficients"] = (new[] { 7d }, [1]) };
        var predictor = Load(Wrap(content, arrays));
        Assert.True(predictor.HasCovariance);
        ReadOnlyDataFrame shifts = [ReadOnlySeries.Create([0, -1], name: "shift")];
        Assert.Equal([7, 6d], predictor.Predict(shifts));
        AssertWord("UnknownField", Wrap(Replace(content, "\"libraryVersion\"", "\"solver\":{},\"libraryVersion\""), arrays));
    }

    [Fact]
    public void ACutOrChangedFileFailsWithANamedError()
    {
        var bytes = GaussianFile();
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", bytes[..length]);
        }

        AssertWord("TrailingData", [.. bytes, 0]);
        AssertWord("InvalidValue", Wrap(Binomial, BinomialArrays(), "derived"));
        AssertWord("InvalidValue", Wrap(Binomial, BinomialArrays(), "rows"));

        // One changed bit in the data before the checksum.
        var changed = bytes.ToArray();
        changed[^40] ^= 1;
        AssertWord("Damaged", changed);
    }

    [Fact]
    public void LargeInputFailsBeforeItIsRead()
    {
        var bytes = BinomialFile();
        AssertWord("LimitExceeded", bytes, new() { MaxFileBytes = bytes.Length - 1 });
        AssertWord("LimitExceeded", bytes, new() { MaxManifestBytes = 100 });
        AssertWord("LimitExceeded", bytes, new() { MaxArrays = 3 });
        AssertWord("LimitExceeded", bytes, new() { MaxColumns = 1 });
        using var stream = new MemoryStream(bytes);
        Assert.Equal(2, RegressionPredictor.Load(stream, new() { MaxFileBytes = bytes.Length, MaxColumns = 2, MaxArrays = 4 }).Inputs.Count);

        // A header that claims an enormous matrix.
        var text = Encoding.UTF8.GetString(bytes.AsSpan(8, (int)BinaryPrimitives.ReadInt64LittleEndian(bytes)));
        var claim = Pad(Replace(text.TrimEnd(), "[2,2]", "[2000000000,2000000000]"));
        AssertWord("LimitExceeded", [.. BitConverter.GetBytes((long)claim.Length), .. claim, .. new byte[100]]);
        Assert.Throws<ArgumentNullException>(() => RegressionPredictor.Load(null!));
    }

    [Fact]
    public void AFileThatIsTooLargeToSaveWritesNothing()
    {
        var predictor = Load(BinomialFile());
        foreach (var limits in new SavedFileLimits[] { new() { MaxColumns = 1 }, new() { MaxFileBytes = 1000 }, new() { MaxArrays = 3 }, new() { MaxManifestBytes = 100 } })
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => predictor.Save(stream, limits));
            Assert.StartsWith("LimitExceeded. ", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }

        Assert.Throws<ArgumentNullException>(() => predictor.Save(null!));
    }

    // The reader first checks that the text uses every array. So a change that removes a reference also removes its array,
    // unless the test is about references.
    private static byte[] Change(string word, string content, string old, string replacement, Dictionary<string, (Array Values, int[] Shape)> arrays)
    {
        var changed = Replace(content, old, replacement);
        foreach (var name in arrays.Keys.Where(name => word != "InvalidReference" && !changed.Contains($"\"array\":\"{name}\"", StringComparison.Ordinal)).ToArray())
        {
            arrays.Remove(name);
        }

        return Wrap(changed, arrays);
    }

    private static byte[] FileOf(string name)
    {
        var (content, arrays) = PartsOf(name);
        return Wrap(content, arrays);
    }

    private static (string Content, Dictionary<string, (Array Values, int[] Shape)> Arrays) PartsOf(string name) => name switch
    {
        "binomial" => (Binomial, BinomialArrays()),
        "poisson" => (Poisson, PoissonArrays()),
        "gaussian" => (Gaussian, GaussianArrays()),
        "gaussianPosterior" => (PosteriorFiles.Gaussian, PosteriorFiles.GaussianArrays()),
        "poissonPosterior" => (PosteriorFiles.Poisson, PosteriorFiles.PoissonArrays()),
        "groupedPosterior" => (PosteriorFiles.Grouped, PosteriorFiles.GroupedArrays()),
        _ => (Mixed, MixedArrays()),
    };

    private static void AssertWord(string word, byte[] bytes, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream(bytes);
        var error = Assert.Throws<FormatException>(() => RegressionPredictor.Load(stream, limits));
        Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
    }
}

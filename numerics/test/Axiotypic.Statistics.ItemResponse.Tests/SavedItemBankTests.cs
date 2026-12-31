// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class SavedItemBankTests
{
    private const string Normal = """{"kind":"normal","mean":0.5,"standardDeviation":1.25}""";

    private const string Mixture = """
        {"kind":"mixture","curves":[{"weight":0.6,"logWeight":-0.5108256237659907,"mean":-0.4,"standardDeviation":0.9},{"weight":0.4,"logWeight":-0.916290731874155,"mean":0.8,"standardDeviation":0.6}]}
        """;

    // The center and the scale come from the tilt and the split.
    private const string Bent = """
        {"kind":"bentNormal","tilt":-1.2,"split":2.5,"center":1.1670966107428549,"scale":0.5768527171790574}
        """;

    private static readonly string[] s_words = ["ball", "dog", "milk"];
    private static readonly double[] s_discrimination = [1.2, 1.5, 1.8];
    private static readonly double[] s_difficulty = [-1.6, 0.25, 0.7];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Version 1 of the library's writer made each file in SavedFiles from the text and the arrays in this class.
    public static TheoryData<string> Files => ["normal", "mixture", "bent"];

    [Fact]
    public void TheScoresOfALoadedBankAreTheSame()
    {
        var bank = ItemFitTests.MakeBank(12);
        var sample = bank.Simulate(800, seed: 90, cancellationToken: Token);
        var skewed = bank.WithPrior(AbilityPrior.Bent(new BentNormal(-2, 3))).Simulate(1_500, seed: 70, cancellationToken: Token);
        var grouped = GroupedAnswers.Simulate(bank, seed: 91, [("one", 400, -0.7, 0.8), ("two", 300, 0.6, 0.7), ("three", 200, 0.9, 1.1)],
            (_, _, _) => true);

        CheckScores(ItemResponseModel.Fit(sample, ItemModel.Rasch, cancellationToken: Token).GetFitOrThrow().Bank);
        CheckScores(ItemResponseModel.Fit(sample, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow().Bank);
        CheckScores(ItemResponseModel.Fit(skewed, ItemModel.TwoParameter, AbilityShape.Estimated, cancellationToken: Token)
            .GetFitOrThrow().Bank);
        CheckScores(ItemResponseModel.Fit(grouped.Responses, ItemModel.TwoParameter, grouped.Groups, cancellationToken: Token)
            .GetFitOrThrow().Bank);
        CheckScores(bank.WithPrior(AbilityPrior.Normal(-0.3, 1.7)));

        // A double holds only a few digits of a weight near 1e-315.
        CheckScores(bank.WithPrior(AbilityPrior.Mixture([1, 0.3, 1e-12, 1e-300, 1e-315], [-0.1, 1 / 3.0, 2, 3, 4], [0.7, 0.9, 0.3, 0.2, 0.1])));

        // The weight of the last curve is too small for a double, but its logarithm is not.
        CheckScores(bank.WithPrior(AbilityPrior.Mixture([1e200, 3e199, 1e-200], [-0.1, 1 / 3.0, 2], [0.7, 0.9, 0.3])));

        void CheckScores(ItemBank saved)
        {
            var loaded = Load(Save(saved));
            Assert.Equal(saved.Prior.ToString(), loaded.Prior.ToString());
            Assert.Equal(saved.Items.Select(item => (item.Name, Bits(item.Discrimination), Bits(item.Difficulty))),
                loaded.Items.Select(item => (item.Name, Bits(item.Discrimination), Bits(item.Difficulty))));
            foreach (var method in Enum.GetValues<ScoreMethod>())
            {
                Assert.Equal(saved.Score(sample, method, Token).Select(Read), loaded.Score(sample, method, Token).Select(Read));
                Assert.Equal(Read(saved.ScorePerson([], [], method)), Read(loaded.ScorePerson([], [], method)));
            }
        }

        static (long Value, long Error) Read(AbilityScore score) => (Bits(score.Value), Bits(score.StandardError));
    }

    [Theory]
    [InlineData(Normal)]
    [InlineData(Mixture)]
    [InlineData(Bent)]
    public void TheFileHoldsTheDocumentedFields(string prior)
    {
        var bank = Load(MakeFile(prior));

        Assert.Equal(s_words, bank.Items.Select(item => item.Name));
        Assert.Equal(s_discrimination, bank.Items.Select(item => item.Discrimination));
        Assert.Equal(s_difficulty, bank.Items.Select(item => item.Difficulty));
        Assert.Equal(MakeContent(prior), SavedFitFile.ContentText(Save(bank)));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void AFileOfVersionOneLoads(string name)
    {
        var bytes = File.ReadAllBytes($"SavedFiles/{name}.v1.bank");
        var bank = Load(bytes);
        var expected = MakeBank().WithPrior(name switch
        {
            "normal" => AbilityPrior.Normal(0.5, 1.25),
            "mixture" => AbilityPrior.Mixture([300, 200], [-0.4, 0.8], [0.9, 0.6]),
            _ => AbilityPrior.Bent(new BentNormal(-1.2, 2.5)),
        });

        Assert.Equal(bytes, Save(bank));
        Assert.Equal(expected.ToString(), bank.ToString());
        foreach (var method in Enum.GetValues<ScoreMethod>())
        {
            // Another processor or version of .NET can round the last digits of the prior in another way.
            var (first, second) = (expected.ScorePerson(s_words, [1, 1, 0], method), bank.ScorePerson(s_words, [1, 1, 0], method));
            Assert.Equal(first.Value, second.Value, 1e-9);
            Assert.Equal(first.StandardError, second.StandardError, 1e-9);
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void AShortOrChangedFileIsAnError(string name)
    {
        var bytes = File.ReadAllBytes($"SavedFiles/{name}.v1.bank");
        for (var i = 0; i < bytes.Length; i++)
        {
            Assert.Throws<FormatException>(() => Load(bytes[..i]));
            bytes[i] ^= 1;
            Assert.Throws<FormatException>(() => Load(bytes));
            bytes[i] ^= 1;
        }

        Assert.Throws<FormatException>(() => Load([.. bytes, 0]));
    }

    [Theory]
    [InlineData("UnknownFormat", "axiotypic.item-bank", "axiotypic.item-response-fit")]
    [InlineData("UnknownVersion", "\"version\":1", "\"version\":2")]
    [InlineData("UnknownType", "twoParameterLogistic", "threeParameterLogistic")]
    [InlineData("MissingField", "\"model\":\"twoParameterLogistic\",", "")]
    [InlineData("UnknownField", "\"model\"", "\"note\":1,\"model\"")]
    [InlineData("RepeatedField", "\"model\"", "\"model\":\"twoParameterLogistic\",\"model\"")]
    [InlineData("InvalidValue", "\"twoParameterLogistic\"", "null")]
    [InlineData("RepeatedKey", "\"dog\"", "\"ball\"")]
    [InlineData("RepeatedKey", "\"dog\"", "\"b\\u0061ll\"")]
    [InlineData("InvalidValue", "\"dog\"", "\"\"")]
    [InlineData("InvalidValue", "\"dog\"", "7")]
    [InlineData("InvalidText", "\"dog\"", "\"\\ud800\"")]
    [InlineData("DimensionMismatch", "\"ball\",", "")]
    [InlineData("InvalidValue", "[\"ball\",\"dog\",\"milk\"]", "[]")]
    [InlineData("UnknownType", "\"normal\"", "\"uniform\"")]
    [InlineData("UnknownField", "\"standardDeviation\":1.25", "\"standardDeviation\":1.25,\"tilt\":1")]
    [InlineData("InvalidValue", "\"mean\":0.5", "\"mean\":1000.5")]
    [InlineData("InvalidValue", "\"standardDeviation\":1.25", "\"standardDeviation\":0")]
    [InlineData("InvalidValue", "\"standardDeviation\":1.25", "\"standardDeviation\":1e999")]
    public void ABadFieldIsAnError(string word, string old, string replacement) =>
        Fails(word, SavedFitFile.Replace(MakeContent(Normal), old, replacement));

    [Theory]
    [InlineData("UnknownField", "\"weight\":0.6", "\"weight\":0.6,\"name\":\"a\"")]
    [InlineData("InvalidValue", "\"weight\":0.6", "\"weight\":-0.6")]
    [InlineData("InvalidValue", "\"weight\":0.6", "\"weight\":0.5")]
    [InlineData("InvalidValue", "\"weight\":0.6,\"logWeight\":-0.5108256237659907", "\"weight\":0.5,\"logWeight\":-0.6931471805599453")]
    [InlineData("InvalidValue", ",{\"weight\":0.4,\"logWeight\":-0.916290731874155,\"mean\":0.8,\"standardDeviation\":0.6}", "")]
    [InlineData("InvalidValue", "\"mean\":0.8", "\"mean\":-1001")]
    [InlineData("InvalidValue", "\"standardDeviation\":0.6", "\"standardDeviation\":11")]
    public void ABadMixtureIsAnError(string word, string old, string replacement) =>
        Fails(word, SavedFitFile.Replace(MakeContent(Mixture), old, replacement));

    [Theory]
    [InlineData(1, 1e-12, -100)]
    [InlineData(1, 1e-12, -27.63102)] // The logarithm is -27.631021.
    [InlineData(1, 1e-300, -720)]
    [InlineData(1, 1e-310, -800)]
    [InlineData(1, 1e-310, -713.8)] // The logarithm is -713.80138.
    [InlineData(1e200, 1e-200, -700)] // The weight is 0, and the exponential of -700 is not.
    public void ASmallWeightNeedsItsLogarithm(double large, double small, double log)
    {
        // A score uses only the logarithm. With the first pair, a wrong one can move a score from 5 to -5.
        var prior = AbilityPrior.Mixture([large, small], [-5, 5], [0.1, 0.1]);
        var content = SavedFitFile.ContentText(Save(MakeBank().WithPrior(prior)));
        var old = FormattableString.Invariant($"\"logWeight\":{prior.LogWeights[1]:R}");

        Assert.Equal(content, SavedFitFile.ContentText(Save(Load(SavedFitFile.Wrap(content, MakeArrays())))));
        Fails("InvalidValue", SavedFitFile.Replace(content, old, FormattableString.Invariant($"\"logWeight\":{log:R}")));
    }

    [Theory]
    [InlineData("InvalidValue", "\"split\":2.5", "\"split\":2.6")]
    [InlineData("InvalidValue", "\"center\":1.16", "\"center\":1.17")]
    [InlineData("InvalidValue", "\"scale\":0.57", "\"scale\":0.58")]
    [InlineData("MissingField", "\"tilt\":-1.2,", "")]
    [InlineData("UnknownField", "\"tilt\"", "\"mean\":0,\"tilt\"")]
    public void ABadShapeIsAnError(string word, string old, string replacement) =>
        Fails(word, SavedFitFile.Replace(MakeContent(Bent), old, replacement));

    [Theory]
    [InlineData("\"tilt\":-1.2", "\"tilt\":10.5")]
    [InlineData("\"split\":2.5", "\"split\":-11")]
    [InlineData("\"split\":2.5", "\"split\":1e300")]
    public void AShapeOutsideItsLimitsIsNotWorkedOut(string old, string replacement)
    {
        var content = SavedFitFile.Replace(MakeContent(Bent), old, replacement);

        var thrown = Assert.Throws<FormatException>(() => Load(SavedFitFile.Wrap(content, MakeArrays())));

        Assert.Equal("InvalidValue. Expected a tilt from -10 to 10 and a split from -10 to 6 at $.content.prior.", thrown.Message);
    }

    [Theory]
    [InlineData("discrimination", 0)]
    [InlineData("discrimination", -1.2)]
    [InlineData("discrimination", 101)]
    [InlineData("discrimination", double.NaN)]
    [InlineData("difficulty", 1001)]
    [InlineData("difficulty", double.NegativeInfinity)]
    [InlineData("difficulty", double.NaN)]
    public void ABadItemValueIsAnError(string array, double value)
    {
        var arrays = MakeArrays();
        arrays[array] = (new[] { 1, value, 1 }, [3]);

        Assert.StartsWith("InvalidValue. ",
            Assert.Throws<FormatException>(() => Load(SavedFitFile.Wrap(MakeContent(Normal), arrays))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileThatClaimsTrainingDataIsAnError() => Assert.StartsWith("InvalidValue. ",
        Assert.Throws<FormatException>(() => Load(SavedFitFile.Wrap(MakeContent(Normal), MakeArrays(), "derived"))).Message,
        StringComparison.Ordinal);

    [Fact]
    public void AnyNameThatABankAcceptsSurvives()
    {
        string[] names = [" ", "\"quoted\"\\", "ball\u0000", "café 😀", "a\nb", "A", "a"];
        var bank = ItemBank.FromDifficulty(names, [.. names.Select(_ => 1.0)], [.. names.Select(_ => 0.0)]);

        Assert.Equal(names, Load(Save(bank)).Items.Select(item => item.Name));
    }

    [Fact]
    public void ABankThatCannotBeSavedWritesNothing()
    {
        using var stream = new MemoryStream();
        var bank = ItemBank.FromDifficulty(["ball", "do\ud800g"], [1, 1], [0, 0]);

        var name = Assert.Throws<NotSupportedException>(() => bank.Save(stream));
        var limit = Assert.Throws<NotSupportedException>(() => MakeBank().Save(stream, new SavedFileLimits { MaxFileBytes = 100 }));

        Assert.Equal("InvalidText. The name of the item at place 1 has an unpaired surrogate.", name.Message);
        Assert.StartsWith("LimitExceeded. ", limit.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
        Assert.Throws<ArgumentNullException>("destination", () => bank.Save(null!));
        Assert.Throws<ArgumentNullException>("source", () => ItemBank.Load(null!));
    }

    [Fact]
    public void ALoaderReadsToTheEndOfAStreamThatCannotSeek()
    {
        var bytes = Save(MakeBank());
        using var stream = new SavedFitFile.ForwardOnlyStream(bytes);

        var bank = ItemBank.Load(stream);

        Assert.Equal(bytes, Save(bank));
        Assert.Equal(0, stream.Read(new byte[1]));
        Assert.Throws<FormatException>(() => ItemBank.Load(new MemoryStream(bytes), new SavedFileLimits { MaxFileBytes = 100 }));
        var info = SavedFileInfo.Read(new MemoryStream(bytes));
        Assert.Equal(("axiotypic.item-bank", 1, SavedTrainingData.None), (info.Format, info.Version, info.TrainingData));
        Assert.Equal(SavedTrainingData.None, bank.TrainingData);
    }

    /// <summary>Finds a text in the bytes of a file.</summary>
    internal static bool Has(byte[] bytes, string text) => bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

    internal static byte[] Save(ItemBank bank)
    {
        using var stream = new MemoryStream();
        bank.Save(stream);
        return stream.ToArray();
    }

    internal static long Bits(double value) => BitConverter.DoubleToInt64Bits(value);

    private static ItemBank Load(byte[] bytes) => ItemBank.Load(new MemoryStream(bytes));

    private static ItemBank MakeBank() => ItemBank.FromDifficulty(s_words, s_discrimination, s_difficulty);

    private static string MakeContent(string prior) => $$"""
        {"format":"axiotypic.item-bank","version":1,"model":"twoParameterLogistic","items":["ball","dog","milk"],"discrimination":{"array":"discrimination"},"difficulty":{"array":"difficulty"},"prior":{{prior}}}
        """;

    private static Dictionary<string, (Array Values, int[] Shape)> MakeArrays() => new()
    {
        ["discrimination"] = (s_discrimination, [3]),
        ["difficulty"] = (s_difficulty, [3]),
    };

    private static byte[] MakeFile(string prior) => SavedFitFile.Wrap(MakeContent(prior), MakeArrays());

    private static void Fails(string word, string content)
    {
        var thrown = Assert.Throws<FormatException>(() => Load(SavedFitFile.Wrap(content, MakeArrays())));
        Assert.StartsWith(word + ". ", thrown.Message, StringComparison.Ordinal);
    }
}

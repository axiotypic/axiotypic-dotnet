// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class SavedItemFitTests
{
    private const string Bank = """
        "bank":{"format":"axiotypic.item-bank","version":1,"model":"twoParameterLogistic","items":["ball","dog","milk"],"discrimination":{"array":"bank.discrimination"},"difficulty":{"array":"bank.difficulty"},"prior":{"kind":"normal","mean":0,"standardDeviation":1}},
        """;

    private const string Errors = """
        "discriminationErrors":{"array":"discriminationErrors"},"difficultyErrors":{"array":"difficultyErrors"},
        """;

    private const string Counts = """
        "answers":{"array":"answers"},"yesAnswers":{"array":"yesAnswers"}
        """;

    private const string Unresolved = """
        ,"unresolved":[{"name":"rare","reason":"tooFewAnswers","answers":40,"yesAnswers":2},{"name":"odd","reason":"noPositiveDiscrimination","answers":35,"yesAnswers":20}]
        """;

    // Over all 50 people, ability has a mean of 0 and a standard deviation of 1.
    private const string Groups = """
        ,"groups":[{"name":"younger","people":30,"mean":-0.54,"standardDeviation":0.84},{"name":"older","people":20,"mean":0.81,"standardDeviation":0.59}]
        """;

    private const string NormalPrior = """{"kind":"normal","mean":0,"standardDeviation":1}""";

    private const string MixedPrior = """
        {"kind":"mixture","curves":[{"weight":0.6,"logWeight":-0.5108256237659907,"mean":-0.54,"standardDeviation":0.84},{"weight":0.4,"logWeight":-0.916290731874155,"mean":0.81,"standardDeviation":0.59}]}
        """;

    private const string BentPrior = """
        {"kind":"bentNormal","tilt":-1.2,"split":2.5,"center":1.1670966107428549,"scale":0.5768527171790574}
        """;

    // A fit with errors, one with groups and one with an estimated shape.
    private static readonly string s_plain =
        Start("rasch", "normal") + Bank + Errors + Counts + Unresolved + "}";

    private static readonly string s_grouped = Start("twoParameter", "normal") +
        SavedFitFile.Replace(Bank, NormalPrior, MixedPrior) + Counts + Groups + "}";

    private static readonly string s_bent = Start("twoParameter", "estimated") +
        SavedFitFile.Replace(Bank, NormalPrior, BentPrior) + Counts + "}";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Version 1 of the library's writer made each file in SavedFiles from the text and the arrays in this class.
    public static TheoryData<string> Files => ["plain", "grouped", "bent"];

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void ALoadedFitIsTheSame(ItemModel model)
    {
        var bank = ItemFitTests.MakeBank(12);
        var sample = bank.Simulate(800, seed: 90, cancellationToken: Token);
        var rows = new AnswerRows().Add(sample);
        for (var person = 0; person < sample.People.Count; person++)
        {
            rows.Add(sample.People[person], "rare", person < 3 ? 1 : 0);
        }

        var plain = ItemResponseModel.Fit(rows.ToResponses(), model, cancellationToken: Token).GetFitOrThrow();
        CheckSame(plain);
        Assert.True(plain.HasErrors);
        Assert.Single(plain.Unresolved);

        var everyone = sample.People.ToDictionary(person => person, _ => "everyone");
        var one = ItemResponseModel.Fit(sample, model, everyone, cancellationToken: Token).GetFitOrThrow();
        CheckSame(one);
        Assert.True(one.HasErrors);
        Assert.Single(one.Groups);

        var grouped = GroupedAnswers.Simulate(bank, seed: 91, [("one", 400, -0.7, 0.8), ("two", 300, 0.6, 0.7), ("three", 200, 0.9, 1.1)],
            (_, _, _) => true);
        CheckSame(ItemResponseModel.Fit(grouped.Responses, model, grouped.Groups, cancellationToken: Token).GetFitOrThrow());

        var skewed = bank.WithPrior(AbilityPrior.Bent(new BentNormal(-2, 3))).Simulate(1_500, seed: 70, cancellationToken: Token);
        CheckSame(ItemResponseModel.Fit(skewed, model, AbilityShape.Estimated, cancellationToken: Token).GetFitOrThrow());

        static void CheckSame(ItemFit saved)
        {
            var bytes = Save(saved);
            var loaded = Load(bytes);
            Assert.Equal(Describe(saved), Describe(loaded));
            Assert.Equal(saved.Items.Select(DescribeItem), loaded.Items.Select(DescribeItem));
            Assert.Equal(saved.Groups.Select(DescribeGroup), loaded.Groups.Select(DescribeGroup));
            Assert.Equal(saved.Unresolved.Select(item => (item.Name, item.Reason, item.AnswerCount, item.YesCount)),
                loaded.Unresolved.Select(item => (item.Name, item.Reason, item.AnswerCount, item.YesCount)));
            Assert.Equal(saved.ToString(), loaded.ToString());
            Assert.Equal(bytes, Save(loaded));

            // The bank of a loaded fit is the bank of the fit, bit for bit.
            Assert.Equal(SavedItemBankTests.Save(saved.Bank), SavedItemBankTests.Save(loaded.Bank));
        }

        static object Describe(ItemFit fit) => (fit.Model, fit.Shape, fit.HasErrors, SavedItemBankTests.Bits(fit.LogLikelihood),
            fit.PersonCount, fit.NodeCount, fit.LinkedSetCount);

        static object DescribeItem(FittedItem item) => (item.Name, SavedItemBankTests.Bits(item.Discrimination),
            SavedItemBankTests.Bits(item.Difficulty), SavedItemBankTests.Bits(item.DiscriminationError),
            SavedItemBankTests.Bits(item.DifficultyError), item.AnswerCount, item.YesCount);

        static object DescribeGroup(AbilityGroup group) => (group.Name, group.PersonCount, SavedItemBankTests.Bits(group.Mean),
            SavedItemBankTests.Bits(group.StandardDeviation));
    }

    [Fact]
    public void NeitherFileHasTheNameOfAPerson()
    {
        var bank = ItemFitTests.MakeBank(6);
        var sample = bank.Simulate(400, seed: 92, cancellationToken: Token);
        var rows = new AnswerRows();
        var groups = new Dictionary<string, string>();
        for (var person = 0; person < sample.People.Count; person++)
        {
            var name = $"Zelda-{person:D3}-Smith";
            groups.Add(name, person % 2 == 0 ? "morning" : "evening");
            var (items, answers) = sample.GetAnswers(person);
            for (var i = 0; i < items.Length; i++)
            {
                rows.Add(name, sample.Items[items.Span[i]], answers.Span[i] ? 1 : 0);
            }
        }

        var fit = ItemResponseModel.Fit(rows.ToResponses(), ItemModel.TwoParameter, groups, cancellationToken: Token).GetFitOrThrow();
        var (fitFile, bankFile) = (Save(fit), SavedItemBankTests.Save(fit.Bank));

        foreach (var file in new[] { fitFile, bankFile })
        {
            Assert.All(fit.Items, item => Assert.True(SavedItemBankTests.Has(file, item.Name)));
            Assert.All(groups.Keys, name => Assert.False(SavedItemBankTests.Has(file, name)));
            Assert.False(SavedItemBankTests.Has(file, "Zelda"));
            Assert.False(SavedItemBankTests.Has(file, "Smith"));
        }

        // Only the file of the fit has the groups.
        Assert.True(SavedItemBankTests.Has(fitFile, "morning"));
        Assert.False(SavedItemBankTests.Has(bankFile, "morning"));
        Assert.Equal(SavedTrainingData.None, fit.TrainingData);
        Assert.Equal(("axiotypic.item-response-fit", 1, SavedTrainingData.None), Read(SavedFileInfo.Read(new MemoryStream(fitFile))));

        static (string, int, SavedTrainingData?) Read(SavedFileInfo info) => (info.Format, info.Version, info.TrainingData);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void TheFileHoldsTheDocumentedFields(string name)
    {
        var content = GetContent(name);

        Assert.Equal(content, SavedFitFile.ContentText(Save(Load(MakeFile(content)))));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void AFileOfVersionOneLoads(string name)
    {
        var bytes = File.ReadAllBytes($"SavedFiles/{name}.v1.fit");
        var fit = Load(bytes);

        Assert.Equal(bytes, Save(fit));
        Assert.Equal(GetContent(name), SavedFitFile.ContentText(bytes));
        Assert.Equal((-88.25, 50, 61, 1), (fit.LogLikelihood, fit.PersonCount, fit.NodeCount, fit.LinkedSetCount));
        Assert.Equal((name == "plain", name == "grouped" ? 2 : 0, name == "plain" ? 2 : 0),
            (fit.HasErrors, fit.Groups.Count, fit.Unresolved.Count));
        Assert.Equal((name == "bent" ? AbilityShape.Estimated : AbilityShape.Normal, name == "plain" ? ItemModel.Rasch : ItemModel.TwoParameter),
            (fit.Shape, fit.Model));
        var milk = fit.Items[2];
        Assert.Equal(("milk", 1.5, 0.7, 48, 15),
            (milk.Name, milk.Discrimination, milk.Difficulty, milk.AnswerCount, milk.YesCount));
        Assert.Equal(name == "plain" ? (0.2, 0.3) : (double.NaN, double.NaN), (milk.DiscriminationError, milk.DifficultyError));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void AShortOrChangedFileIsAnError(string name)
    {
        var bytes = File.ReadAllBytes($"SavedFiles/{name}.v1.fit");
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
    [InlineData("UnknownFormat", "axiotypic.item-response-fit", "axiotypic.item-bank")]
    [InlineData("UnknownFormat", "axiotypic.item-bank", "axiotypic.item-response-fit")]
    [InlineData("UnknownVersion", "fit\",\"version\":1", "fit\",\"version\":2")]
    [InlineData("UnknownVersion", "bank\",\"version\":1", "bank\",\"version\":2")]
    [InlineData("UnknownType", "\"rasch\"", "\"threeParameter\"")]
    [InlineData("UnknownType", "\"shape\":\"normal\"", "\"shape\":\"flat\"")]
    [InlineData("UnknownType", "noPositiveDiscrimination", "unknown")]
    [InlineData("MissingField", "\"nodes\":61,", "")]
    [InlineData("UnknownField", "\"nodes\"", "\"persons\":[],\"nodes\"")]
    [InlineData("RepeatedField", "\"nodes\"", "\"nodes\":61,\"nodes\"")]
    [InlineData("InvalidValue", "\"nodes\":61", "\"nodes\":null")]
    [InlineData("InvalidValue", "\"nodes\":61", "\"nodes\":0")]
    [InlineData("InvalidValue", "\"nodes\":61", "\"nodes\":61.5")]
    [InlineData("InvalidValue", "\"linkedSets\":1", "\"linkedSets\":4")]
    [InlineData("InvalidValue", "\"logLikelihood\":-88.25", "\"logLikelihood\":\"NaN\"")]
    [InlineData("RepeatedKey", "\"dog\"", "\"ball\"")]
    [InlineData("RepeatedKey", "\"rare\"", "\"ball\"")]
    [InlineData("RepeatedKey", "\"rare\"", "\"odd\"")]
    [InlineData("InvalidValue", "\"rare\"", "\"\"")]
    [InlineData("InvalidValue", "\"yesAnswers\":2}", "\"yesAnswers\":41}")]
    [InlineData("UnknownField", "\"reason\":\"tooFewAnswers\"", "\"reason\":\"tooFewAnswers\",\"error\":1")]
    [InlineData("InvalidValue", "\"people\":50", "\"people\":47")]
    [InlineData("InvalidValue", "\"people\":50", "\"people\":144")]
    [InlineData("InvalidValue", "\"mean\":0,", "\"mean\":0.1,")]
    [InlineData("InvalidValue", "\"shape\":\"normal\"", "\"shape\":\"estimated\"")]
    public void ABadFieldIsAnError(string word, string old, string replacement) =>
        Fails(word, SavedFitFile.Replace(s_plain, old, replacement));

    [Fact]
    public void AListThatIsPresentCannotBeEmpty()
    {
        Fails("InvalidValue", SavedFitFile.Replace(s_plain, Unresolved, ",\"unresolved\":[]"));
        Fails("InvalidValue", SavedFitFile.Replace(s_grouped, Groups, ",\"groups\":[]"));
    }

    [Fact]
    public void AFitWithOneNormalCurveNeedsItsErrors()
    {
        Fails("MissingField", SavedFitFile.Replace(s_plain, Errors, ""));
        Fails("MissingField", SavedFitFile.Replace(s_plain, "\"difficultyErrors\":{\"array\":\"difficultyErrors\"},", ""));
    }

    [Theory]
    [InlineData("grouped")]
    [InlineData("bent")]
    public void AFitThatGivesNoErrorsCannotHaveThem(string name)
    {
        var content = GetContent(name);
        var (first, second) = ("\"discriminationErrors\":{\"array\":\"discriminationErrors\"},", "\"difficultyErrors\":{\"array\":\"difficultyErrors\"},");

        Assert.False(Load(MakeFile(content)).HasErrors);
        Assert.All([first + second, first, second], errors =>
            Fails("InvalidValue", SavedFitFile.Replace(content, "\"answers\":", errors + "\"answers\":")));
    }

    [Fact]
    public void ARaschFitHasOneErrorForItsDiscrimination()
    {
        var arrays = MakeArrays(s_plain);
        arrays["discriminationErrors"] = (new[] { 0.2, 0.25, 0.3 }, [3]);

        Fails("InvalidValue", s_plain, arrays);
        Assert.Equal([0.2, 0.25, 0.3], Load(SavedFitFile.Wrap(SavedFitFile.Replace(s_plain, "\"rasch\"", "\"twoParameter\""), arrays))
            .Items.Select(item => item.DiscriminationError));
    }

    [Theory]
    [InlineData("\"mean\":0.81", "\"mean\":0.8")]
    [InlineData("\"mean\":0.81", "\"mean\":0.81001")]
    [InlineData("\"standardDeviation\":0.59", "\"standardDeviation\":0.6")]
    [InlineData("\"standardDeviation\":0.59", "\"standardDeviation\":0.59001")]
    public void TheGroupsTogetherHaveTheScaleOfAFit(string old, string replacement)
    {
        // The group and its curve in the bank change together, so they still agree.
        Assert.Equal(3, s_grouped.Split(old).Length);
        var content = s_grouped.Replace(old, replacement, StringComparison.Ordinal);

        var thrown = Assert.Throws<FormatException>(() => Load(MakeFile(content)));

        Assert.Equal("InvalidValue. Expected a mean of 0 and a standard deviation of 1 over everyone at $.content.groups.", thrown.Message);
    }

    [Theory]
    [InlineData("RepeatedKey", "\"older\"", "\"younger\"")]
    [InlineData("InvalidValue", "\"older\"", "\"\"")]
    [InlineData("InvalidValue", "\"people\":30", "\"people\":29")]
    [InlineData("InvalidValue", "\"people\":30,\"mean\":-0.54,\"standardDeviation\":0.84},{\"name\":\"older\",\"people\":20", "\"people\":29,\"mean\":-0.54,\"standardDeviation\":0.84},{\"name\":\"older\",\"people\":21")]
    [InlineData("InvalidValue", "\"people\":30,\"mean\":-0.54", "\"people\":30,\"mean\":-0.5")]
    [InlineData("InvalidValue", "\"people\":30,\"mean\":-0.54,\"standardDeviation\":0.84", "\"people\":30,\"mean\":-0.54,\"standardDeviation\":1")]
    [InlineData("InvalidValue", ",{\"name\":\"older\",\"people\":20,\"mean\":0.81,\"standardDeviation\":0.59}", "")]
    [InlineData("InvalidValue", "\"shape\":\"normal\"", "\"shape\":\"estimated\"")]
    public void ABadGroupIsAnError(string word, string old, string replacement) =>
        Fails(word, SavedFitFile.Replace(s_grouped, old, replacement));

    [Fact]
    public void TheGroupsHaveAllThePeople()
    {
        // The shares of the groups stay the same, so the prior still agrees with them.
        var half = SavedFitFile.Replace(SavedFitFile.Replace(s_grouped, "\"people\":30", "\"people\":15"), "\"people\":20", "\"people\":10");

        var thrown = Assert.Throws<FormatException>(() => Load(MakeFile(half)));

        Assert.Equal("InvalidValue. Expected groups that together have all the people at $.content.groups.", thrown.Message);
    }

    [Fact]
    public void ABentCurveNeedsAnEstimatedShape() =>
        Fails("InvalidValue", SavedFitFile.Replace(s_bent, "\"shape\":\"estimated\"", "\"shape\":\"normal\""));

    [Fact]
    public void TheOnlyGroupHasTheCurveOfEveryone()
    {
        const string One = """
            ,"groups":[{"name":"all","people":50,"mean":0,"standardDeviation":1}]}
            """;
        var content = s_plain[..^1] + One;

        Assert.Equal("all", Load(MakeFile(content)).Groups[0].Name);
        Fails("InvalidValue", SavedFitFile.Replace(content, "\"people\":50,\"mean\":0", "\"people\":50,\"mean\":0.1"));
        Fails("InvalidValue", SavedFitFile.Replace(content, "\"standardDeviation\":1}]", "\"standardDeviation\":0.9}]"));
    }

    [Theory]
    [InlineData("answers", new[] { 50, 51, 48 })]
    [InlineData("answers", new[] { 50, 0, 48 })]
    [InlineData("answers", new[] { 16, 17, 16 })]
    [InlineData("yesAnswers", new[] { 30, 46, 15 })]
    [InlineData("yesAnswers", new[] { 30, -1, 15 })]
    public void ABadCountIsAnError(string array, int[] values)
    {
        var arrays = MakeArrays(s_plain);
        arrays[array] = (values, [3]);

        Fails("InvalidValue", s_plain, arrays);
    }

    [Theory]
    [InlineData("discriminationErrors", double.NaN)]
    [InlineData("discriminationErrors", -0.1)]
    [InlineData("difficultyErrors", double.PositiveInfinity)]
    [InlineData("bank.discrimination", 1.25)]
    public void ABadNumberIsAnError(string array, double value)
    {
        var arrays = MakeArrays(s_plain);
        arrays[array] = (new[] { 1.5, value, 1.5 }, [3]);

        Fails("InvalidValue", s_plain, arrays);
    }

    [Theory]
    [InlineData("rasch", 1)]
    [InlineData("twoParameter", 2)]
    public void AFitNeedsEnoughItems(string model, int count)
    {
        var content = SavedFitFile.Replace(s_plain.Replace("\"rasch\"", $"\"{model}\"", StringComparison.Ordinal),
            "[\"ball\",\"dog\",\"milk\"]", count == 1 ? "[\"ball\"]" : "[\"ball\",\"dog\"]");
        var arrays = MakeArrays(content).ToDictionary(entry => entry.Key, entry =>
        {
            var values = Array.CreateInstance(entry.Value.Values.GetType().GetElementType()!, count);
            Array.Copy(entry.Value.Values, values, count);
            return (values, new[] { count });
        });

        Fails("InvalidValue", content, arrays);
    }

    [Fact]
    public void AFitThatCannotBeSavedWritesNothing()
    {
        using var stream = new MemoryStream();
        var plain = Load(MakeFile(s_plain));

        Check("InvalidText. The name of the item at place 1 has an unpaired surrogate.",
            Change(items: [.. plain.Items.Select((item, i) => i == 1 ? Rename(item) : item)]));
        Check("InvalidText. The name of the group at place 0 has an unpaired surrogate.",
            Change(groups: [new AbilityGroup("\ud800", 50, 0, 1)]));
        Check("InvalidText. The name of the item set aside at place 0 has an unpaired surrogate.",
            Change(unresolved: [new UnresolvedItem("\udc00", UnresolvedReason.TooFewAnswers, 4, 0)]));
        Check("InvalidValue. The numbers in 'difficultyErrors' must be finite and not negative.",
            Change(items: [.. plain.Items.Select(item => new FittedItem(item.Name, 1, 0, 0.1, double.NaN, 50, 25))]));
        Check("LimitExceeded. ", plain, new SavedFileLimits { MaxFileBytes = 100 });
        Assert.Throws<ArgumentNullException>("destination", () => plain.Save(null!));
        Assert.Throws<ArgumentNullException>("source", () => ItemFit.Load(null!));

        void Check(string message, ItemFit fit, SavedFileLimits? limits = null)
        {
            var thrown = Assert.Throws<NotSupportedException>(() => fit.Save(stream, limits));
            Assert.StartsWith(message, thrown.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }

        ItemFit Change(FittedItem[]? items = null, AbilityGroup[]? groups = null, UnresolvedItem[]? unresolved = null) =>
            new(plain.Model, plain.Shape, [.. items ?? [.. plain.Items]], [.. groups ?? []], [.. unresolved ?? []],
                AbilityPrior.StandardNormal, -88.25, 50, 61, 1);

        static FittedItem Rename(FittedItem item) => new("do\ud800g", item.Discrimination, item.Difficulty, item.DiscriminationError,
            item.DifficultyError, item.AnswerCount, item.YesCount);
    }

    [Fact]
    public void ABankLoaderNamesTheOtherFormat()
    {
        var thrown = Assert.Throws<FormatException>(() => ItemBank.Load(new MemoryStream(MakeFile(s_plain))));

        Assert.StartsWith("UnknownFormat. ", thrown.Message, StringComparison.Ordinal);
    }

    private static byte[] Save(ItemFit fit)
    {
        using var stream = new MemoryStream();
        fit.Save(stream);
        return stream.ToArray();
    }

    private static ItemFit Load(byte[] bytes) => ItemFit.Load(new MemoryStream(bytes));

    private static string GetContent(string name) => name switch
    {
        "plain" => s_plain,
        "grouped" => s_grouped,
        _ => s_bent,
    };

    private static string Start(string model, string shape) => $$"""
        {"format":"axiotypic.item-response-fit","version":1,"model":"{{model}}","shape":"{{shape}}","people":50,"nodes":61,"linkedSets":1,"logLikelihood":-88.25,
        """;

    private static byte[] MakeFile(string content) => SavedFitFile.Wrap(content, MakeArrays(content));

    private static Dictionary<string, (Array Values, int[] Shape)> MakeArrays(string content)
    {
        var arrays = new Dictionary<string, (Array, int[])>
        {
            ["bank.discrimination"] = (new[] { 1.5, 1.5, 1.5 }, [3]),
            ["bank.difficulty"] = (new[] { -1.6, 0.25, 0.7 }, [3]),
            ["discriminationErrors"] = (new[] { 0.2, 0.2, 0.2 }, [3]),
            ["difficultyErrors"] = (new[] { 0.4, 0.25, 0.3 }, [3]),
            ["answers"] = (new[] { 50, 45, 48 }, [3]),
            ["yesAnswers"] = (new[] { 40, 22, 15 }, [3]),
        };

        // A file cannot have an array that its text does not name.
        return arrays.Where(entry => content.Contains($"\"array\":\"{entry.Key}\"", StringComparison.Ordinal))
            .ToDictionary(entry => entry.Key, entry => entry.Value);
    }

    private static void Fails(string word, string content, Dictionary<string, (Array Values, int[] Shape)>? arrays = null)
    {
        var thrown = Assert.Throws<FormatException>(() => Load(SavedFitFile.Wrap(content, arrays ?? MakeArrays(content))));
        Assert.StartsWith(word + ". ", thrown.Message, StringComparison.Ordinal);
    }
}

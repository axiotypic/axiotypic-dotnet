// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Modeling;

public sealed class SavedSchemaTests
{
    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string VersionOne =
        """{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[""" +
        """{"name":"age","kind":"continuous","type":"float64","center":10.25,"divisor":2},""" +
        """{"name":"site","kind":"categorical","type":"string","comparer":"ordinalIgnoreCase","keys":["North","South","East"],"coding":"treatment","reference":1}]""" +
        ""","terms":[[0],[1],[0,1]]""" +
        ""","columns":["Intercept","age","site[North]","site[East]","age:site[North]","age:site[East]"]}""";

    private const string VersionOneVarying =
        """{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[""" +
        """{"name":"x","kind":"continuous","type":"float64","center":0,"divisor":1}],"terms":[[0]],"columns":["Intercept","x"]""" +
        ""","groups":[{"name":"g","type":"int32","comparer":"default","keys":[3,1,2]}]""" +
        ""","designs":[{"intercept":false,"inputs":[""" +
        """{"name":"z","kind":"continuous","type":"float64","center":0.5,"divisor":1}],"terms":[[0]],"columns":["z"]}]""" +
        ""","varying":[{"group":0,"covariance":"unstructured"},{"group":0,"design":0,"covariance":"diagonal"}]}""";

    // Reading or looking up this name again for each use takes seconds. Doing so once takes milliseconds.
    private const int LongName = 4_000_000;
    private const int ManyUses = 2_000;

    [Fact]
    public void AFileHasTheDocumentedText()
    {
        var site = Series.Create(["South", "north"], name: "site",
            categories: CategorySet.Create(new HashSet<string>(["North", "South", "East"], StringComparer.OrdinalIgnoreCase)));
        var schema = new DesignMatrixBuilder().Intercept()
            .Continuous("age", [10d, 12], Center.At(10.25), Scale.By(2))
            .Categorical(site, Coding.Treatment("South"), ["North", "South", "East"])
            .Interaction("age", "site").Build().Schema;
        var bytes = Save(schema);

        Assert.Equal(Wrap(VersionOne), bytes);
        Assert.Equal(SavedTrainingData.None, schema.TrainingData);

        var loaded = Load(VersionOne);
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
        Assert.Equal(["Intercept", "age", "site[North]", "site[East]", "age:site[North]", "age:site[East]"],
            loaded.Columns.Select(column => column.DisplayName));
        ReadOnlyDataFrame rows =
        [
            ReadOnlySeries.Create([12.25, 8.25], name: "age"),
            ReadOnlySeries.Create(["NORTH", "south"], name: "site"),
        ];
        var design = loaded.Transform(rows);
        Assert.Equal([1, 1, 1, 0, 1, 0], design.RowSpan(0).ToArray());
        Assert.Equal([1, -1, 0, 0, -0.0, -0.0], design.RowSpan(1).ToArray());
    }

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        var bytes = Wrap(VersionOne);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.design-schema", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    public static TheoryData<string> Examples => [.. ExampleSchemas.Keys];

    [Theory]
    [MemberData(nameof(Examples))]
    public void NewRowsKeepTheirBits(string example)
    {
        var schema = ExampleSchemas[example]();
        var bytes = Save(schema);
        using var forwardOnly = new ForwardOnlyStream(bytes);
        var loaded = DesignSchema.Load(forwardOnly);

        Assert.NotSame(schema, loaded);
        Assert.Equal(bytes, Save(loaded));
        Assert.Equal(schema.Columns.Select(column => (column.Index, column.TermId, column.DisplayName)),
            loaded.Columns.Select(column => (column.Index, column.TermId, column.DisplayName)));
        Assert.Equal(schema.Terms.Select(term => (term.Kind, term.Name)), loaded.Terms.Select(term => (term.Kind, term.Name)));
        AssertSameBits(Transform(schema), Transform(loaded));

        static DesignMatrix Transform(DesignSchema schema) =>
            schema.Inputs.Count == 0 ? schema.Transform(3) : schema.Transform(NewRows());
    }

    [Fact]
    public void ANegativeZeroCenterKeepsItsSign()
    {
        var schema = new DesignMatrixBuilder().Continuous("x", [1d], Center.At(-0.0)).Build().Schema;
        ReadOnlyDataFrame rows = [ReadOnlySeries.Create([-0.0], name: "x")];
        var expected = schema.Transform(rows);
        Assert.False(double.IsNegative(expected[0, 0]));
        AssertSameBits(expected, Reload(schema).Transform(rows));
    }

    [Fact]
    public void EveryNumericTypeLoads()
    {
        Check<Half>("float16");
        Check<float>("float32");
        Check<double>("float64");
        Check<decimal>("decimal");
        Check<sbyte>("int8");
        Check<short>("int16");
        Check<int>("int32");
        Check<long>("int64");
        Check<byte>("uint8");
        Check<ushort>("uint16");
        Check<uint>("uint32");
        Check<ulong>("uint64");
        Check<NaFloat<Half>>("na_float16");
        Check<NaFloat<float>>("na_float32");
        Check<NaFloat<double>>("na_float64");
        Check<NaInt<sbyte>>("na_int8");
        Check<NaInt<short>>("na_int16");
        Check<NaInt<int>>("na_int32");
        Check<NaInt<long>>("na_int64");
        Check<NaInt<byte>>("na_uint8");
        Check<NaInt<ushort>>("na_uint16");
        Check<NaInt<uint>>("na_uint32");
        Check<NaInt<ulong>>("na_uint64");

        static void Check<T>(string name) where T : unmanaged, INumberBase<T>
        {
            T[] values = [T.Zero, T.One, T.CreateChecked(7)];
            var schema = new DesignMatrixBuilder()
                .Continuous<T>("x", values, Center.Mean, Scale.SampleStandardDeviation).Build().Schema;
            Assert.Contains($"\"type\":\"{name}\"", Content(Save(schema)), StringComparison.Ordinal);
            var loaded = Reload(schema);
            Assert.IsType<ContinuousInput<T>>(loaded.Inputs[0]);
            ReadOnlyDataFrame rows = [ReadOnlySeries.Create([T.CreateChecked(5), T.One], name: "x")];
            AssertSameBits(schema.Transform(rows), loaded.Transform(rows));
        }
    }

    [Fact]
    public void EveryKeyTypeLoads()
    {
        Check<string>("string", "ordinal", "", "a", "A", "\u00e9", "e\u0301", "\ud83d\ude00", "\"\\\n<");
        Check<NaValue<string>>("na_string", "ordinal", "", "a", "A");
        Check<bool>("bool", "default", true, false);
        Check<NaValue<bool>>("na_bool", "default", true, false);
        CheckInteger<sbyte>("int8");
        CheckInteger<short>("int16");
        CheckInteger<int>("int32");
        CheckInteger<long>("int64");
        CheckInteger<byte>("uint8");
        CheckInteger<ushort>("uint16");
        CheckInteger<uint>("uint32");
        CheckInteger<ulong>("uint64");

        static void CheckInteger<T>(string name) where T : unmanaged, IBinaryInteger<T>, IMinMaxValue<T>
        {
            Check(name, "default", T.MaxValue, T.One, T.MinValue);
            Check<NaInt<T>>("na_" + name, "default", new(T.MaxValue - T.One), new(T.One), new(T.MinValue));
        }

        static void Check<T>(string name, string comparer, params T[] keys) where T : notnull, IEquatable<T>
        {
            var schema = new DesignMatrixBuilder().Categorical<T>("x", keys, keys, Coding.Sum()).Build().Schema;
            Assert.Contains($"\"type\":\"{name}\",\"comparer\":\"{comparer}\"", Content(Save(schema)), StringComparison.Ordinal);
            var loaded = Reload(schema);
            Assert.Equal(keys, Assert.IsType<CategoricalInput<T>>(loaded.Inputs[0]).Levels.Keys);
            ReadOnlyDataFrame rows = [ReadOnlySeries.Create(keys.Reverse().ToArray(), name: "x")];
            AssertSameBits(schema.Transform(rows), loaded.Transform(rows));
        }
    }

    [Fact]
    public void MissingAndUnknownKeysBehaveTheSameAfterAReload()
    {
        Check(["North", "South"], ["North", "north"], StringComparer.Ordinal);
        Check(["North", "South"], ["south", "West"], StringComparer.OrdinalIgnoreCase);

        var numbers = new DesignMatrixBuilder().Categorical("k", [1, 2], [1, 2], Coding.Treatment(1)).Build().Schema;
        AssertSameFailure(numbers, [ReadOnlySeries.Create([1, 3], name: "k")]);
        AssertSameFailure(numbers, [ReadOnlySeries.Create([1L, 2], name: "k")]);
        AssertSameFailure(numbers, [ReadOnlySeries.Create([1, 2], name: "other")]);

        // A missing key marks its row and does not fail.
        NaValue<string>[] optional = ["a", "b"];
        AssertSameMissingRow(new DesignMatrixBuilder().Categorical<NaValue<string>>("k", optional, optional, Coding.Treatment(optional[0])).Build().Schema,
            [ReadOnlySeries.Create(new NaValue<string>[] { "b", default, "a" }, name: "k")]);
        string[] keys = ["a", "b"];
        AssertSameMissingRow(Keyed(new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase), keys),
            [ReadOnlySeries.Create(["b", null!, "A"], name: "k")]);

        static void Check(string[] keys, string[] values, StringComparer comparer) =>
            AssertSameFailure(Keyed(new HashSet<string>(keys, comparer), keys), [ReadOnlySeries.Create(values, name: "k")]);

        static void AssertSameMissingRow(DesignSchema schema, ReadOnlyDataFrame rows)
        {
            var expected = schema.Transform(rows);
            Assert.Equal([new MissingObservation("k", 1)], expected.Missing);
            AssertSameBits(expected, Reload(schema).Transform(rows));
        }

        static void AssertSameFailure(DesignSchema schema, ReadOnlyDataFrame rows)
        {
            var before = Assert.ThrowsAny<ArgumentException>(() => schema.Transform(rows));
            var after = Assert.ThrowsAny<ArgumentException>(() => Reload(schema).Transform(rows));
            Assert.Equal((before.GetType(), before.Message), (after.GetType(), after.Message));
        }
    }

    [Fact]
    public void OrdinalComparersOfASetAreSaved()
    {
        string[] keys = ["b", "a"];
        AssertComparer("ordinal", Keyed(new HashSet<string>(keys), null));
        AssertComparer("ordinal", Keyed(new HashSet<string>(keys, StringComparer.Ordinal), null));
        AssertComparer("ordinal", Keyed(new SortedSet<string>(keys, StringComparer.Ordinal), null));
        AssertComparer("ordinalIgnoreCase", Keyed(new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase), null));
        AssertComparer("ordinalIgnoreCase", Keyed(new SortedSet<string>(keys, StringComparer.OrdinalIgnoreCase), null));

        var sorted = Series.Create([2, 1], name: "k", categories: CategorySet.Create(new SortedSet<int>([2, 1])));
        AssertComparer("default", new DesignMatrixBuilder().Categorical(sorted, Coding.Treatment(1)).Build().Schema);

        static void AssertComparer(string name, DesignSchema schema)
        {
            var bytes = Save(schema);
            Assert.Contains($"\"comparer\":\"{name}\"", Content(bytes), StringComparison.Ordinal);
            Assert.Equal(bytes, Save(Reload(schema)));
        }
    }

    [Fact]
    public void WhatCannotBeSavedFailsBeforeTheFirstByte()
    {
        string[] keys = ["b", "a"];
        AssertRejected("UnsupportedComparer", Keyed(new HashSet<string>(keys, StringComparer.InvariantCulture), null), "'k'");
        AssertRejected("UnsupportedComparer", Keyed(new HashSet<string>(keys, StringComparer.InvariantCultureIgnoreCase), null), "'k'");
        AssertRejected("UnsupportedComparer", Keyed(new SortedSet<string>(keys), null), "'k'");
        AssertRejected("UnsupportedComparer", Keyed(new HashSet<string>(keys, new FirstLetter()), null), nameof(FirstLetter));
        var odd = Series.Create([2, 1], name: "k", categories: CategorySet.Create(new HashSet<int>([2, 1], new Parity())));
        AssertRejected("UnsupportedComparer", new DesignMatrixBuilder().Categorical(odd, Coding.Treatment(1)).Build().Schema, nameof(Parity));

        AssertRejected("UnknownType",
            new DesignMatrixBuilder().Categorical("k", ['a', 'b'], ['a', 'b'], Coding.Treatment('a')).Build().Schema, "'k'");
        AssertRejected("UnknownType",
            new DesignMatrixBuilder().Categorical("k", [1.5, 2.5], [1.5, 2.5], Coding.Treatment(1.5)).Build().Schema, "'k'");
        AssertRejected("UnknownType", new DesignMatrixBuilder().Continuous("x", new Int128[] { 1, 2 }).Build().Schema, "'x'");

        AssertRejected("InvalidText", new DesignMatrixBuilder().Continuous("x\ud800", [1d]).Build().Schema, "surrogate");
        AssertRejected("InvalidText",
            new DesignMatrixBuilder().Categorical("k", ["a", "\udc00"], ["a", "\udc00"], Coding.Treatment("a")).Build().Schema, "surrogate");
        AssertRejected("LimitExceeded", ExampleSchemas["treatment"](), "columns", new SavedFileLimits { MaxColumns = 5 });
        AssertRejected("LimitExceeded", ExampleSchemas["treatment"](), "", new SavedFileLimits { MaxManifestBytes = 100 });

        static void AssertRejected(string word, DesignSchema schema, string text, SavedFileLimits? limits = null)
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => schema.Save(stream, limits));
            Assert.StartsWith(word + ". ", error.Message, StringComparison.Ordinal);
            Assert.Contains(text, error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Theory]
    [InlineData("UnknownFormat", "axiotypic.design-schema", "axiotypic.regression-fit")]
    [InlineData("UnknownVersion", "\"version\":1", "\"version\":2")]
    [InlineData("UnknownVersion", "\"version\":1", "\"version\":2,\"later\":0")]
    [InlineData("UnknownField", "\"intercept\":true", "\"intercept\":true,\"later\":0")]
    [InlineData("UnknownField", "\"divisor\":2", "\"divisor\":2,\"later\":0")]
    [InlineData("UnknownField", "\"reference\":1", "\"reference\":1,\"later\":0")]
    [InlineData("UnknownField", "\"coding\":\"treatment\"", "\"coding\":\"sum\"")]
    [InlineData("MissingField", "\"intercept\":true,", "")]
    [InlineData("MissingField", ",\"divisor\":2", "")]
    [InlineData("MissingField", ",\"reference\":1", "")]
    [InlineData("RepeatedField", "\"intercept\":true", "\"intercept\":true,\"intercept\":true")]
    [InlineData("InvalidValue", "\"intercept\":true", "\"intercept\":null")]
    [InlineData("InvalidValue", "\"intercept\":true", "\"intercept\":1")]
    [InlineData("InvalidValue", "\"name\":\"age\"", "\"name\":\" \"")]
    [InlineData("InvalidValue", "\"name\":\"site\"", "\"name\":\"age\"")]
    [InlineData("InvalidValue", "\"center\":10.25", "\"center\":1e999")]
    [InlineData("InvalidValue", "\"center\":10.25", "\"center\":\"NaN\"")]
    [InlineData("InvalidValue", "\"divisor\":2", "\"divisor\":0")]
    [InlineData("InvalidValue", "\"divisor\":2", "\"divisor\":-2")]
    [InlineData("InvalidValue", "\"North\",\"South\"", "\"North\",7")]
    [InlineData("InvalidValue", "[\"North\",\"South\",\"East\"]", "[]")]
    [InlineData("InvalidValue", "[0,1]", "[]")]
    [InlineData("InvalidValue", "[0,1]", "[0,1,1]")]
    [InlineData("InvalidValue", "[0,1]", "[0,0]")]
    [InlineData("InvalidValue", "[0,1]", "[0]")]
    [InlineData("InvalidValue", "[0,1]", "[0,1],[1,0]")]
    [InlineData("InvalidValue", "\"coding\":\"treatment\",\"reference\":1", "\"coding\":\"indicators\"")]
    [InlineData("UnknownType", "\"kind\":\"continuous\"", "\"kind\":\"spline\"")]
    [InlineData("UnknownType", "\"type\":\"float64\"", "\"type\":\"System.Double\"")]
    [InlineData("UnknownType", "\"type\":\"float64\"", "\"type\":\"string\"")]
    [InlineData("UnknownType", "\"type\":\"string\"", "\"type\":\"float64\"")]
    [InlineData("UnknownType", "\"type\":\"string\"", "\"type\":\"String\"")]
    [InlineData("UnknownType", "\"coding\":\"treatment\"", "\"coding\":\"helmert\"")]
    [InlineData("UnsupportedComparer", "ordinalIgnoreCase", "invariantCulture")]
    [InlineData("UnsupportedComparer", "ordinalIgnoreCase", "default")]
    [InlineData("UnsupportedComparer", "\"type\":\"string\"", "\"type\":\"na_string\"")]
    [InlineData("RepeatedKey", "\"East\"", "\"NORTH\"")]
    [InlineData("DimensionMismatch", "\"reference\":1", "\"reference\":3")]
    [InlineData("DimensionMismatch", "\"reference\":1", "\"reference\":-1")]
    [InlineData("DimensionMismatch", ",\"South\",\"East\"", "")]
    [InlineData("DimensionMismatch", "[0,1]", "[0,2]")]
    [InlineData("DimensionMismatch", ",[0,1]", "")]
    [InlineData("DimensionMismatch", "[0],", "")]
    [InlineData("DimensionMismatch", ",\"age:site[East]\"", "")]
    [InlineData("DimensionMismatch", "\"intercept\":true", "\"intercept\":false")]
    public void ABadFileFailsWithANamedError(string word, string old, string replacement)
    {
        var content = VersionOne.Replace(old, replacement, StringComparison.Ordinal);
        Assert.NotEqual(VersionOne, content);
        AssertWord(word, () => Load(content));
    }

    [Theory]
    [InlineData("\"type\":\"int32\"", "\"type\":\"uint8\"", "InvalidValue")] // 300 does not fit.
    [InlineData(",300]", ",1.5]", "InvalidValue")]
    [InlineData(",300]", ",3e2]", "InvalidValue")]
    [InlineData(",300]", ",\"300\"]", "InvalidValue")]
    [InlineData(",300]", ",1]", "RepeatedKey")]
    [InlineData("\"comparer\":\"default\"", "\"comparer\":\"ordinal\"", "UnsupportedComparer")]
    [InlineData("\"type\":\"int32\",\"comparer\":\"default\",\"keys\":[1,300]", "\"type\":\"na_uint8\",\"comparer\":\"default\",\"keys\":[1,255]", "InvalidValue")]
    [InlineData("[1,300]", "[1]", "DimensionMismatch")]
    public void ABadIntegerKeyFailsWithANamedError(string old, string replacement, string word)
    {
        var content = Content(Save(new DesignMatrixBuilder().Categorical("k", [1, 300], [1, 300], Coding.Treatment(1)).Build().Schema));
        _ = Load(content);
        Assert.Contains(old, content, StringComparison.Ordinal);
        AssertWord(word, () => Load(content.Replace(old, replacement, StringComparison.Ordinal)));
    }

    [Fact]
    public void ACutOrChangedFileFailsWithANamedError()
    {
        var bytes = Wrap(VersionOne);
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => LoadBytes(bytes[..length]));
        }

        AssertWord("TrailingData", () => LoadBytes([.. bytes, 0]));
        var center = Encoding.UTF8.GetString(bytes).IndexOf("10.25", StringComparison.Ordinal);
        bytes[center + 4] = (byte)'6';
        AssertWord("Damaged", () => LoadBytes(bytes));
        AssertWord("InvalidValue", () => LoadBytes(Wrap(VersionOne, "rows")));
    }

    [Fact]
    public void AWideInteractionFailsBeforeAnyColumnIsBuilt()
    {
        var keys = string.Join(",", Enumerable.Range(0, 20_000));
        string Input(string name) => $$"""{"name":"{{name}}","kind":"categorical","type":"int32","comparer":"default","keys":[{{keys}}],"coding":"sum"}""";
        var content = $$"""{"format":"axiotypic.design-schema","version":1,"intercept":true,"inputs":[{{Input("a")}},{{Input("b")}}],"terms":[[0],[1],[0,1]],"columns":["Intercept"]}""";
        AssertWord("LimitExceeded", () => Load(content));
        AssertWord("LimitExceeded", () => DesignSchema.Load(new MemoryStream(Wrap(VersionOne)), new() { MaxColumns = 5 }));
        Assert.Equal(6, DesignSchema.Load(new MemoryStream(Wrap(VersionOne)), new() { MaxColumns = 6 }).ColumnCount);
    }

    [Fact]
    public void TheWidthOfAllDesignsIsCheckedBeforeTheBlocks()
    {
        // The first design has one column, and a second one with two more would make three. The block has an error too, but
        // the reader must stop before it.
        var file = Wrap(VersionOneVarying
            .Replace("\"columns\":[\"z\"]}]", "\"columns\":[\"z\"]},{\"intercept\":true,\"inputs\":[" +
                "{\"name\":\"w\",\"kind\":\"continuous\",\"type\":\"float64\",\"center\":0,\"divisor\":1}]," +
                "\"terms\":[[0]],\"columns\":[\"Intercept\",\"w\"]}]", StringComparison.Ordinal)
            .Replace("diagonal", "unknown", StringComparison.Ordinal));
        AssertWord("LimitExceeded", () => Read(2));
        AssertWord("UnknownType", () => Read(3));

        ModelSchema Read(int columns) => SchemaFormat.Load(new MemoryStream(file), new() { MaxColumns = columns });
    }

    [Fact]
    public void InteractionsThatShareALongNameDoNotCopyIt()
    {
        // The name of an interaction joins two others. Here one copy for each would take 1.6 GB.
        const int Length = 400_000;
        const int Interactions = 2_000;
        var name = new string('n', Length);
        var bytes = Wrap(ManyInteractions(name, Interactions));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var schema = LoadBytes(bytes);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100L * bytes.Length);
        Assert.Equal(Interactions, schema.Terms.Count(term => term.Kind == TermKind.Interaction));
        Assert.Equal(name + ":b7", schema.Interaction(name, "b7").Name);
    }

    // A long name with many uses takes about as long as a long name with few uses and a short name with many.
    [Theory]
    [InlineData("blocks")]
    [InlineData("terms")]
    [InlineData("groups")]
    public void TheTimeToReadALongNameDoesNotDependOnItsUses(string example)
    {
        var name = new string('n', LongName);
        var both = File(name, ManyUses);
        var longName = File(name, 2);
        var manyUses = File("n", ManyUses);
        TimeRatio.AssertAtMost(10, () => Read(both, ManyUses), () =>
        {
            Read(longName, 2);
            Read(manyUses, ManyUses);
        });

        void Read(byte[] bytes, int uses)
        {
            if (example == "blocks")
            {
                AssertWord("InvalidValue", () => LoadModel(bytes));
            }
            else
            {
                Assert.Equal(example == "terms" ? 1 : uses, LoadModel(bytes).Varying.Count);
            }
        }

        byte[] File(string name, int uses)
        {
            var positions = Enumerable.Range(0, uses);
            var content = example switch
            {
                // Many blocks of one group. Only one can have the intercept, so the reader must also find the second.
                "blocks" => Design(true, "", "", 1) + Varying(Group(name), Enumerable.Repeat(0, uses)),
                "terms" => Design(true, string.Join(",", positions.Select(i => Continuous("b" + i))),
                    string.Join(",", positions.Select(i => $"[{i}]")), uses + 1) + Varying(Group(name), [0]),
                _ => Design(false, Continuous(name), "[0]", 1)
                    + Varying(string.Join(",", positions.Select(i => Group("g" + i))), positions),
            };
            return Wrap($$"""{"format":"axiotypic.design-schema","version":1,{{content}}}""");
        }

        static string Group(string name) => $$"""{"name":"{{name}}","type":"bool","comparer":"default","keys":[true]}""";
        static string Varying(string groups, IEnumerable<int> blocks) =>
            $$""","groups":[{{groups}}],"varying":[{{string.Join(",", blocks.Select(group => $$"""{"group":{{group}},"covariance":"diagonal"}"""))}}]""";
    }

    [Fact]
    public void TheTimeToSaveALongNameDoesNotDependOnItsUses()
    {
        // As above. Here the name would be looked up again for each interaction.
        var name = new string('n', LongName);
        var both = Schema(name, ManyUses);
        var longName = Schema(name, 1);
        var manyUses = Schema("n", ManyUses);
        TimeRatio.AssertAtMost(10, () => Check(both), () =>
        {
            Check(longName);
            Check(manyUses);
        });

        static void Check((byte[] Bytes, DesignSchema Schema) file) => Assert.Equal(file.Bytes, Save(file.Schema));

        static (byte[] Bytes, DesignSchema Schema) Schema(string name, int uses)
        {
            var bytes = Wrap(ManyInteractions(name, uses));
            return (bytes, LoadBytes(bytes));
        }
    }

    [Fact]
    public void ColumnNamesDoNotDependOnTheCultureOfTheReader()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("") { NumberFormat = new NumberFormatInfo { NegativeSign = "minus " } };
            var schema = new DesignMatrixBuilder().Intercept().Categorical("k", [-1, -2], [-1, -2])
                .Continuous("x", [1d, 2]).Build().Schema;
            var names = schema.Columns.Select(column => column.DisplayName).ToArray();
            Assert.Contains("k[minus 2]", names);
            var bytes = Save(schema);
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var loaded = LoadBytes(bytes);
            Assert.Equal(names, loaded.Columns.Select(column => column.DisplayName));

            var reduced = loaded.Without(loaded.Term("x"), out var retained);
            Assert.Equal([0, 1], retained);
            Assert.Equal(names[..2], Reload(reduced).Columns.Select(column => column.DisplayName));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void AReloadedSchemaIsASeparateSchema()
    {
        var schema = ExampleSchemas["treatment"]();
        var loaded = Reload(schema);
        var design = loaded.Transform(NewRows());
        Assert.Throws<ArgumentException>(() => loaded.Without(schema.Term("x"), out _));
        Assert.Same(loaded, design.Schema);
        Assert.Same(loaded, loaded.BindCoefficients(new double[loaded.ColumnCount]).Schema);
    }

    [Fact]
    public void AModelKeepsItsGroupsAndVaryingBlocks()
    {
        var spec = VaryingSpec(out var population, out var slope);
        var model = ModelSchema.From(spec);
        var bytes = Save(model);
        var loaded = LoadModel(bytes);

        Assert.Equal(bytes, Save(loaded));
        var schema = Assert.IsType<DesignSchema>(loaded.Population);
        Assert.Equal(["g", "h"], loaded.Groups.Select(group => group.Name));
        Assert.Equal([0, 0, 1, 1], loaded.Varying.Select(block => loaded.Groups.Index().Single(x => x.Item == block.Groups).Index));
        Assert.Equal([Covariance.Unstructured, Covariance.Diagonal, Covariance.Diagonal, Covariance.Unstructured],
            loaded.Varying.Select(block => block.Covariance));

        // Libraries compare designs by identity, so a shared one must still be shared.
        Assert.Same(population, model.Population);
        Assert.Same(schema, loaded.Varying[0].Design);
        Assert.Same(slope, model.Varying[1].Design);
        Assert.Same(loaded.Varying[1].Design, loaded.Varying[2].Design);
        Assert.NotSame(schema, loaded.Varying[1].Design);

        ReadOnlyDataFrame rows =
        [
            ReadOnlySeries.Create([0.3, 1e-17], name: "x"),
            ReadOnlySeries.Create([0.1f, 7], name: "z"),
        ];
        for (var i = 0; i < 4; i++)
        {
            if (model.Varying[i].Design.Inputs.Count != 0)
            {
                AssertSameBits(model.Varying[i].Design.Transform(rows), loaded.Varying[i].Design.Transform(rows));
            }
        }

        // "C" was declared and has no rows. The comparer ignores case.
        var before = Assert.IsType<GroupIndex<string>>(model.Groups[0]);
        var after = Assert.IsType<GroupIndex<string>>(loaded.Groups[0]);
        Assert.Equal(["A", "B", "C"], after.Keys);
        Assert.Equal(0, after.RowCount);
        Assert.Equal([2, 0, 1], after.Map(["c", "a", "B"]).Codes.ToArray());
        Assert.Equal(before.MapIncludingNew(["D", "a"]).Codes.ToArray(), after.MapIncludingNew(["D", "a"]).Codes.ToArray());
        var first = Assert.Throws<ArgumentException>(() => before.Map(["D"]));
        Assert.Equal(first.Message, Assert.Throws<ArgumentException>(() => after.Map(["D"])).Message);

        // The public method cannot return the groups, so it says so rather than drop them.
        AssertWord("UnsupportedContent", () => LoadBytes(bytes));
    }

    [Fact]
    public void AVaryingFileHasTheDocumentedText()
    {
        var bytes = Wrap(VersionOneVarying);
        var loaded = LoadModel(bytes);
        Assert.Equal(bytes, Save(loaded));
        Assert.Same(loaded.Population, loaded.Varying[0].Design);
        Assert.Equal([3, 1, 2], Assert.IsType<GroupIndex<int>>(loaded.Groups[0]).Keys);
    }

    [Fact]
    public void GroupsCanBeSavedWithoutAPopulation()
    {
        var group = GroupIndex.Create(Series.Create([5, 5, 9], name: "g"), [5, 9, 11]);
        var design = new DesignMatrixBuilder(3).Intercept().Build().Schema;
        var model = new ModelSchema(null, [group], [new(group, design, Covariance.Diagonal)]);
        var bytes = Save(model);
        Assert.Contains("\"intercept\":false,\"inputs\":[],\"terms\":[],\"columns\":[],\"groups\"", Content(bytes), StringComparison.Ordinal);
        var loaded = LoadModel(bytes);
        Assert.Null(loaded.Population);
        Assert.Equal(1, loaded.Varying[0].Design.ColumnCount);
        Assert.Equal([1, 2], Assert.IsType<GroupIndex<int>>(Assert.Single(loaded.Groups)).Map([9, 11]).Codes.ToArray());
        AssertWord("UnsupportedContent", () => LoadBytes(bytes));
        AssertWord("InvalidValue", () => LoadModel(Wrap(
            """{"format":"axiotypic.design-schema","version":1,"intercept":false,"inputs":[],"terms":[],"columns":[]}""")));
    }

    [Theory]
    [InlineData("DimensionMismatch", "{\"group\":0,\"covariance\"", "{\"group\":1,\"covariance\"")]
    [InlineData("DimensionMismatch", "\"design\":0", "\"design\":1")]
    [InlineData("UnknownField", "\"group\":0,\"design\":0", "\"group\":0,\"design\":0,\"later\":0")]
    [InlineData("UnknownField", "\"keys\":[3,1,2]", "\"keys\":[3,1,2],\"coding\":\"sum\"")]
    [InlineData("UnknownType", "\"diagonal\"", "\"full\"")]
    [InlineData("RepeatedKey", "[3,1,2]", "[3,1,3]")]
    [InlineData("InvalidValue", "\"group\":0,\"design\":0", "\"group\":0")] // The population design is used twice.
    [InlineData("InvalidValue", "{\"group\":0,\"covariance\":\"unstructured\"},{\"group\":0,\"design\":0,\"covariance\":\"diagonal\"}", "{\"group\":0,\"covariance\":\"unstructured\"}")]
    [InlineData("InvalidValue", "\"name\":\"z\"", "\"name\":\"x\"")] // One input with two centers.
    [InlineData("InvalidValue", "\"groups\":[", "\"groups\":[{\"name\":\"g\",\"type\":\"int32\",\"comparer\":\"default\",\"keys\":[1]},")]
    [InlineData("InvalidValue", "\"groups\":[{\"name\":\"g\",\"type\":\"int32\",\"comparer\":\"default\",\"keys\":[3,1,2]}]", "\"groups\":[]")]
    public void ABadVaryingBlockFailsWithANamedError(string word, string old, string replacement)
    {
        var content = VersionOneVarying.Replace(old, replacement, StringComparison.Ordinal);
        Assert.NotEqual(VersionOneVarying, content);
        AssertWord(word, () => LoadModel(Wrap(content)));
    }

    [Fact]
    public void AnotherLibraryCanEmbedASchema()
    {
        var model = ModelSchema.From(VaryingSpec(out _, out _));
        var format = new SavedFormat("test.fit", 1);
        SchemaFormat.Check(model, SavedFileLimits.Default);
        using var stream = new MemoryStream();
        SavedFile.Write(stream, format, SavedTrainingData.Derived, writer =>
        {
            writer.WriteStartObject();
            format.Write(writer);
            writer.WritePropertyName("schema");
            SchemaFormat.Write(writer, model);
            writer.WriteEndObject();
        }, [], SavedFileLimits.Default);

        stream.Position = 0;
        var file = SavedFile.Read(stream, format, SavedFileLimits.Default);
        Assert.Equal(SavedTrainingData.Derived, file.TrainingData);
        Assert.Equal(Save(model), Save(SchemaFormat.Read(file.Content.Required("schema"), 100)));

        // An error inside the schema gives its place in the outer manifest.
        var bad = SavedField.Parse(Encoding.UTF8.GetBytes(
            $$"""{"schema":{{VersionOne.Replace("\"divisor\":2", "\"divisor\":0", StringComparison.Ordinal)}}}"""), 16, "$.content", "the manifest");
        var error = Assert.Throws<FormatException>(() => SchemaFormat.Read(bad.Required("schema"), 100));
        Assert.Contains("$.content.schema.inputs[0].divisor", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ABadGroupStopsTheOuterFileBeforeItStarts()
    {
        var group = GroupIndex.Create(Series.Create(["a", "b"], name: "g",
            categories: CategorySet.Create(new HashSet<string>(["a", "b"], StringComparer.InvariantCulture))));
        var error = Assert.Throws<NotSupportedException>(() => SchemaFormat.Check(new ModelSchema(null, [group]), SavedFileLimits.Default));
        Assert.StartsWith("UnsupportedComparer. ", error.Message, StringComparison.Ordinal);
    }

    private static readonly Dictionary<string, Func<DesignSchema>> ExampleSchemas = new()
    {
        ["treatment"] = () => Example(Coding.Treatment("b"), intercept: true),
        ["sum"] = () => Example(Coding.Sum(), intercept: true),
        ["sum without an intercept"] = () => Example(Coding.Sum(), intercept: false),
        ["indicators"] = () => new DesignMatrixBuilder()
            .Continuous("x", [0.1, 0.2, 0.7], Center.Mean, Scale.SampleStandardDeviation)
            .Categorical("k", ["c", "a", "c"], ["c", "unused", "b", "a"], Coding.Indicators()).Build().Schema,
        ["intercept"] = () => new DesignMatrixBuilder(4).Intercept().Build().Schema,
        ["product first"] = () => Formula.Gaussian("y").On(
                Formula.Interaction(Formula.Continuous<double>("x", Center.Mean), Formula.Continuous<float>("z"))
                + Formula.Continuous<double>("x", Center.Mean) + Formula.Continuous<float>("z"))
            .Bind(new ReadOnlyDataFrame(
            [
                ReadOnlySeries.Create([0.1, 0.2, 0.7], name: "x"),
                ReadOnlySeries.Create([1f, 2, 4], name: "z"),
                ReadOnlySeries.Create([1d, 2, 3], name: "y"),
            ])).Design.Schema,
    };

    // The mean and the deviation have no short decimal form. The level "unused" has no rows.
    private static DesignSchema Example(Coding coding, bool intercept)
    {
        var builder = new DesignMatrixBuilder()
            .Continuous("x", [0.1, 0.2, 0.7], Center.Mean, Scale.SampleStandardDeviation)
            .Categorical("k", ["c", "a", "b"], ["c", "unused", "b", "a"], coding)
            .Continuous("z", [1f, 2, 4], Center.At(1e-300), Scale.By(3))
            .Interaction("x", "k").Interaction("x", "z");
        return (intercept ? builder.Intercept() : builder).Build().Schema;
    }

    private static ReadOnlyDataFrame NewRows() =>
    [
        ReadOnlySeries.Create([1 / 3d, -0.0, double.NaN, 1e300, double.Epsilon], name: "x"),
        ReadOnlySeries.Create(["unused", "b", "a", "c", "a"], name: "k"),
        ReadOnlySeries.Create([0.1f, float.NaN, -0f, 3, float.Epsilon], name: "z"),
    ];

    private static RegressionSpec VaryingSpec(out DesignSchema population, out DesignSchema slope)
    {
        var x = Series.Create([0.1, 0.2, 0.7], name: "x");
        var z = Series.Create([1f, 2, 4], name: "z");
        var g = GroupIndex.Create(Series.Create(["a", "B", "a"], name: "g",
            categories: CategorySet.Create(new HashSet<string>(["A", "B", "C"], StringComparer.OrdinalIgnoreCase))));
        var h = GroupIndex.Create(Series.Create([-1L, 4, 4], name: "h"), [4, -1]);
        var design = new DesignMatrixBuilder().Intercept().Continuous(x, Center.Mean).Build();
        var local = new DesignMatrixBuilder().Continuous(z, Center.Mean, Scale.SampleStandardDeviation).Build();
        var ones = new DesignMatrixBuilder(3).Intercept().Build();
        (population, slope) = (design.Schema, local.Schema);
        return new RegressionSpec(design, Response.Gaussian([1d, 2, 3]), Link.Identity)
            .WithVarying(g, design)
            .WithVarying(g, local, Covariance.Diagonal)
            .WithVarying(h, local, Covariance.Diagonal)
            .WithVarying(h, ones);
    }

    private static DesignSchema Keyed(ISet<string> keys, string[]? levels) => new DesignMatrixBuilder()
        .Categorical(Series.Create([.. keys.Take(2)], name: "k", categories: CategorySet.Create(keys)),
            Coding.Treatment(levels?[0] ?? keys.Min(StringComparer.Ordinal)!), levels).Build().Schema;

    private static void AssertSameBits(DesignMatrix expected, DesignMatrix actual)
    {
        Assert.Equal((expected.RowCount, expected.ColumnCount), (actual.RowCount, actual.ColumnCount));
        Assert.Equal(expected.Missing, actual.Missing);
        for (var row = 0; row < expected.RowCount; row++)
        {
            Assert.Equal(Bits(expected.RowSpan(row)), Bits(actual.RowSpan(row)));
        }

        static long[] Bits(ReadOnlySpan<double> values) => Array.ConvertAll(values.ToArray(), BitConverter.DoubleToInt64Bits);
    }

    // One input in an interaction with each of the others.
    private static string ManyInteractions(string name, int count)
    {
        var others = Enumerable.Range(1, count).ToArray();
        var design = Design(false, string.Join(",", others.Select(i => Continuous("b" + i)).Prepend(Continuous(name))),
            string.Join(",", others.Select(i => $"[{i}],[0,{i}]").Prepend("[0]")), (2 * count) + 1);
        return $$"""{"format":"axiotypic.design-schema","version":1,{{design}}}""";
    }

    private static string Continuous(string name) =>
        $$"""{"name":"{{name}}","kind":"continuous","type":"int8","center":0,"divisor":1}""";

    private static string Design(bool intercept, string inputs, string terms, int columns)
    {
        var names = string.Join(",", Enumerable.Repeat("\"c\"", columns));
        return $"\"intercept\":{(intercept ? "true" : "false")},\"inputs\":[{inputs}],\"terms\":[{terms}],\"columns\":[{names}]";
    }

    private static void AssertWord(string word, Func<object> load) =>
        Assert.StartsWith(word + ". ", Assert.Throws<FormatException>(load).Message, StringComparison.Ordinal);

    private static DesignSchema Reload(DesignSchema schema) => LoadBytes(Save(schema));

    private static DesignSchema Load(string content) => LoadBytes(Wrap(content));

    private static DesignSchema LoadBytes(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return DesignSchema.Load(stream);
    }

    private static ModelSchema LoadModel(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return SchemaFormat.Load(stream, SavedFileLimits.Default);
    }

    private static byte[] Save(DesignSchema schema)
    {
        using var stream = new MemoryStream();
        schema.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Save(ModelSchema model)
    {
        using var stream = new MemoryStream();
        SchemaFormat.Save(stream, model, SavedFileLimits.Default);
        return stream.ToArray();
    }

    // Puts a manifest in a file by hand, so that the tests do not depend on the writer.
    private static byte[] Wrap(string content, string trainingData = "none")
    {
        var manifest = Pad($$"""{"trainingData":"{{trainingData}}","content":{{content}}}""");
        var n = manifest.Length;
        var header = Pad($$$"""{"__metadata__":{"axiotypic":"1"},"manifest":{"dtype":"U8","shape":[{{{n}}}],"data_offsets":[0,{{{n}}}]},"sha256":{"dtype":"U8","shape":[32],"data_offsets":[{{{n}}},{{{n + 32}}}]}}""");
        var length = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(length, header.Length);
        byte[] body = [.. length, .. header, .. manifest];
        return [.. body, .. SHA256.HashData(body)];

        static byte[] Pad(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            return [.. bytes, .. Enumerable.Repeat((byte)' ', (8 - (bytes.Length % 8)) % 8)];
        }
    }

    // Reads the content back with a plain JSON parser.
    private static string Content(byte[] bytes)
    {
        var header = (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
        using var manifest = JsonDocument.Parse(bytes.AsMemory((8 + header)..^32));
        return manifest.RootElement.GetProperty("content").GetRawText();
    }

    private sealed class FirstLetter : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y) => x?[0] == y?[0];

        public int GetHashCode(string obj) => obj[0];
    }

    private sealed class Parity : IEqualityComparer<int>
    {
        public bool Equals(int x, int y) => x % 2 == y % 2;

        public int GetHashCode(int obj) => obj % 2;
    }

    /// <summary>A stream that cannot seek and returns only a few bytes at a time, like a network connection.</summary>
    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 7)]);
    }
}

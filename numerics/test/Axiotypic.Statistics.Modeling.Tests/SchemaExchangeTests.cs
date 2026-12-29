// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Statistics.Modeling;

/// <summary>The C# half of a check that a schema saved in one language gives the same matrix in the other.</summary>
/// <remarks>
/// The F# test project starts each test here in a new process, and gives both languages one folder. The files in it are
/// <c>*.schema</c>, and <c>*.bits</c> for the matrix of the new rows as it was before the schema was saved.
/// Run alone, each test uses its own folder and <see cref="Load"/> writes the files before reading them.
/// </remarks>
public sealed class SchemaExchangeTests
{
    private const string FolderVariable = "AXIOTYPIC_SCHEMA_EXCHANGE";
    private static readonly string[] s_designs = ["coded", "indicators"];

    [Fact]
    public void Save() => InFolder(folder =>
    {
        SaveAll(folder);
        Assert.Equal(6, Directory.GetFiles(folder).Length);
    });

    [Fact]
    public void Load() => InFolder(folder =>
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is null)
        {
            SaveAll(folder);
        }

        foreach (var name in s_designs)
        {
            using var file = File.OpenRead(Path.Combine(folder, name + ".schema"));
            var schema = DesignSchema.Load(file);
            Assert.Equal(File.ReadAllBytes(Path.Combine(folder, name + ".bits")), Bits(schema.Transform(NewRows())));
            ReadOnlyDataFrame unknown =
            [
                ReadOnlySeries.Create([1d], name: "x"),
                ReadOnlySeries.Create(["d"], name: "k"),
                ReadOnlySeries.Create([2L], name: "n"),
            ];
            Assert.Throws<ArgumentException>(() => schema.Transform(unknown));
        }

        using var varying = File.OpenRead(Path.Combine(folder, "varying.schema"));
        var model = SchemaFormat.Load(varying, SavedFileLimits.Default);
        Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "varying.bits")), Bits(model));
    });

    private static void SaveAll(string folder)
    {
        double[] x = [0.1, 0.2, 0.7];
        string[] k = ["c", "A", "b"];
        var categories = CategorySet.Create(new HashSet<string>(["a", "b", "c", "unused"], StringComparer.OrdinalIgnoreCase));
        SaveSchema("coded", new DesignMatrixBuilder().Intercept()
            .Continuous("x", x, Center.Mean, Scale.SampleStandardDeviation)
            .Categorical(Series.Create(k, name: "k", categories: categories), Coding.Treatment("b"), ["c", "unused", "b", "a"])
            .Categorical("n", [2L, -1, 2], [2, 7, -1], Coding.Sum())
            .Interaction("x", "k").Build().Schema);
        SaveSchema("indicators", new DesignMatrixBuilder()
            .Categorical("k", ["a", "b", "c"], ["c", "unused", "b", "a"], Coding.Indicators())
            .Continuous("x", x, Center.Mean).Build().Schema);

        var line = new DesignMatrixBuilder().Intercept().Continuous("x", x, Center.Mean).Build();
        var schools = GroupIndex.Create(Series.Create(["S1", "S2", "S1"], name: "school"), ["S2", "S1", "S3"]);
        var model = ModelSchema.From(new RegressionSpec(line, Response.Gaussian([1d, 2, 3]), Link.Identity)
            .WithVarying(schools, line, Covariance.Diagonal));
        File.WriteAllBytes(Path.Combine(folder, "varying.bits"), Bits(model));
        using var file = File.Create(Path.Combine(folder, "varying.schema"));
        SchemaFormat.Save(file, model, SavedFileLimits.Default);

        void SaveSchema(string name, DesignSchema schema)
        {
            File.WriteAllBytes(Path.Combine(folder, name + ".bits"), Bits(schema.Transform(NewRows())));
            using var file = File.Create(Path.Combine(folder, name + ".schema"));
            schema.Save(file);
        }
    }

    private static ReadOnlyDataFrame NewRows() =>
    [
        ReadOnlySeries.Create([1 / 3d, -0.0, double.NaN, 1e300], name: "x"),
        ReadOnlySeries.Create(["unused", "b", "a", "c"], name: "k"),
        ReadOnlySeries.Create([7L, 2, -1, 2], name: "n"),
    ];

    private static byte[] Bits(DesignMatrix design)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(design.RowCount);
        for (var row = 0; row < design.RowCount; row++)
        {
            foreach (var value in design.RowSpan(row))
            {
                writer.Write(value);
            }
        }

        return stream.ToArray();
    }

    // The population columns, then the columns and the groups of the one varying block.
    private static byte[] Bits(ModelSchema model)
    {
        var block = Assert.Single(model.Varying);
        var schools = Assert.IsType<GroupIndex<string>>(block.Groups).Map(["S3", "S1", "S2", "S3"]);
        return [.. Bits(Assert.IsType<DesignSchema>(model.Population).Transform(NewRows())),
            .. Bits(block.Design.Transform(NewRows())), .. schools.Codes.ToArray().SelectMany(BitConverter.GetBytes)];
    }

    private static void InFolder(Action<string> test)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { } shared)
        {
            test(shared);
            return;
        }

        var folder = Directory.CreateTempSubdirectory("axiotypic-schema-");
        try
        {
            test(folder.FullName);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

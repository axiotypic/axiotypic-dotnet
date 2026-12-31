// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Apache.Arrow;
using Apache.Arrow.Ipc;

namespace Axiotypic.DataFrames.Arrow.Tests;

// The package axiotypic-data-frames of axiotypic-python has copies of these files and reads their labels. If a test fails
// because the format has changed, that package may need a change before anyone can read the new files.
public class SharedFileTests
{
    [Theory]
    [InlineData("survey")]
    [InlineData("typed")]
    [InlineData("empty")]
    [InlineData("precise")]
    public void AFileHoldsTheValuesCategoriesAndLabelsOfItsFrame(string name)
    {
        using var file = Open(name);
        Assert.Equal(ToJson(CreateFrame(name)), ToJson(ArrowFrame.ReadFile(file)));
    }

    // Python reads the types and the metadata, which the first test cannot see.
    [Theory]
    [InlineData("survey")]
    [InlineData("typed")]
    [InlineData("empty")]
    [InlineData("precise")]
    public void AFileHasTheTypesAndMetadataThatDotNetWrites(string name)
    {
        using var file = Open(name);
        using var reader = new ArrowFileReader(file);
        using var written = ArrowFrame.ToRecordBatch(CreateFrame(name));
        var fields = reader.Schema.FieldsList;
        Assert.Equal(written.Schema.FieldsList.Select(field => field.Name), fields.Select(field => field.Name));
        Assert.Equal(written.Schema.Metadata, reader.Schema.Metadata);
        foreach (var (expected, actual) in written.Schema.FieldsList.Zip(fields))
        {
            Assert.True(ToBytes(expected).AsSpan().SequenceEqual(ToBytes(actual)),
                $"The file has another type or other metadata for '{expected.Name}'.");
        }
    }

    private static ReadOnlyDataFrame CreateFrame(string name) => SharedFiles.Create(name, Locate("survey.sav"));

    private static FileStream Open(string name) => File.OpenRead(Locate(name + ".arrow"));

    private static string Locate(string file) => Path.Combine(AppContext.BaseDirectory, "Fixtures", file);

    private static string ToJson(ReadOnlyDataFrame frame) => JsonSerializer.Serialize(frame);

    // The Arrow library cannot compare two fields, so compare what it writes for each.
    private static byte[] ToBytes(Field field)
    {
        using var stream = new MemoryStream();
        using (var writer = new ArrowStreamWriter(stream, new Schema([field], null), leaveOpen: true))
        {
            writer.WriteStart();
            writer.WriteEnd();
        }

        return stream.ToArray();
    }
}

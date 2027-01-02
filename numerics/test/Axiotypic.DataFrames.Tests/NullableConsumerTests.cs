// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.DataFrames;

public sealed class NullableConsumerTests
{
    [Fact]
    [Trait("Tier", "Slow")]
    public void LookupsAndTextCellsRequireAGuardAndTheFrameSetterRequiresAColumn()
    {
        const string Source = """
            using Axiotypic.DataFrames;
            static class Consumer
            {
                public static void Read(DataFrame frame, IReadOnlyValueLabelCollection<string> labels,
                    ValueLabelCollection<string> mutable, ReadOnlyValueLabelCollection<string> frozen,
                    DataFrameRow row, ReadOnlyDataFrameRow frozenRow)
                {
                    if (labels.TryGetValue("a", out var a)) _ = a.Length;
                    if (mutable.TryGetValue("b", out var b)) _ = b.Length;
                    if (frozen.TryGetValue("c", out var c)) _ = c.Length;
                    if (frame["x"] is { } column) frame["y"] = column;
                    _ = a.Length;
                    _ = b.Length;
                    _ = c.Length;
                    _ = frame["missing"].Length;
                    frame["x"] = null;
                    if (row.GetValue<string>(0) is { } text) _ = text.Length;
                    _ = row.GetValue<System.DateTime>(0).Kind;
                    _ = frozenRow.GetValue<System.DateTime>(0).Kind;
                    _ = row.GetValue<string>(0).Length;
                    _ = frozenRow.GetValue<string>(0).Length;
                    if (frame.TryGetColumn<string>("z", out var z)) _ = z.Length;
                    if (!frame.TryGetColumn(Col.Named<string>("w"), out var w)) return;
                    _ = w.Length;
                    _ = z.Length;
                }
            }
            """;
        var token = TestContext.Current.CancellationToken;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Consumer",
            [CSharpSyntaxTree.ParseText(Source, cancellationToken: token)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var diagnostics = compilation.GetDiagnostics(token)
            .Where(d => d.Severity is DiagnosticSeverity.Warning or DiagnosticSeverity.Error)
            .Select(d => (d.Location.GetLineSpan().StartLinePosition.Line + 1, d.Id));
        Assert.Equal(
            [
                (12, "CS8602"), (13, "CS8602"), (14, "CS8602"), (15, "CS8602"), (16, "CS8625"),
                (20, "CS8602"), (21, "CS8602"), (25, "CS8602"),
            ],
            diagnostics);
    }
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text;

namespace Axiotypic.Values.Generators.Tests;

/// <summary>
/// Pins the generated source for representative wrappers without a default guard or JSON converter.
/// </summary>
/// <remarks>
/// Set <c>AXIOTYPIC_UPDATE_SNAPSHOTS=1</c> in a local run to rewrite the files under <c>Snapshots/</c>
/// after an intended change to the generated source, and review the difference before committing it.
/// </remarks>
public sealed class GeneratedSourceSnapshotTests
{
    public static TheoryData<string> Shapes => [.. s_shapes.Keys];

    private static readonly Dictionary<string, string> s_shapes = new(StringComparer.Ordinal)
    {
        // An ASCII code with UTF-8 support and an empty default, like Tag.
        ["AsciiTag"] = """
            using Axiotypic;
            using Axiotypic.Values;

            namespace Snapshots;

            [ComparableValue]
            public readonly partial struct AsciiTag : IComparableValue<AsciiTag, AsciiString>, IUtf8SpanSerializable<AsciiTag>
            {
                public static int MaxSerializedCharLength => 120;

                public static int MaxSerializedByteLength => 120;

                public static bool IsValidValue(AsciiString value) => value.Length is >= 2 and <= 120;
            }
            """,

        // An unsigned count whose zero is valid.
        ["UInt64Count"] = """
            using Axiotypic;
            using Axiotypic.Values;

            namespace Snapshots;

            [DivisibleValue]
            public readonly partial struct UInt64Count : IDivisibleValue<UInt64Count, ulong>, IUtf8SpanSerializable<UInt64Count>
            {
                public static int MaxSerializedCharLength => 20;

                public static int MaxSerializedByteLength => 20;

                public static UInt64Count Zero { get; } = new(0);

                public static bool IsValidValue(ulong value) => true;
            }
            """,

        // A binary value whose default means false.
        ["ByteBinary"] = """
            using Axiotypic;
            using Axiotypic.Values;

            namespace Snapshots;

            [EquatableValue]
            public readonly partial struct ByteBinary : IEquatableValue<ByteBinary, byte>, IUtf8SpanSerializable<ByteBinary>
            {
                public static int MaxSerializedCharLength => 1;

                public static int MaxSerializedByteLength => 1;

                public static bool IsValidValue(byte value) => value < 2;
            }
            """,

        // Text without UTF-8 support, like Label.
        ["TextLabel"] = """
            using Axiotypic;
            using Axiotypic.Values;

            namespace Snapshots;

            [ComparableValue(MaxSerializedCharLength = 200)]
            public readonly partial struct TextLabel : IComparableValue<TextLabel, CharSequence>
            {
                public static bool IsValidValue(CharSequence value) => value.Length <= 200;
            }
            """,

        // A date, whose text does not depend on the culture.
        ["IsoDate"] = """
            using System;
            using Axiotypic.Values;

            namespace Snapshots;

            [ComparableValue(MaxSerializedCharLength = 10)]
            public readonly partial struct IsoDate : IComparableValue<IsoDate, DateOnly>
            {
                public static bool IsValidValue(DateOnly value) => true;
            }
            """,

        // A nested signed value with an explicit downcast.
        ["NestedLevel"] = """
            using Axiotypic.Values;

            namespace Snapshots;

            public static partial class Outer
            {
                [AddableValue(ImplicitDowncast = false, MaxSerializedCharLength = 11)]
                internal readonly partial struct NestedLevel : IAddableValue<NestedLevel, int>
                {
                    public static bool IsValidValue(int value) => value >= -5;
                }
            }
            """,
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Generated_source_matches_the_recorded_snapshot(string shape)
    {
        var compilation = CompilationHelper.CreateCompilation(s_shapes[shape]);
        var result = CompilationHelper.RunValuesSourceGenerator(compilation);

        Assert.Empty(result.Diagnostics);
        Assert.Empty(result.NewCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));

        var generated = Assert.Single(result.NewCompilation.SyntaxTrees.Skip(1)).ToString();
        Assert.DoesNotContain('\r', generated);
        var fileName = shape + ".g.cs.txt";

        if (Environment.GetEnvironmentVariable("AXIOTYPIC_UPDATE_SNAPSHOTS") == "1")
        {
            var sourcePath = Path.Combine(GetSourceSnapshotDirectory(), fileName);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
            File.WriteAllText(sourcePath, generated, new UTF8Encoding(false));
            return;
        }

        // The project copies Snapshots/ to the output, because a CI build maps [CallerFilePath] to /_/.
        var path = Path.Combine(AppContext.BaseDirectory, "Snapshots", fileName);
        Assert.True(File.Exists(path), $"No snapshot at {path}. Set AXIOTYPIC_UPDATE_SNAPSHOTS=1 to record one.");
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), generated);
    }

    // Recording writes to the source tree, so it works only in a local build, where the path is not mapped.
    private static string GetSourceSnapshotDirectory([CallerFilePath] string sourceFilePath = "")
    {
        return Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "Snapshots");
    }
}

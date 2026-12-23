// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Engineering.Tests;

public class ApiReferenceTests
{
    private const string Type = "Axiotypic.Engineering.Tests.ApiReferenceTests.Sample";

    [Theory]
    // F# writes these IDs for functions with one and two units of measure.
    [InlineData($"M:{Type}.Mean``1(System.Double[])", $"M:{Type}.Mean(System.Double[])")]
    [InlineData($"M:{Type}.Mean``2(System.Double[])", $"M:{Type}.Mean(System.Double[])")]
    [InlineData($"M:{Type}.Zero``1", $"M:{Type}.Zero")]
    // A method that is generic when compiled keeps its ID, and so does anything that is not in the assembly.
    [InlineData($"M:{Type}.First``1(``0[])", $"M:{Type}.First``1(``0[])")]
    [InlineData($"M:{Type}.Missing``1(System.Double[])", $"M:{Type}.Missing``1(System.Double[])")]
    [InlineData($"M:{Type}.Mean(System.Double[])", $"M:{Type}.Mean(System.Double[])")]
    [InlineData($"T:{Type}", $"T:{Type}")]
    public void CorrectsOnlyTheIdsOfMethodsWithNoTypeParameters(string id, string expected)
    {
        using var directory = new TemporaryDirectory();
        var documentation = WriteDocumentation(directory, id);

        ApiReference.CorrectMeasureIds(typeof(ApiReferenceTests).Assembly.Location, documentation);

        var member = Assert.Single(XDocument.Load(documentation).Descendants("member"));
        Assert.Equal(expected, member.Attribute("name")!.Value);
        Assert.Equal("Text.", member.Element("summary")!.Value);
    }

    [Fact]
    public void ListsDocumentedMembersThatDocfxLeftOut()
    {
        using var directory = new TemporaryDirectory();
        var documentation = WriteDocumentation(directory, "T:A.B", "M:A.B.mean``1(System.Double[])", "M:A.B.rate(System.Double)");
        const string Page = """
            items:
            - uid: A.B
              commentId: T:A.B
            - uid: A.B.mean(System.Double[])
              commentId: M:A.B.mean(System.Double[])
            - uid: A.B.rate(System.Double)
              commentId: M:A.B.rate(System.Double)
            """;

        Assert.Equal(["M:A.B.mean``1(System.Double[])"], ApiReference.FindLostMembers(documentation, [Page]));
    }

    [Fact]
    public void ListsWarningsAndErrorsButNotTheTwoThatAreAllowed()
    {
        const string Output = """
            Processing Axiotypic.Numerics
            warning: Duplicate parameter 'options' found in comments, the latter one is ignored.
            methods.md(6,1): warning InvalidFileLink: Invalid file link:(~/../methods/area/one.html).
            index.md(4,1): warning InvalidFileLink: Invalid file link:(~/missing.md).
            warning: InvalidAssemblyReference: Unable to resolve assembly reference A
            index.md(3,1): warning UidNotFound: Invalid cross reference "xref:A.C".
            error: No files are found.
                0 warning(s)
            """;

        Assert.Equal(
            [
                "index.md(4,1): warning InvalidFileLink: Invalid file link:(~/missing.md).",
                "warning: InvalidAssemblyReference: Unable to resolve assembly reference A",
                "index.md(3,1): warning UidNotFound: Invalid cross reference \"xref:A.C\".",
                "error: No files are found.",
            ],
            ApiReference.FindProblems(Output));
    }

    private static string WriteDocumentation(TemporaryDirectory directory, params string[] ids)
    {
        var path = Path.Combine(directory.Path, "Library.xml");
        var members = ids.Select(static id =>
            new XElement("member", new XAttribute("name", id), new XElement("summary", "Text.")));
        new XDocument(new XElement("doc", new XElement("members", members))).Save(path);
        return path;
    }

    private static class Sample
    {
        public static double Mean(double[] values) => values.Average();

        public static double Zero() => 0;

        public static T First<T>(T[] values) => values[0];
    }
}

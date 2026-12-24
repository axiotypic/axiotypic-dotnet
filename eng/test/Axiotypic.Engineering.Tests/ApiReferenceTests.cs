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
    public void ListsMembersThatDocfxLeftOutOrGaveNoSummary()
    {
        using var directory = new TemporaryDirectory();
        var documentation = WriteDocumentation(
            directory, "T:A.B", "T:A.C", "M:A.B.mean``1(System.Double[])", "M:A.B.rate(System.Double)", "M:A.B.sum", "M:A.B.last");
        const string Page = """
            ### YamlMime:ManagedReference
            items:
            - uid: A.B
              commentId: T:A.B
              summary: Text.
            - uid: A.B.mean(System.Double[])
              commentId: M:A.B.mean(System.Double[])
              summary: Text.
            - uid: A.B.rate(System.Double)
              commentId: M:A.B.rate(System.Double)
              summary: >-
                Text.
            - uid: A.B.sum
              commentId: M:A.B.sum
              syntax:
                return:
                  description: Text.
            - uid: A.B.last
              commentId: M:A.B.last
              summary: ""
            references:
            - uid: A.C
              commentId: T:A.C
              summary: Text.
            """;

        Assert.Equal(
            ["T:A.C", "M:A.B.mean``1(System.Double[])", "M:A.B.sum", "M:A.B.last"],
            ApiReference.FindLostMembers(documentation, [Page]));
    }

    [Fact]
    public void AcceptsAMemberWhoseCommentHasNoSummary()
    {
        using var directory = new TemporaryDirectory();
        var documentation = directory.Write("Library.xml", """<doc><members><member name="T:A.B" /></members></doc>""");

        Assert.Empty(ApiReference.FindLostMembers(documentation, ["items:\n- uid: A.B\n  commentId: T:A.B\n"]));
    }

    [Fact]
    public void ListsReferencesToNamesThatDoNotExist()
    {
        using var directory = new TemporaryDirectory();
        var other = WriteDocumentation(directory, "T:Axiotypic.Other");
        const string Page = """
            items:
            - uid: Axiotypic.A`1
              commentId: T:Axiotypic.A`1
              summary: >-
                <xref href="Axiotypic.A%601" data-throw-if-not-resolved="false"></xref>
                <xref href="Axiotypic.Other" data-throw-if-not-resolved="false"></xref>
                <xref href="Axiotypic.Hidden" data-throw-if-not-resolved="false"></xref>
                <xref href="System.Missing" data-throw-if-not-resolved="false"></xref>
                <xref href="Axiotypic.MissingType" data-throw-if-not-resolved="false"></xref>
                <xref href="Axiotypic.A%601?text=a+link%3f" data-throw-if-not-resolved="false"></xref>
                <xref href="Axiotypic.MissingWithText?text=a+link" data-throw-if-not-resolved="false"></xref>
            - uid: Axiotypic.B
              commentId: T:Axiotypic.B
              summary: "<xref href=\"Axiotypic.MissingInQuotes\" data-throw-if-not-resolved=\"false\"></xref>"
              seealso:
              - linkId: Axiotypic.MissingFromList
                commentId: T:Axiotypic.MissingFromList
              exceptions:
              - type: Axiotypic.MissingException
                commentId: T:Axiotypic.MissingException
            references:
            - uid: Axiotypic.MissingType
              commentId: T:Axiotypic.MissingType
            """;

        Assert.Equal(
            [
                "Axiotypic.MissingType",
                "Axiotypic.MissingWithText",
                "Axiotypic.MissingInQuotes",
                "Axiotypic.MissingFromList",
                "Axiotypic.MissingException",
            ],
            ApiReference.FindUnknownReferences([Page], [other], ["Axiotypic.Hidden"]));
    }

    [Fact]
    public void ListsWarningsAndErrorsButNotThoseThatAreAllowed()
    {
        const string Output = """
            Processing Axiotypic.Numerics
            warning: Duplicate parameter 'options' found in comments, the latter one is ignored.
            methods.md(6,1): warning InvalidFileLink: Invalid file link:(~/../methods/area/one.html).
            index.md(4,1): warning InvalidFileLink: Invalid file link:(~/missing.md).
            warning: Duplicate type parameter 'T' found in comments, the latter one is ignored.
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

    [Fact]
    public void ListsParametersThatAMemberDescribesTwice()
    {
        using var directory = new TemporaryDirectory();
        var documentation = directory.Write("Library.xml", """
            <doc><members>
              <member name="M:A.B"><param name="x">1</param><param name="y">2</param><param name="x">3</param></member>
              <member name="M:A.C"><param name="T">1</param><typeparam name="T">2</typeparam></member>
              <member name="M:A.D"><typeparam name="T">1</typeparam><typeparam name="T">2</typeparam></member>
            </members></doc>
            """);

        Assert.Equal(
            ["M:A.B describes 'x' more than once.", "M:A.D describes 'T' more than once."],
            ApiReference.FindRepeatedParameters(documentation));
    }

    [Fact]
    public void ListsMembersThatInheritTextBeforeTheirOwn()
    {
        using var directory = new TemporaryDirectory();
        var documentation = directory.Write("Library.xml", """
            <doc><members>
              <member name="M:A.B"><inheritdoc cref="M:A.C" /><param name="x">1</param></member>
              <member name="M:A.C"><summary>1</summary><param name="x">1</param><inheritdoc cref="M:A.B" /></member>
              <member name="M:A.D"><inheritdoc cref="M:A.C" /><exception cref="T:E">1</exception></member>
              <member name="M:A.E"><summary>1</summary><inheritdoc cref="M:A.C" /><inheritdoc cref="M:A.B" /></member>
            </members></doc>
            """);

        Assert.Equal(["M:A.B has text of its own after <inheritdoc>."], ApiReference.FindInheritedFirst(documentation));
    }

    [Fact]
    public void RemovesOnlyTheSourceLinksOfGeneratedFiles()
    {
        const string Page = "- uid: A\n  source:\n    href: https://example.com/src/obj/Release/A.g.cs\n  assemblies:\n"
            + "- uid: B\n  source:\n    href: https://example.com/src/B.cs\n  assemblies:\n";

        Assert.Equal(
            "- uid: A\n  assemblies:\n- uid: B\n  source:\n    href: https://example.com/src/B.cs\n  assemblies:\n",
            ApiReference.RemoveGeneratedSources(Page));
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

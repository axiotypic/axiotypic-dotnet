// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;

namespace Axiotypic.Typography.Tests;

public class NoticeTests
{
    private const string Folder = "Internal/SharpAstro/";

    [Fact]
    public void NoticesListEachCopiedFileAndNoOther()
    {
        // The license and the record of the copy sit beside the code, and are not code themselves.
        var present = typeof(NoticeTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(attribute => attribute.Value == "SharpAstro")
            .Select(attribute => attribute.Key.Replace('\\', '/'))
            .Select(path => path[path.IndexOf(Folder, StringComparison.Ordinal)..])
            .Except([Folder + "LICENSE", Folder + "PROVENANCE.txt"])
            .Order(StringComparer.Ordinal);

        var listed = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt"))
            .Where(line => line.StartsWith("- ", StringComparison.Ordinal))
            .Select(line => line[2..])
            .Order(StringComparer.Ordinal);

        Assert.NotEmpty(present);
        Assert.Equal(present, listed);
    }
}

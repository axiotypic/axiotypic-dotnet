// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace Axiotypic.Engineering;

internal static class SolutionFile
{
    public const string Name = "Axiotypic.slnx";

    public static IEnumerable<string> Projects(string root) =>
        XDocument.Load(Path.Combine(root, Name)).Descendants("Project")
            .Select(project => project.Attribute("Path")!.Value.Replace('\\', '/'));

    public static void WriteFilter(string root, string file, IReadOnlyList<string> projects)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(file))!;
        var path = Path.GetRelativePath(directory, Path.Combine(root, Name)).Replace('\\', '/');
        Directory.CreateDirectory(directory);
        var solution = new JsonObject
        {
            ["path"] = path,
            ["projects"] = new JsonArray([.. projects.Select(project => JsonValue.Create(project))]),
        };
        var filter = new JsonObject { ["solution"] = solution };
        File.WriteAllText(file, filter.ToJsonString());
    }
}

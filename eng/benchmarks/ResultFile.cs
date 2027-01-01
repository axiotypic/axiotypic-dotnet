// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;

namespace Axiotypic.Benchmarking;

/// <summary>
/// A file with one line of JSON for the machine and one for each result. A run that starts again with the same file
/// adds what is missing.
/// </summary>
internal sealed class ResultFile
{
    private readonly string _path;
    private readonly List<string> _lines;

    private ResultFile(string path, List<string> lines, JsonObject[] earlier)
    {
        _path = path;
        _lines = lines;
        Earlier = earlier;
    }

    /// <summary>The results that the file held when it was opened.</summary>
    internal IReadOnlyList<JsonObject> Earlier { get; }

    /// <summary>
    /// Opens or creates the file. Returns null, and says what differs, when it holds results from another machine,
    /// version or method.
    /// </summary>
    internal static ResultFile? Open(string path, JsonObject machine, TextWriter error)
    {
        if (!File.Exists(path))
        {
            return Create(path, machine);
        }

        List<string> lines = [.. File.ReadAllLines(path)];
        var rows = lines.ConvertAll(line => JsonNode.Parse(line)!.AsObject());
        var different = machine.Where(f => rows is [] || !JsonNode.DeepEquals(rows[0][f.Key], f.Value)).ToArray();
        if (different.Length == 0)
        {
            return new(path, lines, [.. rows.Skip(1)]);
        }

        error.WriteLine($"{path} holds results that these cannot join. Choose another file. What differs:");
        foreach (var (name, value) in different)
        {
            error.WriteLine($"  {name}: {(rows is [] ? "nothing" : rows[0][name] ?? "nothing")} in the file, {value} now");
        }

        return null;
    }

    /// <summary>Creates the file, or writes over it.</summary>
    internal static ResultFile Create(string path, JsonObject machine)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var created = new ResultFile(path, [machine.ToJsonString()], []);
        created.Save();
        return created;
    }

    internal void Add(IEnumerable<string> rows)
    {
        _lines.AddRange(rows);
        Save();
    }

    // Replaces the file in one step, so that a stop at any moment leaves only whole parts in it.
    private void Save()
    {
        File.WriteAllLines(_path + ".tmp", _lines);
        File.Move(_path + ".tmp", _path, overwrite: true);
    }
}

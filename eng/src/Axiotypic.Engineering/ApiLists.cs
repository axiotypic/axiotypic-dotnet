// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering;

/// <summary>The public API lists of the libraries that a release publishes.</summary>
internal static class ApiLists
{
    private const string Header = "#nullable enable";
    private const string Removed = "*REMOVED*";

    /// <summary>The order that the analyzer's own code fix uses.</summary>
    private static readonly Comparer<string> s_order = Comparer<string>.Create(static (left, right) =>
    {
        var order = string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
        return order != 0 ? order : string.CompareOrdinal(left, right);
    });

    /// <summary>Checks that the release pull request has shipped every API change.</summary>
    public static void CheckShipped(Checkout checkout)
    {
        var pending = FindPending(checkout).ToList();
        if (pending.Count > 0)
        {
            throw new CheckFailedException(
                "Run 'dotnet run --project eng/src/Axiotypic.Engineering -- ship-api' to ship the API changes in " +
                $"{string.Join(", ", pending.Select(LibraryName))}.");
        }
    }

    /// <summary>
    /// Records every published library's unshipped API changes as shipped, which leaves each unshipped list with its
    /// header alone. Every package ships in each release, so every library's changes ship together.
    /// </summary>
    /// <returns>Each library that had changes, with their number.</returns>
    public static IReadOnlyList<(string Library, int Changes)> Ship(Checkout checkout)
    {
        if (FindUnshipped(checkout).Count == 0)
        {
            throw new CheckFailedException("No library has public API baselines.");
        }

        List<(string, int)> shipped = [];
        foreach (var directory in FindPending(checkout).ToList())
        {
            var unshippedFile = Path.Combine(directory, "PublicAPI.Unshipped.txt");
            var shippedFile = Path.Combine(directory, "PublicAPI.Shipped.txt");
            var changes = ReadApis(unshippedFile);
            var apis = ReadApis(shippedFile).ToHashSet(StringComparer.Ordinal);
            foreach (var change in changes)
            {
                if (!change.StartsWith(Removed, StringComparison.Ordinal))
                {
                    apis.Add(change);
                }
                else if (!apis.Remove(change[Removed.Length..]))
                {
                    throw new CheckFailedException(
                        $"{unshippedFile} removes an API that {shippedFile} does not list: {change}");
                }
            }

            File.WriteAllLines(shippedFile, apis.Order(s_order).Prepend(Header));
            File.WriteAllLines(unshippedFile, [Header]);
            shipped.Add((LibraryName(directory), changes.Count));
        }

        return shipped;
    }

    /// <summary>
    /// Finds the libraries with unshipped changes that a release publishes. A library in development can draft its API
    /// before its first release. Its IsPackable is false, so a release leaves its lists alone.
    /// </summary>
    private static IEnumerable<string> FindPending(Checkout checkout)
    {
        return FindUnshipped(checkout)
            .Where(file => ReadApis(file).Count > 0)
            .Select(file => Path.GetDirectoryName(file)!)
            .Where(directory => Command.IsPackable(checkout, Path.Combine(directory, $"{LibraryName(directory)}.csproj")));
    }

    private static IReadOnlyList<string> FindUnshipped(Checkout checkout)
    {
        return checkout.Match("*", "src", "*", "PublicAPI.Unshipped.txt");
    }

    private static List<string> ReadApis(string file)
    {
        return [.. File.ReadLines(file).Where(line => line.Length > 0 && line != Header)];
    }

    private static string LibraryName(string directory)
    {
        return Path.GetFileName(directory);
    }
}

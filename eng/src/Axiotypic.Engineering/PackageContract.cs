// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace Axiotypic.Engineering;

/// <summary>A build of a consumer that must fail.</summary>
/// <param name="Consumer">The consumer to build.</param>
/// <param name="Property">The MSBuild property that adds the code to reject.</param>
/// <param name="Error">A regular expression that the build's output must match.</param>
internal sealed record FailingBuild(string Consumer, string Property, string Error);

/// <summary>The settings in a family's eng/PackageContract.jsonc. eng/packages/README.md describes them.</summary>
internal sealed record ContractSettings
{
    public required string Baseline { get; init; }

    public required IReadOnlyList<string> ReleaseOrder { get; init; }

    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Packages { get; init; }

    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Consumers { get; init; }

    public IReadOnlyList<string> CommonDependencies { get; init; } = [];

    public IReadOnlyList<string> CommonGraph { get; init; } = [];

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Families { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>();

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Files { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>();

    public string? Fixtures { get; init; }

    public IReadOnlyList<FailingBuild> FailingBuilds { get; init; } = [];

    public IReadOnlyList<string> TrimmedConsumers { get; init; } = [];

    public IReadOnlyList<string> BrowserConsumers { get; init; } = [];
}

// A misspelled optional setting would otherwise turn off the check that it asks for.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(ContractSettings))]
internal sealed partial class ContractJson : JsonSerializerContext;

/// <summary>A family's package contract, checked against the family's projects.</summary>
internal sealed class PackageContract
{
    public const string FileName = "PackageContract.jsonc";

    private PackageContract(Checkout checkout, string family, ContractSettings settings, SemanticVersion baseline)
    {
        Family = family;
        Settings = settings;
        Baseline = baseline.ToString();
        Candidate = checkout.Version;
        ConsumerDirectory = checkout.PathTo(family, "test", "PackageConsumers");
        Versions = ReadVersions(checkout);
    }

    public string Family { get; }

    public ContractSettings Settings { get; }

    /// <summary>The version of the baseline release.</summary>
    public string Baseline { get; }

    /// <summary>The version in this checkout.</summary>
    public string Candidate { get; }

    public string ConsumerDirectory { get; }

    /// <summary>
    /// The version of every package that the checks can meet, so that each one uses the same pins. NuGet ignores the case
    /// of a package's name.
    /// </summary>
    public IReadOnlyDictionary<string, string> Versions { get; }

    /// <summary>The libraries in development that have no contract yet.</summary>
    public IReadOnlyList<string> Skipped { get; private set; } = [];

    /// <summary>Reads the settings alone, without comparing them with the family's projects.</summary>
    public static ContractSettings ReadSettings(Checkout checkout, string family)
    {
        try
        {
            using var stream = File.OpenRead(checkout.PathTo(family, "eng", FileName));
            return JsonSerializer.Deserialize(stream, ContractJson.Default.ContractSettings)
                ?? throw new JsonException("It is null.");
        }
        catch (JsonException exception)
        {
            throw new CheckFailedException($"{family}/eng/{FileName} is not valid. {exception.Message}", exception);
        }
    }

    public static PackageContract Read(Checkout checkout, string family)
    {
        var settings = ReadSettings(checkout, family);
        var baseline = ReleaseRules.TagVersion(settings.Baseline)
            ?? throw new CheckFailedException($"The baseline of {family}, '{settings.Baseline}', is not a release tag.");
        var contract = new PackageContract(checkout, family, settings, baseline);
        contract.CheckCoverage(checkout);
        contract.CheckReferences(checkout);
        return contract;
    }

    /// <summary>The packages that a consumer must resolve, directly or through another package.</summary>
    public IReadOnlyList<string> ExpectedGraph(string consumer)
    {
        return [.. Settings.CommonGraph
            .Concat(Settings.CommonDependencies)
            .Concat(Settings.Consumers[consumer])
            .Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Every library and consumer needs a contract, except a library in development. The release does not publish it.
    /// </summary>
    private void CheckCoverage(Checkout checkout)
    {
        if (Settings.ReleaseOrder.Count == 0)
        {
            throw new CheckFailedException($"releaseOrder of {Family} must name a package.");
        }

        var ids = Settings.Packages.Keys.ToHashSet(StringComparer.Ordinal);
        if (PackageChecks.Differences(ids, Settings.ReleaseOrder).Count > 0)
        {
            throw new CheckFailedException($"releaseOrder must list each package of {Family} once.");
        }

        var projects = checkout.Match(Family, "src", "*", "*.*proj")
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path)!, StringComparer.Ordinal);
        RejectUnknown(ids.Where(id => !projects.ContainsKey(id)), $"{Family} has no library named");
        List<string> skipped = [];
        foreach (var (library, project) in projects.Where(pair => !ids.Contains(pair.Key)))
        {
            if (Command.IsPackable(checkout, project))
            {
                throw new CheckFailedException($"{library} is published, so it must have a contract.");
            }

            skipped.Add(library);
        }

        Skipped = skipped;
        var consumers = checkout.Match(Family, "test", "PackageConsumers", "*", "*.*proj")
            .Select(path => Path.GetFileNameWithoutExtension(path)!).ToList();
        if (consumers.Count == 0 || PackageChecks.Differences(consumers, Settings.Consumers.Keys).Count > 0)
        {
            throw new CheckFailedException(
                $"Every consumer of {Family} must have a contract, and every contract a consumer.");
        }
    }

    private void CheckReferences(Checkout checkout)
    {
        RejectUnknown(Settings.Files.Keys.Except(Settings.ReleaseOrder), "files names packages with no contract:");
        RejectUnknown(
            Settings.FailingBuilds.Select(build => build.Consumer).Where(name => !Settings.Consumers.ContainsKey(name)),
            "failingBuilds names no consumer");
        foreach (var check in (FormCheck[])[FormCheck.Trimming, FormCheck.Browser])
        {
            RejectUnknown(
                check.Consumers(Settings).Where(name => !Settings.Consumers.ContainsKey(name)),
                $"{check.Setting} names no consumer");
        }

        // An empty expression matches every log, so any failure would pass for the expected one.
        if (Settings.FailingBuilds.Any(build =>
            string.IsNullOrWhiteSpace(build.Property) || string.IsNullOrWhiteSpace(build.Error)))
        {
            throw new CheckFailedException($"Each of the failingBuilds of {Family} must set property and error.");
        }

        if (Settings.Fixtures is { } fixtures && !Directory.Exists(checkout.PathTo(Family, fixtures)))
        {
            throw new CheckFailedException($"{Family} has no fixtures in {fixtures}.");
        }
    }

    private static void RejectUnknown(IEnumerable<string> names, string problem)
    {
        var unknown = names.Order(StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
        {
            throw new CheckFailedException($"{problem} {string.Join(", ", unknown)}.");
        }
    }

    private Dictionary<string, string> ReadVersions(Checkout checkout)
    {
        const string file = "Directory.Packages.props";
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in new[] { checkout.PathTo(file), Path.Combine(ConsumerDirectory, file) })
        {
            foreach (var pin in XDocument.Load(path).Root!.Elements("ItemGroup").Elements("PackageVersion"))
            {
                var id = pin.Attribute("Include")!.Value;
                var version = pin.Attribute("Version")!.Value
                    .Replace("$(AxiotypicVersion)", Candidate, StringComparison.Ordinal);
                if (!versions.TryAdd(id, version))
                {
                    throw new CheckFailedException($"{path} pins {id} again.");
                }

                if (ReleasePackage.IsOwn(id) && version != Candidate)
                {
                    throw new CheckFailedException($"Pin {id} to $(AxiotypicVersion), the version every package shares.");
                }
            }
        }

        foreach (var id in Settings.ReleaseOrder.Concat(Settings.Families.Values.SelectMany(ids => ids)))
        {
            versions[id] = Candidate;
        }

        return versions;
    }
}

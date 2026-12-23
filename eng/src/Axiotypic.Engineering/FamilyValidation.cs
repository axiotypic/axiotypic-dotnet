// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Engineering;

/// <summary>
/// Checks one family's locally built packages with public inputs only. It needs no registry credentials and publishes
/// nothing. The family supplies its contract and its consumers, as eng/packages/README.md describes.
/// </summary>
internal sealed class FamilyValidation
{
    private readonly Checkout _checkout;
    private readonly PackageContract _contract;
    private readonly bool _isOffline;
    private readonly string _source;
    private readonly string _work;
    private readonly string _config;
    private readonly string _baseline;

    private FamilyValidation(Checkout checkout, PackageContract contract, bool isOffline)
    {
        _checkout = checkout;
        _contract = contract;
        _isOffline = isOffline;
        _source = checkout.PathTo(contract.Family);
        _work = Directory.CreateDirectory(checkout.PathTo("artifacts", contract.Family, Path.GetRandomFileName())).FullName;
        _config = Path.Combine(_work, "NuGet.config");
        _baseline = Path.Combine(_work, "baseline");
    }

    public static void Run(Checkout checkout, string family, bool isOffline)
    {
        if (!PackageFamilies.List(checkout).Contains(family))
        {
            throw new CheckFailedException($"{family} is not a family with a contract in eng/{PackageContract.FileName}.");
        }

        var commit = Command.Git(checkout.Root, "Package validation requires a Git checkout.", "rev-parse", "HEAD");
        var contract = PackageContract.Read(checkout, family);
        foreach (var library in contract.Skipped)
        {
            Warn($"{library} is not published and has no contract. Skipping it.");
        }

        var validation = new FamilyValidation(checkout, contract, isOffline);
        Console.WriteLine($"Validating {family} {contract.Candidate} in {validation._work}");
        validation.CheckPackages(commit);
        validation.CheckConsumers();
    }

    private void CheckPackages(string commit)
    {
        PackageBuild.WriteNuGetConfig(_checkout, _config, _isOffline);
        // Rebuild the baseline release even when its version equals the version on main.
        PackageBuild.ExportSource(_checkout, _contract.Settings.Baseline, _baseline);
        var packages = Path.Combine(_work, "packages");
        foreach (var id in _contract.Settings.ReleaseOrder)
        {
            var baseline = PackBaseline(id);
            PackageBuild.Pack(_checkout, _source, id, _contract.Candidate, packages, _config, baseline);
            PackageChecks.CheckPackage(
                packages,
                id,
                _contract.Versions,
                [.. _contract.Settings.CommonDependencies, .. _contract.Settings.Packages[id]],
                _contract.Settings.Files.GetValueOrDefault(id, []),
                _checkout.RepositoryUrl,
                commit);
            Console.WriteLine($"Validated {id} {_contract.Candidate}");
            if (baseline is not null)
            {
                Console.WriteLine($"Compared {id} with {_contract.Baseline}");
            }
        }

        // The packages from other families ship in the same release, so build them from the checkout too.
        foreach (var (family, ids) in _contract.Settings.Families.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            foreach (var id in ids)
            {
                PackageBuild.Pack(
                    _checkout, _checkout.PathTo(family), id, _contract.Candidate, Path.Combine(_work, "supporting"), _config);
            }
        }
    }

    /// <summary>
    /// Packs the baseline release of a library, or returns null if that release did not publish it. The baseline can hold
    /// a library's source and still not have published it, and then its API could change freely.
    /// </summary>
    private string? PackBaseline(string id)
    {
        var source = Path.Combine(_baseline, _contract.Family);
        var directory = Path.Combine(source, "src", id);
        if (Directory.Exists(directory) && Command.IsPackable(_checkout, PackageBuild.FindProject(directory, id)))
        {
            var output = Path.Combine(_work, "api");
            return PackageBuild.Pack(_checkout, source, id, _contract.Baseline, output, _config, isRelease: true);
        }

        Warn($"{_contract.Settings.Baseline} did not publish {id}. Skipping its API comparison.");
        return null;
    }

    private void CheckConsumers()
    {
        if (_contract.Settings.Fixtures is not { } fixtures)
        {
            RunConsumers("current", "Testing consumers", fixtures: null);
            return;
        }

        // Read this checkout's exchange fixtures, then the baseline's, with the same archives.
        RunConsumers("current", "Testing consumers with the current fixtures", Path.Combine(_source, fixtures));
        var earlier = Path.Combine(_baseline, _contract.Family, fixtures);
        if (Directory.Exists(earlier))
        {
            RunConsumers("baseline-fixtures", "Testing consumers with the baseline fixtures", earlier);
        }
        else
        {
            Warn($"{_contract.Settings.Baseline} has no fixtures for {_contract.Family}. Testing only the current ones.");
        }
    }

    private void RunConsumers(string name, string progress, string? fixtures)
    {
        Console.WriteLine(progress);
        var run = Path.Combine(_work, name);
        var feed = Directory.CreateDirectory(Path.Combine(run, "feed")).FullName;
        CopyPackages("packages", feed);
        // A contract can name a family and none of its packages. Then nothing was built for it.
        if (Directory.Exists(Path.Combine(_work, "supporting")))
        {
            CopyPackages("supporting", feed);
        }

        PackageBuild.WriteNuGetConfig(_checkout, Path.Combine(run, "NuGet.config"), _isOffline, feed);
        new PackageConsumers(_checkout, _contract, run, fixtures).Run();
    }

    private void CopyPackages(string part, string feed)
    {
        foreach (var package in Directory.EnumerateFiles(Path.Combine(_work, part), "*.nupkg"))
        {
            File.Copy(package, Path.Combine(feed, Path.GetFileName(package)));
        }
    }

    private static void Warn(string message)
    {
        Console.WriteLine($"warning: {message}");
    }
}

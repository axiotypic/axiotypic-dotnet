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

    /// <summary>Checks the packages of a family and runs its consumers.</summary>
    public static void Run(Checkout checkout, string family, bool isOffline)
    {
        _ = RunPackages(checkout, family, isOffline);
    }

    /// <summary>
    /// Does what <see cref="Run"/> does, then publishes the consumers that the family lists for each check in every form,
    /// with the same packages.
    /// </summary>
    /// <returns>The consumers that passed, for each check that the family lists consumers for.</returns>
    public static IEnumerable<(FormCheck Check, IReadOnlyList<PublishedConsumer> Consumers)> RunAll(
        Checkout checkout, string family, bool isOffline)
    {
        var validation = RunPackages(checkout, family, isOffline);
        foreach (var check in FormCheck.All.Where(check => check.Consumers(validation._contract.Settings).Count > 0))
        {
            yield return (check, validation.PublishForms(check));
        }
    }

    /// <summary>
    /// Publishes the consumers that the family lists for a check in every form, and compares what they print. It builds the
    /// packages, but leaves their contents and API to <see cref="Run"/>.
    /// </summary>
    public static IReadOnlyList<PublishedConsumer> RunForms(
        Checkout checkout, string family, FormCheck check, bool isOffline)
    {
        if (!PackageFamilies.List(checkout).Contains(family)
            || check.Consumers(PackageContract.ReadSettings(checkout, family)).Count == 0)
        {
            throw new CheckFailedException(
                $"{family} is not a family with {check.Setting} in eng/{PackageContract.FileName}.");
        }

        var contract = PackageContract.Read(checkout, family);
        var validation = new FamilyValidation(checkout, contract, isOffline);
        PackageBuild.WriteNuGetConfig(checkout, validation._config, isOffline);
        foreach (var id in contract.Settings.ReleaseOrder)
        {
            PackageBuild.Pack(
                checkout,
                validation._source,
                id,
                contract.Candidate,
                Path.Combine(validation._work, "packages"),
                validation._config);
        }

        validation.PackSupporting();
        return validation.PublishForms(check);
    }

    private static FamilyValidation RunPackages(Checkout checkout, string family, bool isOffline)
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
        return validation;
    }

    /// <summary>Publishes the consumers for a check from the packages that are already built.</summary>
    private IReadOnlyList<PublishedConsumer> PublishForms(FormCheck check)
    {
        Console.WriteLine($"Publishing the {check.Setting} of {_contract.Family} {_contract.Candidate} in {_work}");
        var fixtures = _contract.Settings.Fixtures is { } path ? Path.Combine(_source, path) : null;
        return new PublishedForms(_checkout, _contract, check, PrepareRun(check.Setting), fixtures).Run();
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

        PackSupporting();
    }

    private void PackSupporting()
    {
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
        new PackageConsumers(_checkout, _contract, PrepareRun(name), fixtures).Run();
    }

    /// <summary>Makes a directory with a feed of the packages just built, and a NuGet.config that restores from it.</summary>
    private string PrepareRun(string name)
    {
        var run = Path.Combine(_work, name);
        var feed = Directory.CreateDirectory(Path.Combine(run, "feed")).FullName;
        CopyPackages("packages", feed);
        // A contract can name a family and none of its packages. Then nothing was built for it.
        if (Directory.Exists(Path.Combine(_work, "supporting")))
        {
            CopyPackages("supporting", feed);
        }

        PackageBuild.WriteNuGetConfig(_checkout, Path.Combine(run, "NuGet.config"), _isOffline, feed);
        return run;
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

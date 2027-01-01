// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Net;
using System.Text.Json;
using Axiotypic.Engineering;

const string usage = """
    Checks and publishes the packages of this repository. Run it from a checkout.

    check-packages <family> [--offline]    Check a family's packages and their consumers.
    check-trimming <family> [--offline]    Publish a family's trimmedConsumers as ordinary, trimmed and Native AOT
                                           programs. Run each one and compare what they print.
    check-browser <family> [--offline]     Publish a family's browserConsumers as ordinary programs and for the browser.
                                           Run each one, the second in Node.js, and compare what they print.
    check-family <family> [--offline]      Do all three of these, as far as the family lists consumers for them, and build
                                           its packages only once.
    select-families [--since <commit>]     Print the families to check, as a JSON list, then whether to test the checks
                                           themselves. With a commit, print only what the changes from it to HEAD can
                                           affect.
    select-tests <filter> --since <commit> Write a solution filter with the test projects that the changes from a commit
                                           to HEAD can affect. Then print the families whose samples must also run from
                                           a clean checkout, as a JSON list.
    ship-api                               Record the unshipped API changes of every published library as shipped.
    check-version [--tag <tag>]            Check that the checkout can be released, and print its version.
    check-release <directory> <version>    Check a release's packages and compare them with the feed.
    publish-release <directory> <version>  Do the same, then push them. Needs FEEDZ_PUBLISH_TOKEN.
    """;

// Keep the token out of Git and of every process but the push.
const string tokenName = "FEEDZ_PUBLISH_TOKEN";
var token = Environment.GetEnvironmentVariable(tokenName);
Environment.SetEnvironmentVariable(tokenName, null);

try
{
    var checkout = Checkout.Find(Environment.CurrentDirectory);
    switch (args)
    {
        case ["check-packages", var family]:
            FamilyValidation.Run(checkout, family, isOffline: false);
            break;
        case ["check-packages", var family, "--offline"]:
            FamilyValidation.Run(checkout, family, isOffline: true);
            break;
        case ["check-trimming", var family]:
            CheckForms(checkout, family, FormCheck.Trimming, isOffline: false);
            break;
        case ["check-trimming", var family, "--offline"]:
            CheckForms(checkout, family, FormCheck.Trimming, isOffline: true);
            break;
        case ["check-browser", var family]:
            CheckForms(checkout, family, FormCheck.Browser, isOffline: false);
            break;
        case ["check-browser", var family, "--offline"]:
            CheckForms(checkout, family, FormCheck.Browser, isOffline: true);
            break;
        case ["check-family", var family]:
            CheckFamily(checkout, family, isOffline: false);
            break;
        case ["check-family", var family, "--offline"]:
            CheckFamily(checkout, family, isOffline: true);
            break;
        case ["select-families"]:
            SelectFamilies(checkout, since: null);
            break;
        case ["select-families", "--since", var commit]:
            SelectFamilies(checkout, commit);
            break;
        case ["select-tests", var filter, "--since", var commit]:
            SelectTests(checkout, filter, commit);
            break;
        case ["ship-api"]:
            foreach (var (library, changes) in ApiLists.Ship(checkout))
            {
                Console.WriteLine($"{library}: changes recorded: {changes}.");
            }

            break;
        case ["check-version"]:
            CheckVersion(checkout, tag: null);
            break;
        case ["check-version", "--tag", var tag]:
            CheckVersion(checkout, tag);
            break;
        case ["check-release", var directory, var version]:
            Release(checkout, directory, version, publish: false);
            break;
        case ["publish-release", var directory, var version]:
            Release(checkout, directory, version, publish: true);
            break;
        default:
            Console.Error.WriteLine(usage);
            return 2;
    }

    return 0;
}
catch (CheckFailedException exception)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 1;
}

static void CheckForms(Checkout checkout, string family, FormCheck check, bool isOffline)
{
    ShowSizes(family, check, FamilyValidation.RunForms(checkout, family, check, isOffline));
}

static void CheckFamily(Checkout checkout, string family, bool isOffline)
{
    foreach (var (check, consumers) in FamilyValidation.RunAll(checkout, family, isOffline))
    {
        ShowSizes(family, check, consumers);
    }
}

static void ShowSizes(string family, FormCheck check, IEnumerable<PublishedConsumer> consumers)
{
    var summary = PublishedForms.Summarize(family, check, consumers);
    Console.WriteLine(summary);
    AppendTo("GITHUB_STEP_SUMMARY", summary);
}

static void SelectFamilies(Checkout checkout, string? since)
{
    var families = PackageFamilies.List(checkout);
    // An empty list would skip every check, and a release would go ahead without them.
    if (families.Count == 0)
    {
        throw new CheckFailedException($"No family has a contract in eng/{PackageContract.FileName}.");
    }

    var testsChecks = true;
    if (!string.IsNullOrEmpty(since))
    {
        var paths = checkout.ListChanges(since);
        families = PackageFamilies.SelectChanged(checkout, paths);
        testsChecks = PackageFamilies.AffectsChecks(paths);
    }

    WriteList("families", families);
    Console.WriteLine(testsChecks ? "true" : "false");
    WriteOutput("checks", testsChecks ? "true" : "false");
}

static void SelectTests(Checkout checkout, string filter, string since)
{
    var tests = TestSelection.SelectSince(checkout, since);
    // A filter without tests would pass and prove nothing.
    if (tests.Count == 0)
    {
        throw new CheckFailedException("The solution has no test projects to run.");
    }

    SolutionFile.WriteFilter(checkout.Root, filter, tests);
    Console.WriteLine($"Test projects that the changes can affect: {tests.Count} of {TestSelection.List(checkout).Count}");
    foreach (var test in tests)
    {
        Console.WriteLine($"  {Path.GetFileNameWithoutExtension(test)}");
    }

    Console.WriteLine("Families whose samples must run from a clean checkout:");
    WriteList("samples", TestSelection.SelectSamplesSince(checkout, since));
}

static void CheckVersion(Checkout checkout, string? tag)
{
    var release = ReleaseRules.CheckCheckout(checkout, string.IsNullOrEmpty(tag) ? null : tag);
    Console.WriteLine($"Releasing {release.Version} from {release.Commit}");
    WriteOutput("version", release.Version);
    WriteOutput("previous", release.Previous ?? "");
    WriteOutput("latest", release.IsLatest ? "true" : "false");
}

void Release(Checkout checkout, string directory, string version, bool publish)
{
    if (publish && string.IsNullOrEmpty(token))
    {
        throw new CheckFailedException($"Missing {tokenName}.");
    }

    ReleaseRules.CheckVersion(version);
    if (version != checkout.Version)
    {
        throw new CheckFailedException($"eng/Version.props does not declare {version}.");
    }

    var commit = Command.Git(checkout.Root, "Publishing requires a Git checkout.", "rev-parse", "--verify", "HEAD");
    var packages = ReleasePackages.Read(Path.GetFullPath(directory), version, checkout.RepositoryUrl, commit);
    Console.WriteLine($"Packages in publication order: {string.Join(", ", packages.Select(package => package.Id))}");

    using var handler = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All };
    // The limit includes the time to download a whole package.
    using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(2) };
    var feed = new PackageFeed(http, arguments => Command.RunDotNet(checkout.Root, arguments), TimeSpan.FromSeconds(10));
    if (publish)
    {
        feed.Publish(packages, token!);
        Console.WriteLine($"Published {packages.Count} packages at {version} to {PackageFeed.Source}");
    }
    else
    {
        Console.WriteLine($"Packages to publish: {feed.PlanUpload(packages).Count} of {packages.Count}");
    }
}

// Prints names as a JSON list and passes them on too.
static void WriteList(string name, IEnumerable<string> values)
{
    var json = $"[{string.Join(',', values.Select(value => $"\"{JsonEncodedText.Encode(value)}\""))}]";
    Console.WriteLine(json);
    WriteOutput(name, json);
}

// Passes a value to later steps of a GitHub Actions job.
static void WriteOutput(string name, string value)
{
    AppendTo("GITHUB_OUTPUT", $"{name}={value}");
}

// GitHub Actions names a file in a variable for each kind of result. The variable is not set elsewhere.
static void AppendTo(string variable, string text)
{
    if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } file)
    {
        File.AppendAllLines(file, [text]);
    }
}

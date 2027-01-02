// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axiotypic.Engineering;

/// <summary>Which test projects of the solution a change can affect.</summary>
/// <remarks>
/// A test project reads its own directory, the directories of the projects it references, directly or through others, and
/// the files that any of these link from elsewhere. A change to anything else in the solution cannot change its result. If
/// it is not clear what reads a changed file, every test runs.
/// </remarks>
internal static partial class TestSelection
{
    /// <summary>These tests read files of every family, such as contracts and READMEs, so they always run.</summary>
    private const string EngineeringTests =
        "eng/test/Axiotypic.Engineering.Tests/Axiotypic.Engineering.Tests.csproj";

    /// <summary>
    /// Files that no project in the solution reads unless it links them. The CI workflow always runs the F# scripts in
    /// docs/, and other workflows check the rest.
    /// </summary>
    [GeneratedRegex("^((docs|notes|proofs|site)/|[^/]+/(arviz-export|eng|test/PackageConsumers)/)")]
    private static partial Regex OtherCheck { get; }

    /// <summary>
    /// What counts as prose, as Git pathspecs. The CI workflow skips the builds for a change that touches nothing else.
    /// </summary>
    public static IReadOnlyList<string> Prose { get; } =
        ["*.md", "*.qmd", "site/references.bib", "cspell.config.yaml"];

    /// <summary>
    /// The Markdown files that the compiler or tests read, as Git pathspecs. Keep these in sync with ci.yml,
    /// which checks for a prose-only change before installing the SDK.
    /// </summary>
    public static IReadOnlyList<string> ProseThatBuildsRead { get; } =
    [
        "*AnalyzerReleases.*.md",
        "docs/data-frame-json.md",
        "*/src/*/README.md",
        "content/Guide.md",
        "content/test/Axiotypic.Content.Tests/Pages/*.md",
        "plot/eng/Color-scales.md",
        "site/examples/_route.md",
        "site/examples/_trip-times.md",
        "values/Units-and-missing-values.md",
    ];

    /// <summary>
    /// Code and data of a family's libraries and tests, without its project files. The sample tests build the programs with
    /// them, so a change to them cannot break only a clean checkout.
    /// </summary>
    [GeneratedRegex(@"^(?!eng/)[^/]+/(src|test)/(?!.*(proj|\.props|\.targets)$)")]
    private static partial Regex LibraryOrTestCode { get; }

    /// <summary>Lists the test projects in the solution, in its order.</summary>
    public static IReadOnlyList<string> List(Checkout checkout)
    {
        return [.. SolutionFile.Projects(checkout.Root).Where(IsTest)];
    }

    /// <summary>Finds the test projects that the changes since a commit can affect.</summary>
    public static IReadOnlyList<string> SelectSince(Checkout checkout, string since)
    {
        return SelectChanged(checkout, ListChanges(checkout, since));
    }

    /// <summary>
    /// Finds the families whose samples must run from a clean checkout after the changes since a commit. There, each program
    /// builds the libraries that it names, while the sample tests get them from the build of the tests.
    /// </summary>
    public static IReadOnlyList<string> SelectSamplesSince(Checkout checkout, string since)
    {
        return SelectSamples(checkout, ListChanges(checkout, since));
    }

    /// <summary>Finds the families whose samples must run from a clean checkout after a change to some files.</summary>
    /// <param name="checkout">The checkout that holds the solution.</param>
    /// <param name="paths">The changed files other than prose, relative to the root, with forward slashes.</param>
    public static IReadOnlyList<string> SelectSamples(Checkout checkout, IReadOnlyCollection<string> paths)
    {
        return
        [
            .. SelectChanged(checkout, [.. paths.Where(path => !LibraryOrTestCode.IsMatch(path))])
                .Where(test => test.EndsWith("Samples.Tests.csproj", StringComparison.Ordinal))
                .Select(test => test.Split('/')[0]),
        ];
    }

    /// <summary>Finds the test projects that a change to some files can affect.</summary>
    /// <param name="checkout">The checkout that holds the solution.</param>
    /// <param name="paths">The changed files other than prose, relative to the root, with forward slashes.</param>
    public static IReadOnlyList<string> SelectChanged(Checkout checkout, IReadOnlyCollection<string> paths)
    {
        var projects = ReadProjects(checkout);
        var tests = List(checkout);
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            if (path.EndsWith("/README.md", StringComparison.Ordinal) && path.Contains("/src/", StringComparison.Ordinal))
            {
                // Engineering checks package links. A library's callers need the README only if they link it as data.
                changed.UnionWith(projects.Values.Where(project => project.LinksTo(path)).Select(project => project.Path));
                continue;
            }

            var readers = projects.Values.Where(project => project.Reads(path)).Select(project => project.Path).ToList();
            // Every project builds with the settings in eng/, and this code is there too.
            if (path.StartsWith("eng/", StringComparison.Ordinal) || (readers.Count == 0 && !OtherCheck.IsMatch(path)))
            {
                Console.WriteLine($"Every test can depend on {path}.");
                return tests;
            }

            changed.UnionWith(readers);
        }

        return [.. tests.Where(test => test == EngineeringTests || FindReferences(projects, test).Overlaps(changed))];
    }

    /// <summary>Finds a project and every project that it references, directly or through another one.</summary>
    public static IReadOnlySet<string> FindReferences(Checkout checkout, string project)
    {
        return FindReferences(ReadProjects(checkout), project);
    }

    /// <summary>Package consumers can link test data from another family, even though they are outside the solution.</summary>
    public static bool ConsumerReads(Checkout checkout, string project, IReadOnlyCollection<string> paths)
    {
        var relative = Path.GetRelativePath(checkout.Root, project).Replace('\\', '/');
        var consumer = Project.Read(checkout, relative, isConsumer: true);
        return paths.Any(consumer.Reads);
    }

    private static IReadOnlyList<string> ListChanges(Checkout checkout, string since)
    {
        return
        [
            .. checkout.ListChanges(since, [".", .. Prose.Select(prose => $":!{prose}")]),
            .. checkout.ListChanges(since, ProseThatBuildsRead),
        ];
    }

    private static bool IsTest(string project)
    {
        return Path.GetFileNameWithoutExtension(project).EndsWith(".Tests", StringComparison.Ordinal);
    }

    /// <summary>Reads the projects in the solution and those that they reference, by path.</summary>
    private static Dictionary<string, Project> ReadProjects(Checkout checkout)
    {
        var projects = new Dictionary<string, Project>(StringComparer.Ordinal);
        var pending = new Queue<string>(SolutionFile.Projects(checkout.Root));
        while (pending.TryDequeue(out var path))
        {
            if (projects.ContainsKey(path))
            {
                continue;
            }

            var project = Project.Read(checkout, path);
            projects.Add(path, project);
            foreach (var reference in project.References)
            {
                pending.Enqueue(reference);
            }
        }

        return projects;
    }

    private static HashSet<string> FindReferences(Dictionary<string, Project> projects, string project)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>([project]);
        while (pending.TryDequeue(out var next))
        {
            if (found.Add(next))
            {
                foreach (var reference in projects[next].References)
                {
                    pending.Enqueue(reference);
                }
            }
        }

        return found;
    }

    /// <summary>A project and what it names outside its own directory. All paths are relative to the root.</summary>
    /// <param name="Path">The project file.</param>
    /// <param name="References">The other projects that it names.</param>
    /// <param name="Links">The files that it names, and the directories in which it names files with a wildcard.</param>
    private sealed record Project(string Path, IReadOnlyList<string> References, IReadOnlyList<string> Links)
    {
        /// <summary>Whether a build of this project, apart from its references, can read a file.</summary>
        public bool Reads(string path)
        {
            return path.StartsWith(ParentOf(Path), StringComparison.Ordinal) || LinksTo(path);
        }

        public bool LinksTo(string path) =>
            Links.Any(link => link.EndsWith('/', StringComparison.Ordinal) ? path.StartsWith(link, StringComparison.Ordinal) : path == link);

        /// <summary>
        /// Reads the paths from the project file. MSBuild could list them too, but it takes many seconds to evaluate the solution.
        /// </summary>
        /// <exception cref="CheckFailedException">
        /// A path outside the project's directory starts with a property, which this cannot read.
        /// </exception>
        public static Project Read(Checkout checkout, string path, bool isConsumer = false)
        {
            List<string> references = [];
            List<string> links = [];
            var directory = checkout.PathTo(ParentOf(path));
            foreach (var include in XDocument.Load(checkout.PathTo(path)).Descendants().Attributes()
                .Where(attribute => attribute.Name.LocalName is "Include" or "Project")
                .SelectMany(attribute => attribute.Value.Replace('\\', '/').Split(
                    ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Where(named => named.Contains("../", StringComparison.Ordinal)))
            {
                // Some consumers anchor paths at the directory of their project. Solution projects use ../ directly.
                const string prefix = "$(MSBuildThisFileDirectory)";
                var named = isConsumer && include.StartsWith(prefix, StringComparison.Ordinal)
                    ? include[prefix.Length..]
                    : include;
                if (!named.StartsWith("../", StringComparison.Ordinal) || named.Contains('$', StringComparison.Ordinal))
                {
                    throw new CheckFailedException(
                        $"{path} names {named}. Start the path with ../ and use no property, so that CI can tell which tests " +
                        "a change affects.");
                }

                var target = System.IO.Path.GetRelativePath(
                    checkout.Root, System.IO.Path.GetFullPath(named, directory)).Replace('\\', '/');
                var wildcard = target.IndexOf('*', StringComparison.Ordinal);
                if (target.EndsWith("proj", StringComparison.Ordinal))
                {
                    references.AddRange(wildcard < 0
                        ? [target]
                        : checkout.Match(target.Split('/')).Select(
                            file => System.IO.Path.GetRelativePath(checkout.Root, file).Replace('\\', '/')));
                }
                else
                {
                    links.Add(wildcard < 0 ? target : ParentOf(target[..wildcard]));
                }
            }

            return new(path, references, links);
        }

        private static string ParentOf(string path)
        {
            return path[..(path.LastIndexOf('/', StringComparison.Ordinal) + 1)];
        }
    }
}

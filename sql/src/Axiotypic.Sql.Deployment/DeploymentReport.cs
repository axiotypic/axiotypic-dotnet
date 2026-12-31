// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// sqlpackage's deploy report. sqlpackage exits with 0 whatever it reports, certain data loss included, so nothing
/// is skipped: an operation, alert or element that is not known here fails the run, because no gate would see it.
/// </summary>
internal sealed class DeploymentReport
{
    private static readonly XNamespace s_namespace = "http://schemas.microsoft.com/sqlserver/dac/DeployReport/2012/02";

    // Every operation that sqlpackage 170 can report, each with whether the destructive gate refuses it. Add one only
    // with a decision about that.
    private static readonly Dictionary<string, bool> s_operations = new(StringComparer.Ordinal)
    {
        ["Create"] = false,
        // A dropped column or a new type is the data-loss gate's to refuse.
        ["Alter"] = false,
        ["Refresh"] = false,
        // The refactor log's two operations. Each item has the object's new name.
        ["Rename"] = false,
        ["MoveSchema"] = false,
        ["UnbindSchemabinding"] = false,
        ["RebindSchemabinding"] = false,
        // Drops the computed columns bound to a changed object. Their definitions compute them again.
        ["UnbindTable"] = false,
        ["RebindTable"] = false,
        // Each takes something off an object that a change needs, and puts it back.
        ["UnbindAuthorization"] = false,
        ["RebindAuthorization"] = false,
        ["UnbindExecuteAs"] = false,
        ["UnbindTriggerOrder"] = false,
        ["UnbindFulltextIndex"] = false,
        ["RebindFulltextIndex"] = false,
        ["UnbindFulltextStoplist"] = false,
        ["UnbindDataMotionConstraint"] = false,
        ["EncryptedParameterRefresh"] = false,
        ["LedgerHistoryTableRename"] = false,
        ["LedgerViewRename"] = false,
        ["EnableChangeTrackingDatabase"] = false,
        // Its consumers have to synchronize from the start.
        ["DisableChangeTrackingDatabase"] = true,
        // Each writes the rows of a table again, as a rebuild does.
        ["CreateTableAsSelect"] = true,
        ["ColumnEncryptionMigration"] = true,
        ["ColumnEncryptionRenameTemporaryTable"] = true,
        ["AddSystemVersioning"] = false,
        // The history table stays, as an ordinary table.
        ["DropSystemVersioning"] = false,
        ["Drop"] = true,
        // Copies the rows to a new table. Change tracking and change data capture lose their state, and
        // BlockOnPossibleDataLoss does not stop it.
        ["TableRebuild"] = true,
    };

    private static readonly HashSet<string> s_alerts = new(StringComparer.Ordinal)
    {
        "DataIssue", "DataMotion", "CreateClusteredIndex", "DropClusteredIndex",
    };

    private static readonly Dictionary<string, string[]> s_children = new(StringComparer.Ordinal)
    {
        ["DeploymentReport"] = ["Alerts", "Operations"],
        ["Alerts"] = ["Alert"],
        ["Alert"] = ["Issue"],
        ["Operations"] = ["Operation"],
        ["Operation"] = ["Item"],
        ["Item"] = ["Issue"],
        ["Issue"] = [],
    };

    private DeploymentReport(IReadOnlyList<ReportOperation> operations, IReadOnlyList<ReportAlert> alerts)
    {
        Operations = operations;
        Alerts = alerts;
    }

    public IReadOnlyList<ReportOperation> Operations { get; }

    public IReadOnlyList<ReportAlert> Alerts { get; }

    public IEnumerable<string> DataIssueTexts =>
        Alerts.Where(alert => alert.Name == "DataIssue").SelectMany(alert => alert.Issues);

    /// <summary>
    /// The destructive gate: whether the plan's drops and table rebuilds may run. It names each one either way.
    /// </summary>
    public GateResult DestructiveGate(bool allowed)
    {
        var operations = Operations.Where(operation => operation.IsDestructive).ToList();
        if (operations.Count is 0)
        {
            return GateResult.Pass("destructive");
        }

        var named = string.Join("; ", operations.Select(operation =>
            $"`{operation.Name}` {string.Join(", ", operation.Items.Select(item => item.Disposition switch
            {
                DropDisposition.Removal => $"`{item.Value}` (removal)",
                DropDisposition.Recreated => $"`{item.Value}` (recreated)",
                DropDisposition.Rebuilt => $"`{item.Value}` (rebuilt)",
                _ => $"`{item.Value}`",
            }))}"));
        return allowed
            ? GateResult.Pass("destructive", $"Allowed by the request: {named}.")
            : GateResult.Refuse("destructive",
                $"The plan contains destructive operations: {named}. Allow destructive operations if every one is intended.");
    }

    public static DeploymentReport Load(string path, Dacpac dacpac)
    {
        var root = XDocument.Load(path).Root ?? throw new SqlDeploymentException($"{path} is empty.");
        if (NameOf(root) is not "DeploymentReport")
        {
            throw new SqlDeploymentException($"The report's root element is <{root.Name.LocalName}>, not <DeploymentReport>.");
        }

        AssertChildren(root);
        var alerts = new List<ReportAlert>();
        foreach (var alert in root.Elements(s_namespace + "Alerts").SelectMany(Children))
        {
            var name = (string?)alert.Attribute("Name") ?? "";
            if (!s_alerts.Contains(name))
            {
                throw new SqlDeploymentException($"Unrecognized alert '{name}'. An alert names a consequence of the script, so one this library does not know is one no gate reads.");
            }

            var issues = Children(alert).Select(issue => (string?)Leaf(issue).Attribute("Value")).ToList();
            if (issues.Count is 0 || issues.Any(string.IsNullOrEmpty))
            {
                throw new SqlDeploymentException($"<Alert Name=\"{name}\"> carries an issue without text, which no gate can classify.");
            }

            alerts.Add(new ReportAlert(name, issues!));
        }

        // DacFx writes one <Operation> per name, but nothing says it must: a second accumulates.
        var operations = new List<(string Name, List<ReportItem> Items)>();
        foreach (var operation in root.Elements(s_namespace + "Operations").SelectMany(Children))
        {
            var name = (string?)operation.Attribute("Name") ?? "";
            if (!s_operations.ContainsKey(name))
            {
                throw new SqlDeploymentException($"Unrecognized operation '{name}'. sqlpackage exits 0 whatever it reports, so one this library does not know is one the destructive gate never sees.");
            }

            var items = Children(operation)
                .Select(item =>
                {
                    // An item's <Issue> is a cross-reference by id; nothing reads it, but it is checked.
                    foreach (var issue in Children(item))
                    {
                        _ = Leaf(issue);
                    }

                    return new ReportItem((string?)item.Attribute("Value") ?? "", (string?)item.Attribute("Type"));
                })
                .ToList();
            var existing = operations.FindIndex(entry => entry.Name == name);
            if (existing >= 0)
            {
                operations[existing].Items.AddRange(items);
            }
            else
            {
                operations.Add((name, items));
            }
        }

        return new DeploymentReport(
            operations.Select(operation => new ReportOperation(operation.Name, s_operations[operation.Name], Dispose(operation, operations, dacpac))).ToList(),
            alerts);
    }

    // What becomes of each dropped object, for the message only: the gate refuses every Drop alike. A rebuilt
    // table's constraints are written inline, so no Create pairs with them and the model says whose they are.
    private static List<ReportItem> Dispose(
        (string Name, List<ReportItem> Items) operation, List<(string Name, List<ReportItem> Items)> operations, Dacpac dacpac)
    {
        if (operation.Name is not "Drop")
        {
            return operation.Items;
        }

        var created = operations.Where(entry => entry.Name == "Create").SelectMany(entry => entry.Items)
            .Select(item => (item.Value, item.Type)).ToHashSet();
        var rebuilt = operations.Where(entry => entry.Name == "TableRebuild").SelectMany(entry => entry.Items)
            .Select(item => item.Value).ToHashSet(StringComparer.Ordinal);
        var owners = rebuilt.Count is 0 ? [] : dacpac.TableBoundObjects();
        return operation.Items
            .Select(item => item with
            {
                Disposition = created.Contains((item.Value, item.Type)) ? DropDisposition.Recreated
                    : owners.TryGetValue((item.Value, item.Type ?? ""), out var table) && rebuilt.Contains(table) ? DropDisposition.Rebuilt
                    : DropDisposition.Removal,
            })
            .ToList();
    }

    private static IEnumerable<XElement> Children(XElement element)
    {
        AssertChildren(element);
        return element.Elements();
    }

    private static XElement Leaf(XElement element)
    {
        AssertChildren(element);
        return element;
    }

    private static void AssertChildren(XElement element)
    {
        var name = NameOf(element);
        foreach (var child in element.Elements())
        {
            if (!s_children[name].Contains(NameOf(child), StringComparer.Ordinal))
            {
                throw new SqlDeploymentException($"<{name}> contains an unrecognized <{child.Name.LocalName}> element: report content no gate reads.");
            }
        }
    }

    private static string NameOf(XElement element) =>
        element.Name.Namespace == s_namespace
            ? element.Name.LocalName
            : throw new SqlDeploymentException($"<{element.Name.LocalName}> is not in the DeployReport namespace, so sqlpackage did not write it.");
}

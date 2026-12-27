// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>An alert in a deploy report.</summary>
/// <param name="Name">The alert, as sqlpackage names it.</param>
/// <param name="Issues">What it warns of.</param>
public sealed record ReportAlert(string Name, IReadOnlyList<string> Issues);

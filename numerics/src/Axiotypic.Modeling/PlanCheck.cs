// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace Axiotypic.Modeling;

/// <summary>The result of checking a study against a plan. No model has been fitted.</summary>
public sealed class PlanCheck
{
    // Enough to show what is wrong. Issues has the others.
    private const int MostInMessage = 5;

    internal PlanCheck(RunIssue[] issues) => Issues = ImmutableCollectionsMarshal.AsImmutableArray(issues);

    /// <summary>Gets the issues. The same plan, study and request always give the same issues in the same order.</summary>
    /// <remarks>
    /// The list has every issue with the columns and the rows. It names about the first 2,000 cells of a grid that have no
    /// row, or fewer if their names are long. One more issue then says how many it leaves out. The same applies to groups of
    /// a grid that are not in the plan.
    /// </remarks>
    public IReadOnlyList<RunIssue> Issues { get; }

    /// <summary>Gets whether the study can be bound to the plan. Notes can remain in <see cref="Issues"/>.</summary>
    public bool IsValid => !Issues.Any(issue => issue.IsBlocking);

    /// <summary>Throws an exception that describes the first blocking issues, if there are any.</summary>
    /// <exception cref="InvalidOperationException">The study cannot be bound to the plan. The message can quote the study.</exception>
    public void ThrowIfInvalid()
    {
        var blocking = Issues.Where(issue => issue.IsBlocking).ToArray();
        if (blocking.Length == 0)
        {
            return;
        }

        var message = new StringBuilder("The study cannot be bound to the plan.");
        foreach (var issue in blocking.Take(MostInMessage))
        {
            message.Append(' ').Append(issue);
        }

        if (blocking.Length > MostInMessage)
        {
            message.Append(CultureInfo.InvariantCulture, $" There are {blocking.Length - MostInMessage} more in Issues.");
        }

        throw new InvalidOperationException(message.ToString());
    }
}

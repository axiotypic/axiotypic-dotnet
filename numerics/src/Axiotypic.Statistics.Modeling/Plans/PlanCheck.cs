// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The result of checking a study against a plan. No model has been fitted.</summary>
public sealed class PlanCheck : IContentSource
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

    /// <summary>Gets whether the study can be bound to the plan.</summary>
    /// <remarks>
    /// <see cref="Issues"/> can still have notes, and issues that block one method or the comparison with an earlier run. See
    /// <see cref="RunIssue.Scope"/>.
    /// </remarks>
    public bool IsValid => !Issues.Any(issue => issue.StopsBinding);

    /// <summary>States whether the study can be bound and shows up to <see cref="ContentOptions.MaxRows"/> issues.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var blockers = Issues.Count(issue => issue.StopsBinding);
        Block result = blockers == 0 ? new ParagraphBlock("The study can be bound to the plan.")
            : new CalloutBlock(CalloutKind.Warning, options.Text($"The study cannot be bound to the plan. Issues that stop binding: {blockers}."));
        return RichContent.Create(result).WithIssues(options, Issues);
    }

    /// <summary>Writes the check in the invariant culture. Messages can quote numbers from the study.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Throws an exception that describes the first issues that stop the binding, if there are any.</summary>
    /// <exception cref="InvalidOperationException">The study cannot be bound to the plan. The message can quote the study.</exception>
    public void ThrowIfInvalid()
    {
        var count = Issues.Count(issue => issue.StopsBinding);
        if (count == 0)
        {
            return;
        }

        var message = new StringBuilder("The study cannot be bound to the plan.");
        foreach (var issue in Issues.Where(issue => issue.StopsBinding).Take(MostInMessage))
        {
            message.Append(' ').Append(issue);
        }

        if (count > MostInMessage)
        {
            message.Append(CultureInfo.InvariantCulture, $" There are {count - MostInMessage} more in Issues.");
        }

        throw new InvalidOperationException(message.ToString());
    }
}

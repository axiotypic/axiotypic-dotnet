// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>What a table says about the rows, columns and digits that it does not show. Every writer uses the same words.</summary>
internal static class TableNotes
{
    /// <summary>What stands in place of the rows that are left out.</summary>
    public static RichText Omitted(OmittedRows rows, ContentOptions options) =>
        options.Text($"({rows.Count:N0} {(rows.Count is 1 ? "row" : "rows")} not shown)");

    /// <summary>What stands below a table in which some numbers lost digits.</summary>
    public static RichText Rounded(int digits, ContentOptions options) =>
        options.Text($"Some numbers are rounded to {digits} significant {(digits is 1 ? "digit" : "digits")} or to a whole number.");

    /// <summary>What stands below a table that leaves out columns, because of the limit or because a terminal is too narrow.</summary>
    public static RichText Dropped(int count, int total, bool isTooWide, ContentOptions options)
    {
        var reason = !isTooWide ? "" : count is 1 ? "does not fit and " : "do not fit and ";
        return options.Text($"{count:N0} of {total:N0} columns {reason}{(count is 1 ? "is" : "are")} not shown.");
    }
}

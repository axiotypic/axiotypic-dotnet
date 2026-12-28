// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>What a table says about the rows, columns and digits that it does not show. Every writer uses the same words.</summary>
internal static class TableNotes
{
    // Do not call options.Text here. Text from the options can hold any value, so each program that writes text would keep the
    // content of all its types when it is trimmed. For a figure, that includes the default fonts.

    /// <summary>What stands in place of the rows that are left out.</summary>
    public static RichText Omitted(OmittedRows rows, ContentOptions options) =>
        $"({Number(rows.Count, options)} {(rows.Count is 1 ? "row" : "rows")} not shown)";

    /// <summary>What stands below a table in which some numbers lost digits.</summary>
    public static RichText Rounded(int digits, ContentOptions options) =>
        $"Some numbers are rounded to {ValueText.Of(digits, null, options.FormatProvider)} significant {(digits is 1 ? "digit" : "digits")} or to a whole number.";

    /// <summary>What stands below a table that leaves out columns, because of the limit or because a terminal is too narrow.</summary>
    public static RichText Dropped(int count, int total, bool isTooWide, ContentOptions options)
    {
        var reason = !isTooWide ? "" : count is 1 ? "does not fit and " : "do not fit and ";
        return $"{Number(count, options)} of {Number(total, options)} columns {reason}{(count is 1 ? "is" : "are")} not shown.";
    }

    private static string Number(long count, ContentOptions options) => ValueText.Of(count, "N0", options.FormatProvider);
}

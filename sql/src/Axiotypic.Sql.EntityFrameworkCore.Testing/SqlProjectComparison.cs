// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Axiotypic.Sql.EntityFrameworkCore.Testing;

/// <summary>
/// How an EF Core model differs from the DACPAC that a SQL project builds. No database is needed: EF Core supplies the
/// model that it would create migrations from, and the DACPAC contains the project's model.
/// </summary>
/// <remarks>
/// The comparison starts from the EF Core model, so a table or view that the model does not map is not compared.
/// Default values, computed expressions, indexes, unique constraints, collations and triggers are not compared either.
/// The DACPAC must contain one <c>model.xml</c> of at most 256 MiB uncompressed without a document type declaration.
/// A check constraint may have up to 128 nested groups of parentheses. The reader rejects duplicate primary keys,
/// empty or repeated key columns, incomplete foreign key pairs, unknown delete actions and invalid Boolean flags
/// for case sensitivity, nullability, identity and maximum length.
/// </remarks>
/// <example>
/// <code>
/// using var context = new ShopContext(new DbContextOptionsBuilder&lt;ShopContext&gt;().UseSqlServer().Options);
/// SqlProjectComparison.Create(context, "Shop.Database.dacpac").ThrowIfDifferent();
/// </code>
/// </example>
public sealed class SqlProjectComparison
{
    private readonly string _model;

    private SqlProjectComparison(string model, IReadOnlyList<ModelDifference> differences, SqlProjectComparisonOptions options)
    {
        _model = model;
        var known = new Dictionary<(ModelDifferenceRule, string), KnownDifference>();
        var duplicates = new List<KnownDifference>();
        foreach (var difference in options.KnownDifferences)
        {
            if (!known.TryAdd((difference.Rule, difference.ObjectName), difference))
            {
                duplicates.Add(difference);
            }
        }

        var other = differences.Where(difference => !known.ContainsKey((difference.Rule, difference.ObjectName))).ToList();
        var found = differences.Select(difference => (difference.Rule, difference.ObjectName)).ToHashSet();
        Unexpected = [.. other.Where(difference => !options.ReportedRules.Contains(difference.Rule))];
        Reported = [.. other.Where(difference => options.ReportedRules.Contains(difference.Rule))];
        Stale = [.. known.Where(pair => !found.Contains(pair.Key)).Select(pair => pair.Value)];
        Duplicates = duplicates.AsReadOnly();
    }

    /// <summary>The differences that fail the comparison.</summary>
    public IReadOnlyList<ModelDifference> Unexpected { get; }

    /// <summary>The differences under rules that are only reported.</summary>
    public IReadOnlyList<ModelDifference> Reported { get; }

    /// <summary>The known differences that no longer occur. They fail the comparison, so that they get deleted.</summary>
    public IReadOnlyList<KnownDifference> Stale { get; }

    /// <summary>The known differences recorded more than once. They fail the comparison.</summary>
    public IReadOnlyList<KnownDifference> Duplicates { get; }

    /// <summary>Whether the model matches, apart from known and reported differences.</summary>
    public bool Matches => Unexpected.Count is 0 && Stale.Count is 0 && Duplicates.Count is 0;

    /// <summary>Compares a context's model with a DACPAC. It never opens the context's connection.</summary>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpacPath">The path of the DACPAC.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server.</exception>
    /// <exception cref="FileNotFoundException">There is no such DACPAC.</exception>
    /// <exception cref="InvalidDataException">The file is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison Create(DbContext context, string dacpacPath) => Create(context, dacpacPath, null);

    /// <summary>Compares a context's model with a DACPAC. It never opens the context's connection.</summary>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpacPath">The path of the DACPAC.</param>
    /// <param name="options">What to accept, or null for the defaults.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server.</exception>
    /// <exception cref="FileNotFoundException">There is no such DACPAC.</exception>
    /// <exception cref="InvalidDataException">The file is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison Create(DbContext context, string dacpacPath, SqlProjectComparisonOptions? options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dacpacPath);
        using var dacpac = File.OpenRead(dacpacPath);
        return Create(context, dacpac, options);
    }

    /// <summary>Compares a context's model with a DACPAC. It never opens the context's connection.</summary>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpac">The DACPAC, which is left open.</param>
    /// <param name="options">What to accept, or null for the defaults.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server.</exception>
    /// <exception cref="InvalidDataException">The stream is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison Create(DbContext context, Stream dacpac, SqlProjectComparisonOptions? options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dacpac);
        if (!context.Database.IsSqlServer())
        {
            throw new ArgumentException($"{context.GetType().Name} does not use SQL Server, so its model has other types.", nameof(context));
        }

        // The design-time model has what the run-time model leaves out, such as each column's order and foreign keys
        // that are excluded from migrations.
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        return Create(context.GetType().Name, ContextModelComparer.Compare(model, SqlProjectSchema.Load(dacpac)), options);
    }

    /// <summary>
    /// Compares a context's model with a DACPAC that a stream holds, with the default options. It never opens the
    /// context's connection.
    /// </summary>
    /// <remarks>
    /// To choose the options, call <see cref="Create(DbContext, Stream, SqlProjectComparisonOptions?)"/>. This method has a
    /// name of its own so that <c>Create(context, null)</c> still means the overload that takes a path.
    /// </remarks>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpac">The DACPAC, which is left open.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server.</exception>
    /// <exception cref="InvalidDataException">The stream is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison CreateFromStream(DbContext context, Stream dacpac) => Create(context, dacpac, null);

    internal static SqlProjectComparison Create(string model, IReadOnlyList<ModelDifference> differences, SqlProjectComparisonOptions? options) =>
        new(model, differences, options ?? new SqlProjectComparisonOptions());

    /// <summary>Fails a test when the model does not match.</summary>
    /// <exception cref="SqlProjectMismatchException">It does not match. The message is <see cref="ToString"/>.</exception>
    public void ThrowIfDifferent()
    {
        if (!Matches)
        {
            throw new SqlProjectMismatchException(ToString());
        }
    }

    /// <summary>Lists unexpected, stale, duplicate and reported differences, one on each line.</summary>
    public override string ToString()
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"The model of {_model} {(Matches ? "matches" : "does not match")} the SQL project.").AppendLine();
        Append(text, Unexpected, "Differences to fix, or to record as known:");
        Append(text, Stale, "Known differences that no longer occur, to delete:");
        Append(text, Duplicates, "Known differences recorded more than once, to delete:");
        Append(text, Reported, "Differences that are only reported:");
        return text.ToString();
    }

    private static void Append<T>(StringBuilder text, IReadOnlyList<T> items, string heading)
    {
        if (items.Count is 0)
        {
            return;
        }

        text.AppendLine().AppendLine(heading);
        foreach (var item in items)
        {
            text.Append("  ");
            // SQL identifiers can contain line breaks. Keep the original name for matching known differences.
            foreach (var character in $"{item}")
            {
                if (char.IsControl(character) || character is '\u2028' or '\u2029')
                {
                    text.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
                }
                else
                {
                    text.Append(character);
                }
            }

            text.AppendLine();
        }
    }
}

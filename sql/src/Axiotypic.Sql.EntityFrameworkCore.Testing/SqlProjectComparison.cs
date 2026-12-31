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
/// By default four rules only report differences, including a required SQL column that the model omits.
/// Use <see cref="SqlProjectComparisonOptions.Strict"/> to fail on every detected difference.
/// </remarks>
/// <example>
/// <code>
/// using var context = new ShopContext(new DbContextOptionsBuilder&lt;ShopContext&gt;().UseSqlServer().Options);
/// SqlProjectComparison.Create(context, "Shop.Database.dacpac", SqlProjectComparisonOptions.Strict).ThrowIfDifferent();
/// </code>
/// </example>
public sealed class SqlProjectComparison
{
    private readonly string _model;

    private SqlProjectComparison(string model, IReadOnlyList<ModelDifference> differences, SqlProjectComparisonOptions options,
        ContextModelComparer.ForeignKeyNames foreignKeys)
    {
        _model = model;
        Differences = differences;
        var known = new Dictionary<(ModelDifferenceRule, string), KnownDifference>();
        var duplicates = new List<KnownDifference>();
        var ambiguous = new List<KnownDifference>();
        foreach (var difference in options.KnownDifferences)
        {
            var name = foreignKeys.Resolve(difference);
            if (name is null)
            {
                ambiguous.Add(difference);
            }
            else if (!known.TryAdd((difference.Rule, name), difference))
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
        Ambiguous = ambiguous.AsReadOnly();
    }

    /// <summary>
    /// All differences found, including accepted and reported ones, ordered by object name and rule.
    /// The comparison captures this list before it applies the options.
    /// </summary>
    public IReadOnlyList<ModelDifference> Differences { get; }

    /// <summary>The differences that fail the comparison.</summary>
    public IReadOnlyList<ModelDifference> Unexpected { get; }

    /// <summary>The differences under rules that are only reported.</summary>
    public IReadOnlyList<ModelDifference> Reported { get; }

    /// <summary>The known differences that no longer occur. They fail the comparison, so that they get deleted.</summary>
    public IReadOnlyList<KnownDifference> Stale { get; }

    /// <summary>The known differences recorded more than once. They fail the comparison.</summary>
    public IReadOnlyList<KnownDifference> Duplicates { get; }

    /// <summary>
    /// Known differences whose names omit the referenced columns and match several relationships for the same rule.
    /// They fail the comparison. Use the full names from <see cref="Differences"/> to specify which ones to accept.
    /// </summary>
    public IReadOnlyList<KnownDifference> Ambiguous { get; }

    /// <summary>Whether the model matches, apart from known and reported differences.</summary>
    public bool Matches => Unexpected.Count is 0 && Stale.Count is 0 && Duplicates.Count is 0 && Ambiguous.Count is 0;

    /// <summary>Compares a context's model with a DACPAC. It never opens the context's connection.</summary>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpacPath">The path of the DACPAC.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server or the path is blank.</exception>
    /// <exception cref="FileNotFoundException">There is no such DACPAC.</exception>
    /// <exception cref="InvalidDataException">The file is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison Create(DbContext context, string dacpacPath) => Create(context, dacpacPath, null);

    /// <summary>Compares a context's model with a DACPAC. It never opens the context's connection.</summary>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpacPath">The path of the DACPAC.</param>
    /// <param name="options">What to accept, or null for the defaults.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server, the path is blank or the options are invalid.</exception>
    /// <exception cref="FileNotFoundException">There is no such DACPAC.</exception>
    /// <exception cref="InvalidDataException">The file is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison Create(DbContext context, string dacpacPath, SqlProjectComparisonOptions? options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(dacpacPath);
        var settings = Validate(context, options);
        using var dacpac = File.OpenRead(dacpacPath);
        return Compare(context, dacpac, settings);
    }

    /// <summary>Compares a context's model with a DACPAC. It never opens the context's connection.</summary>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpac">The DACPAC, which is left open.</param>
    /// <param name="options">What to accept, or null for the defaults.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server, the stream cannot be read or the options are invalid.</exception>
    /// <exception cref="InvalidDataException">The stream is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison Create(DbContext context, Stream dacpac, SqlProjectComparisonOptions? options) =>
        CreateFromStream(context, dacpac, options);

    /// <summary>Compares a context's model with a DACPAC in a stream, using the default options. It never opens the context's connection.</summary>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpac">The DACPAC, which is left open. Its position can change.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server or the stream cannot be read.</exception>
    /// <exception cref="InvalidDataException">The stream is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison CreateFromStream(DbContext context, Stream dacpac) => CreateFromStream(context, dacpac, null);

    /// <summary>Compares a context's model with a DACPAC in a stream. It never opens the context's connection.</summary>
    /// <param name="context">
    /// The context, using SQL Server, with every option and service that changes its model. It needs no connection string.
    /// </param>
    /// <param name="dacpac">The DACPAC, which is left open. Its position can change.</param>
    /// <param name="options">What to accept, or null for the defaults.</param>
    /// <exception cref="ArgumentException">The context does not use SQL Server, the stream cannot be read or the options are invalid.</exception>
    /// <exception cref="InvalidDataException">The stream is not a DACPAC, or its model has something this cannot read.</exception>
    public static SqlProjectComparison CreateFromStream(DbContext context, Stream dacpac, SqlProjectComparisonOptions? options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dacpac);
        var settings = Validate(context, options);
        if (!dacpac.CanRead)
        {
            throw new ArgumentException("The DACPAC stream must be readable.", nameof(dacpac));
        }

        return Compare(context, dacpac, settings);
    }

    private static SqlProjectComparisonOptions Validate(DbContext context, SqlProjectComparisonOptions? options)
    {
        var settings = SqlProjectComparisonOptions.Snapshot(options);
        if (!context.Database.IsSqlServer())
        {
            throw new ArgumentException($"{context.GetType().Name} does not use SQL Server, so its model has other types.", nameof(context));
        }

        return settings;
    }

    private static SqlProjectComparison Compare(DbContext context, Stream dacpac, SqlProjectComparisonOptions options)
    {
        // The design-time model has what the run-time model leaves out, such as each column's order and foreign keys
        // that are excluded from migrations.
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var foreignKeys = new ContextModelComparer.ForeignKeyNames();
        var differences = ContextModelComparer.Compare(model, SqlProjectSchema.Load(dacpac), foreignKeys);
        return new SqlProjectComparison(context.GetType().Name, differences, options, foreignKeys);
    }

    internal static SqlProjectComparison Create(string model, IReadOnlyList<ModelDifference> differences, SqlProjectComparisonOptions? options) =>
        new(model, [.. differences], SqlProjectComparisonOptions.Snapshot(options), new ContextModelComparer.ForeignKeyNames());

    /// <summary>Fails a test when the model does not match.</summary>
    /// <exception cref="SqlProjectMismatchException">
    /// It does not match. The exception holds this comparison and its message is <see cref="ToString"/>.
    /// </exception>
    public void ThrowIfDifferent()
    {
        if (!Matches)
        {
            throw new SqlProjectMismatchException(this);
        }
    }

    /// <summary>Lists unexpected, stale, duplicate, ambiguous and reported differences, one on each line.</summary>
    public override string ToString()
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"The model of {_model} {(Matches ? "matches" : "does not match")} the SQL project.").AppendLine();
        Append(text, Unexpected, "Differences to fix, or to record as known:");
        Append(text, Stale, "Known differences that no longer occur, to delete:");
        Append(text, Duplicates, "Known differences recorded more than once, to delete:");
        Append(text, Ambiguous, "Known differences that match several foreign keys. Include the referenced columns in each name:");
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

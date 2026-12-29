// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>Compares variable representations without guessing equivalence between different identifiers.</summary>
public static class DefinitionCompatibility
{
    private static readonly CompatibilityReport SameDefinition = new(true, []);
    private static readonly CompatibilityReport SameRepresentation = new(false, []);

    /// <summary>Compares semantics, storage and domains. Translations and nominal display order may differ.</summary>
    /// <remarks>The path of a category that differs gives its position in <paramref name="left"/>.</remarks>
    public static CompatibilityReport Compare(IVariableDefinition left, IVariableDefinition right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        List<ValidationIssue>? differences = null;
        bool sameId = left.Id == right.Id;

        if (left is not ICatalogEntry entry || right is not ICatalogEntry otherEntry)
        {
            return new CompatibilityReport(sameId,
                [new ValidationIssue("UnsupportedDomain", "domain", "Unrecognized definition implementation.")]);
        }

        if (ReferenceEquals(left, right))
        {
            return SameDefinition;
        }

        Check(left.ValueType == right.ValueType, "valueType");
        Check(left.Scale == right.Scale, "scale");
        Check(left.StorageUnit?.Kind == right.StorageUnit?.Kind, "quantityKind");
        Check(left.StorageUnit?.Code == right.StorageUnit?.Code, "unit");
        Check(left.Metadata.PropertyKey == right.Metadata.PropertyKey, "metadata.propertyKey");
        Check(left.Metadata.PopulationKey == right.Metadata.PopulationKey, "metadata.populationKey");
        Check(left.DomainKind == right.DomainKind, "domain.kind");

        var a = left.DescribeDomain();
        var b = right.DescribeDomain();
        if (a.Kind == DomainKind.Custom || b.Kind == DomainKind.Custom)
        {
            (differences ??= []).Add(new ValidationIssue("UnsupportedDomain", "domain",
                "Custom domains do not have a portable representation.", left.Id));
        }
        else if (a.Kind == b.Kind && left.ValueType == right.ValueType)
        {
            if (a.Kind == DomainKind.Numeric)
            {
                Check(Equals(a.Minimum, b.Minimum), "domain.minimum");
                Check(Equals(a.Maximum, b.Maximum), "domain.maximum");
            }
            else
            {
                Check(a.Categories.Count == b.Categories.Count, "domain.categories");
                bool anyOrder = left.Scale == MeasurementScale.Nominal && right.Scale == MeasurementScale.Nominal;
                Dictionary<string, CategoryDescription>? byKey = null;
                for (int i = 0; i < a.Categories.Count; i++)
                {
                    var category = a.Categories[i];
                    var other = i < b.Categories.Count ? b.Categories[i] : null;
                    if (anyOrder && category.Key != other?.Key)
                    {
                        // A reordered match needs only the existing code index. Look up keys separately on a
                        // conflict to distinguish a missing key from a changed code.
                        if (byKey is null && otherEntry.HasCategory(category)) continue;
                        byKey ??= b.Categories.ToDictionary(c => c.Key, StringComparer.Ordinal);
                        other = byKey.GetValueOrDefault(category.Key);
                    }

                    // Most comparisons find no difference, so format a path only for one that does.
                    if (category.Key != other?.Key)
                    {
                        Differ(FormattableString.Invariant($"domain.categories[{i}].key"));
                    }

                    if (other is not null && !entry.CodesEqual(category.Code, other.Code))
                    {
                        Differ(FormattableString.Invariant($"domain.categories[{i}].code"));
                    }
                }
            }
        }

        if (differences is not null) return new CompatibilityReport(sameId, differences);
        return sameId ? SameDefinition : SameRepresentation;

        void Check(bool matches, string path)
        {
            if (!matches) Differ(path);
        }

        void Differ(string path) =>
            (differences ??= []).Add(new ValidationIssue("DefinitionConflict", path, "Variable representations differ.", left.Id));
    }
}

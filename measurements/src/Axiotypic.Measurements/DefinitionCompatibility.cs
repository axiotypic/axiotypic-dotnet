// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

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
                CompareCategories(a.Categories, b.Categories);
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

        void KeyDiffers(int i) => Differ(string.Create(CultureInfo.InvariantCulture, $"domain.categories[{i}].key"));

        void CodeDiffers(int i) => Differ(string.Create(CultureInfo.InvariantCulture, $"domain.categories[{i}].code"));

        void CompareCategories(IReadOnlyList<CategoryDescription> first, IReadOnlyList<CategoryDescription> second)
        {
            Check(first.Count == second.Count, "domain.categories");
            bool anyOrder = left.Scale == MeasurementScale.Nominal && right.Scale == MeasurementScale.Nominal;
            List<int>? conflicts = null;
            for (int i = 0; i < first.Count; i++)
            {
                var category = first[i];
                var other = i < second.Count ? second[i] : null;
                if (category.Key != other?.Key)
                {
                    if (anyOrder)
                    {
                        if (!otherEntry.HasCategory(category)) (conflicts ??= []).Add(i);
                        continue;
                    }

                    KeyDiffers(i);
                }

                if (other is not null && !entry.CodesEqual(category.Code, other.Code))
                {
                    // Once a key needs looking up, defer later differences to preserve left-hand order.
                    if (conflicts is null) CodeDiffers(i);
                    else conflicts.Add(i);
                }
            }

            if (conflicts is null) return;

            // An unmatched nominal pair has a changed code if its key still exists. Search the right
            // codebook once, keeping only the disputed keys when there are several.
            if (conflicts.Count == 1)
            {
                int index = conflicts[0];
                string key = first[index].Key;
                for (int i = 0; i < second.Count; i++)
                {
                    if (second[i].Key != key) continue;
                    CodeDiffers(index);
                    return;
                }

                KeyDiffers(index);
                return;
            }

            var missing = new HashSet<string>(conflicts.Count, StringComparer.Ordinal);
            foreach (int i in conflicts) missing.Add(first[i].Key);
            for (int i = 0; i < second.Count && missing.Count > 0; i++) missing.Remove(second[i].Key);
            foreach (int i in conflicts)
            {
                if (missing.Count > 0 && missing.Contains(first[i].Key)) KeyDiffers(i);
                else CodeDiffers(i);
            }
        }
    }
}

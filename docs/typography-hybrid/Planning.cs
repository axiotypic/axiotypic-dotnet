// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using HybridTrial;
using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Shaping.Otl;

namespace SharpAstro.Fonts.Shaping.Otl
{
    // The replay makes LayoutTable partial in a generated copy of the pinned source file.
    internal sealed partial class LayoutTable
    {
        internal string VisitSystem(Key key, Action<Tag, ushort[], bool> visit)
        {
            var script = _scripts.ContainsKey(key.Script) ? key.Script : DfltScript;
            if (!_scripts.TryGetValue(script, out var systems)) return "none";
            var named = key.Language != default && systems.ContainsKey(key.Language);
            if (!systems.TryGetValue(named ? key.Language : DefaultLangSysTag, out var system)) return "none";

            void Visit(ushort index, bool required)
            {
                if (index >= _features.Length) throw new InvalidDataException("Invalid feature index.");
                var feature = _features[index];
                visit(feature.Tag, feature.LookupIndices, required);
            }
            if (system.RequiredFeatureIndex != LangSys.NoRequiredFeature)
                Visit(system.RequiredFeatureIndex, true);
            foreach (var index in system.FeatureIndices) Visit(index, false);
            return script + "/" + (named ? key.Language.ToString().TrimEnd() : "default");
        }
    }
}

namespace SharpAstro.Fonts.Shaping
{
    internal sealed class ShapePlan
    {
        internal readonly record struct PlannedLookup(ushort LookupIndex, ushort Mask);
        internal PlannedLookup[] SubstitutionLookups { get; }
        internal PlannedLookup[] PositioningLookups { get; }
        internal string SubstitutionSystem { get; }
        internal string PositioningSystem { get; }
        private readonly Dictionary<Tag, ushort> _forms = new();
        internal ushort GsubFeatureMask(Tag tag) => _forms.GetValueOrDefault(tag);

        internal ShapePlan(Face face, Key key)
        {
            var policy = Shaper.SelectShaper(key.Script);
            var overrides = key.Overrides.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .ToDictionary(x => Tag.Parse(x[..4]), x => x[5] == '1');
            var available = new HashSet<Tag>();
            foreach (Tag form in policy.PerGlyphFeatures)
            {
                if (_forms.Count == 15) throw new NotSupportedException("No more positional mask bits.");
                _forms.Add(form, (ushort)(2 << _forms.Count));
            }

            (string, PlannedLookup[]) Build(LayoutTable? table, Tag[] defaults, bool substitution)
            {
                if (table is null) return ("none", []);
                var masks = new SortedDictionary<ushort, ushort>();
                string system = table.VisitSystem(key, (tag, indices, required) =>
                {
                    available.Add(tag);
                    bool enabled = overrides.GetValueOrDefault(tag, defaults.Contains(tag) || tag == new Tag("locl"));
                    if (required && overrides.TryGetValue(tag, out var on) && !on)
                        throw new NotSupportedException("Required feature " + tag);
                    if (!required && !enabled) return;
                    // Bit zero applies across the run. Higher bits are set by the Arabic joining pass.
                    ushort mask = substitution && !required && _forms.TryGetValue(tag, out var bit) ? bit : (ushort)1;
                    foreach (ushort index in indices)
                    {
                        if (index >= table.Lookups.Length) throw new InvalidDataException("Invalid lookup index.");
                        masks[index] = (ushort)(masks.GetValueOrDefault(index) | mask);
                    }
                });
                return (system, masks.Select(pair => new PlannedLookup(pair.Key, pair.Value)).ToArray());
            }

            (SubstitutionSystem, SubstitutionLookups) = Build(face.Substitutions, policy.GsubFeatures, true);
            (PositioningSystem, PositioningLookups) = Build(face.Positions, policy.GposFeatures, false);
            foreach (var tag in overrides.Keys)
                if (!available.Contains(tag)) throw new NotSupportedException("Feature absent from the selected systems: " + tag);
        }
    }
}

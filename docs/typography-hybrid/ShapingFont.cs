// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Shaping.Otl;

namespace SharpAstro.Fonts.Shaping;

// Bind one immutable plan to the existing runner contract. Reuse parsed tables on the face.
public sealed class ShapingFont
{
    internal HybridTrial.Face Font { get; }
    internal ShapePlan Plan { get; }
    internal GdefTable Gdef => Font.Definitions;
    internal LookupRunner? GsubRunner { get; }
    internal LookupRunner? GposRunner { get; }
    private readonly HybridTrial.Key _key;

    internal ShapingFont(HybridTrial.Face face, HybridTrial.Key key)
    {
        Font = face;
        _key = key;
        Plan = new ShapePlan(face, key);
        if (face.Substitutions is { } sub) GsubRunner = new LookupRunner(this, sub, true);
        if (face.Positions is { } pos) GposRunner = new LookupRunner(this, pos, false);
    }

    internal ShapePlan GetPlan(Tag script, ShapeDirection direction) =>
        script == _key.Script && direction == _key.Direction ? Plan : throw new InvalidOperationException();
}

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What a replay must have in common with the run that it repeats, apart from the choices in the request.</summary>
internal sealed record ReplayedRun(AnalysisPlan Plan, string StudyId, string Revision, StudyFingerprint Fingerprint);

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Stan;

// The posteriors were chosen before the first comparison with the reference draws. A trial with another seed recorded the
// time and the mixing of each, and did not read the reference. README.md has every result. It also names the posteriors
// that are left out, with the reason. One of them was in the first comparison and did not meet the rules for mixing.
internal static class StanPosteriors
{
    public const string EightSchools = "eight_schools-eight_schools_noncentered";

    // 36 posteriors with 174 parameters. Each parameter has a mean and a mean square.
    public const int Comparisons = 348;

    public static IReadOnlyList<StanPosterior> All { get; } =
    [
        new("Rate_1_data-Rate_1_model"),
        new("Rate_2_data-Rate_2_model"),
        new("Rate_3_data-Rate_3_model"),
        new("Rate_5_data-Rate_5_model"),
        new("arK-arK"),
        new("bball_drive_event_0-hmm_drive_0"),
        new("bball_drive_event_1-hmm_drive_1"),
        new("dogs-dogs"),
        new("dogs-dogs_hierarchical"),
        new("earnings-earn_height"),
        new("earnings-log10earn_height"),
        new("earnings-logearn_height"),
        new("earnings-logearn_height_male"),
        new("earnings-logearn_interaction"),
        new("earnings-logearn_interaction_z"),
        new("earnings-logearn_logheight_male"),
        new("eight_schools-eight_schools_noncentered"),
        new("garch-garch11"),
        new("hmm_example-hmm_example"),
        new("hudson_lynx_hare-lotka_volterra"),
        new("kidiq-kidscore_interaction"),
        new("kidiq-kidscore_momhs"),
        new("kidiq-kidscore_momhsiq"),
        new("kidiq_with_mom_work-kidscore_interaction_c"),
        new("kidiq_with_mom_work-kidscore_interaction_c2"),
        new("kidiq_with_mom_work-kidscore_interaction_z"),
        new("kidiq_with_mom_work-kidscore_mom_work"),
        new("kilpisjarvi_mod-kilpisjarvi", MaxDepth: 15),
        new("mesquite-logmesquite"),
        new("mesquite-logmesquite_logva"),
        new("mesquite-logmesquite_logvas"),
        new("mesquite-logmesquite_logvash"),
        new("mesquite-logmesquite_logvolume"),
        new("mesquite-mesquite"),
        new("nes2000-nes"),
        new("wells_data-wells_dist"),
    ];
}

/// <param name="Name">The name in posteriordb.</param>
/// <param name="MaxDepth">
/// The depth limit. No trajectory may reach it. In the trial, two regressions reached the sampler's default of 10.
/// </param>
internal sealed record StanPosterior(string Name, int MaxDepth = 12);

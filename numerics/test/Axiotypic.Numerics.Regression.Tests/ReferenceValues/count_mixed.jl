# Pipe the independent Poisson fits to count_mixed.R. Both scripts read the published tables in real_data.json.
using JSON, MixedModels, TOML

manifest = TOML.parsefile(joinpath(@__DIR__, "Manifest.toml"))
@assert VERSION == VersionNumber(manifest["julia_version"])
for package in (MixedModels, JSON)
    entry = only(manifest["deps"][string(nameof(package))])
    @assert pkgversion(package) == VersionNumber(entry["version"])
end

function reference(formula, data; offset=Float64[])
    model = GeneralizedLinearMixedModel(formula, data, Poisson(); offset)
    # Tighten the stopping rules for both the conditional modes and the outer likelihood search.
    model.optsum.pirls_ftol_rel = 0.0
    model.optsum.pirls_ftol_abs = 1e-12
    model.optsum.ftol_rel = 0.0
    model.optsum.xtol_abs = fill(1e-9, length(model.β) + length(model.θ))
    model.optsum.ftol_abs = 1e-11
    fit!(model; fast=false, nAGQ=1, progress=false)
    @assert model.optsum.returnvalue in (:FTOL_REACHED, :XTOL_REACHED, :SUCCESS)

    # R and Julia can sort the keys differently. Report modes in order of first appearance.
    modes = Dict(row.group => row[2] for row in raneftables(model).group)
    return (; coefficients=fixef(model), variance=only(model.θ)^2,
            modes=[modes[key] for key in unique(data.group)], logLikelihood=loglikelihood(model))
end

cases = JSON.parsefile("real_data.json").cases
table(name) = only(c.data for c in cases if c.name == name)

h = table("smallpoxHampstead")
hampstead = (; deaths=Int.(h.deaths), vaccinated=Int.(h.vaccinated .== "yes"),
             group=string.(h.sex, " ", h.age))
a = table("alphaParticles")
# Each cell counts intervals. Restore one count of particles per interval.
rows = [i for i in eachindex(a.intervals) for _ in 1:a.intervals[i]]
alpha = (; particles=Int.(a.particles[rows]), group=String.(a.experiment[rows]))

println(JSON.json((;
    julia=string(VERSION), MixedModels=string(pkgversion(MixedModels)),
    smallpoxHampstead=reference(@formula(deaths ~ 1 + vaccinated + (1 | group)), hampstead;
                               offset=log.(Float64.(h.cases))),
    alphaParticles=reference(@formula(particles ~ 1 + (1 | group)), alpha)
)))

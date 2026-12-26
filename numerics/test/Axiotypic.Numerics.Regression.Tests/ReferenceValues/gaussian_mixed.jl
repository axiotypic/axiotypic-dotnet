# Use the locked Julia project in this directory. See README.md for the order of the two scripts.
using JSON, MixedModels, TOML

isempty(ARGS) || ARGS == ["--check"] || error("The only option is --check.")
manifest = TOML.parsefile("Manifest.toml")
versions = (; Julia=string(VERSION), MixedModels=string(pkgversion(MixedModels)), JSON=string(pkgversion(JSON)))
versions.Julia == manifest["julia_version"] || error("Use Julia $(manifest["julia_version"]).")
for package in ("MixedModels", "JSON")
    locked = only(manifest["deps"][package])["version"]
    versions[Symbol(package)] == locked || error("Use $package $locked.")
end

function reference(case)
    data = case.data
    y = Float64.(data.value)
    if case.name == "calibration"
        year = string.(data.year)
        half = string.(data.year, "/", data.half)
        model = LinearMixedModel(@formula(y ~ 1 + (1 | year) + (1 | half)), (; y, year, half))
    elseif case.name == "probes"
        run = Float64.(data.run)
        wafer, probe = string.(data.wafer), string.(data.probe)
        model = LinearMixedModel(@formula(y ~ 1 + run + (1 | wafer) + (1 | probe)), (; y, run, wafer, probe))
    elseif case.name == "instruments"
        instrument = string.(data.instrument)
        model = LinearMixedModel(@formula(y ~ 1 + (1 | instrument)), (; y, instrument))
    else
        error("Unexpected case: $(case.name)")
    end

    boundary = case.name == "instruments"
    # Use the analytic gradient. Near the maximum the likelihood can stop changing before the variances do.
    model.optsum.ftol_rel = model.optsum.ftol_abs = 0
    fit!(model; REML=!boundary, progress=false, optimizer=:LD_LBFGS)
    model.optsum.returnvalue in (:SUCCESS, :XTOL_REACHED) || error("$(case.name): $(model.optsum.returnvalue)")
    issingular(model) == boundary || error("$(case.name): unexpected singularity result")
    # MixedModels orders the groups by size. Read them by name. The objective is -2 times the log likelihood
    # for the chosen method. loglikelihood(model) would reject a REML fit.
    (; name=case.name, coefficients=coef(model), standardErrors=stderror(model),
       groupVariances=[only(model.σs[Symbol(group)])^2 for group in case.groups],
       dispersion=varest(model), logLikelihood=-objective(model)/2, firstFittedValue=first(fitted(model)))
end

function tolerance(name, field)
    name == "instruments" && return 1e-12
    field == :logLikelihood && return 1e-10
    name == "probes" && field in (:standardErrors, :groupVariances) && return 2e-5
    return 1e-7
end

function compare(expected, actual)
    for (case, result) in zip(expected, actual)
        for field in keys(result)
            field == :name && continue
            a, b = case[field], result[field]
            size(a) == size(b) && all(abs.(a .- b) .<= tolerance(case.name, field) .* abs.(a)) ||
                error("$(case.name).$field: expected $a, got $b")
        end
    end
end

cases = JSON.parsefile("gaussian_mixed.json").cases
results = reference.(cases)
compare(cases, results)

file = "gaussian_mixed_julia.json"
if isempty(ARGS)
    write(file, JSON.json((; versions, cases=results); pretty=2) * "\n")
else
    saved = JSON.parsefile(file)
    saved.versions == JSON.parse(JSON.json(versions)) || error("Package versions differ.")
    [case.name for case in saved.cases] == [case.name for case in cases] || error("Case names differ.")
    compare(saved.cases, results)
    println("$file matches.")
end

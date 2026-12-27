# Fit the Bernoulli rows independently of R. Run from ReferenceValues with --project=Binary.
using Distributions
using JSON, MixedModels, TOML

manifest = TOML.parsefile(joinpath(@__DIR__, "Manifest.toml"))
string(VERSION) == manifest["julia_version"] || error("Use Julia $(manifest["julia_version"])")
for package in (MixedModels, Distributions, JSON)
    version = only(manifest["deps"][string(package)])["version"]
    string(pkgversion(package)) == version || error("Use $package $version")
end

function rows(data)
    subject = String[]
    x = Float64[]
    y = Int[]
    for (a, b, counts) in ((0, 0, data.failures0), (0, 1, data.successes0),
                           (1, 0, data.failures1), (1, 1, data.successes1))
        for (i, count) in enumerate(counts), _ in 1:count
            push!(subject, string(i))
            push!(x, a)
            push!(y, b)
        end
    end
    return (; subject, x, y)
end

function fit_case(entry)
    model = GeneralizedLinearMixedModel(@formula(y ~ 1 + x + (1 | subject)), rows(entry.data), Bernoulli())
    opt = model.optsum
    opt.ftol_rel = 0
    opt.ftol_abs = 1e-11
    opt.pirls_ftol_rel = 1e-15
    opt.pirls_ftol_abs = 1e-13
    opt.pirls_maxiter = 50
    fit!(model; optimizer=:LN_BOBYQA, fast=false, nAGQ=1, progress=false)
    opt.returnvalue in (:FTOL_REACHED, :XTOL_REACHED, :SUCCESS) || error(opt.returnvalue)
    intercept, slope = fixef(model)
    result = (; name=entry.name, intercept, slope, variance=only(model.θ)^2, firstMode=only(ranef(model))[1],
                logLikelihood=loglikelihood(model))
    compare(result, entry.glmmTMB)
    if entry.name == "factory"
        # Evaluate the integral at R's estimates, after the independent fit. For Bernoulli data the saturated
        # log likelihood is zero, so minus half the deviance gives the log likelihood.
        r = entry.glmmTMB
        par = [r.intercept, r.slope, sqrt(r.variance)]
        integral(n) = -MixedModels.objective!(model, par; fast=false, nAGQ=n) / 2
        value = integral(41)
        abs(value - integral(21)) <= 1e-10 || error("Quadrature did not stabilize")
        abs(value - entry.integratedLogLikelihood) <= 1e-9 || error("The integral disagrees with R")
        return (; result..., integratedLogLikelihood=value)
    end
    return result
end

function compare(result, reference)
    for (field, value) in pairs(result)
        field == :name && continue
        expected = reference[string(field)]
        tolerance = field in (:logLikelihood, :integratedLogLikelihood) ? 1e-9 : 1e-6
        abs(value - expected) <= tolerance ||
            error("$(result.name).$field: MixedModels gives $value, expected $expected within $tolerance")
    end
end

isempty(ARGS) || ARGS == ["--check"] || error("The only option is --check")
references = JSON.parsefile("binary_mixed.json").cases
cases = map(fit_case, references)
versions = (; Julia=string(VERSION), MixedModels=string(pkgversion(MixedModels)))
file = "binary_mixed_julia.json"
if isempty(ARGS)
    write(file, JSON.json((; versions, cases); pretty=2), "\n")
else
    saved = JSON.parsefile(file)
    saved.versions == JSON.parse(JSON.json(versions)) || error("Versions differ")
    length(cases) == length(saved.cases) || error("Number of cases differs")
    for (result, expected) in zip(cases, saved.cases)
        result.name == expected.name || error("Expected $(expected.name), found $(result.name)")
        Set(keys(result)) == Set(propertynames(expected)) || error("Fields differ for $(result.name)")
        compare(result, expected)
    end
    println("$file matches.")
end

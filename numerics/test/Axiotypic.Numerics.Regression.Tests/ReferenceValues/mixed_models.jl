# Repeat the small-sample tests in mixed_models.R with MixedModelsSmallSample.jl. Use the locked Julia project in this
# directory. See README.md for the order of the scripts.
using JSON, LinearAlgebra, MixedModels, MixedModelsSmallSample, TOML
using MixedModelsSmallSample: compute_dof

isempty(ARGS) || ARGS == ["--check"] || error("The only option is --check.")
manifest = TOML.parsefile("Manifest.toml")
packages = (; MixedModelsSmallSample, MixedModels, JSON)
versions = (; Julia=string(VERSION), map(package -> string(pkgversion(package)), packages)...)
versions.Julia == manifest["julia_version"] || error("Use Julia $(manifest["julia_version"]).")
for package in keys(packages)
    locked = only(manifest["deps"][string(package)])["version"]
    versions[package] == locked || error("Use $package $locked.")
end

# The synthetic data have the formulas of mixed_models.R. MixedModels.jl has no offset term, so the response here is the
# one there minus the offset. For Gaussian data that gives the same estimates.
i = 1:96
g = repeat(1:16; inner=6)
x = repeat([-2.0, -1, 0, 0, 1, 2], 16)
effect = @. 0.9sin(1.7g) + x * (0.2sin(1.7g) + 0.35cos(0.9g))
noise = @. 0.4sin(2.3i) + 0.2cos(0.7i)
y = @. 3 + 0.4x + effect + noise
school = string.(g)
keep = @. i % 7 != 0 && (x != 2 || g % 3 != 0)
unbalanced = (; y=y[keep], x=x[keep], school=school[keep])
reader = @. (3g + i + i ÷ 4) % 5
z = @. sin(0.83i)
score = @. y + 0.6z + getindex(([-1, 0.5, -0.2, 1.3, -0.6],), reader + 1)
crossed = (; score, x, z, school, reader=string.(reader))

nist = Dict(case.name => case.data for case in JSON.parsefile("gaussian_mixed.json").cases)
mass, wafers = nist["calibration"], nist["probes"]
calibration = (; value=Float64.(mass.value), year=string.(mass.year), half=string.(mass.year, "/", mass.half))
probes = (; value=Float64.(wafers.value), run=Float64.(wafers.run), wafer=string.(wafers.wafer),
          probe=string.(wafers.probe))

function fitted_model(formula, data; REML=true)
    model = LinearMixedModel(formula, data)
    # Use the analytic gradient. Near the maximum the likelihood can stop changing before the variances do.
    model.optsum.ftol_rel = model.optsum.ftol_abs = 0
    fit!(model; REML, progress=false, optimizer=:LD_LBFGS)
    model.optsum.returnvalue in (:SUCCESS, :XTOL_REACHED) || error("$formula: $(model.optsum.returnvalue)")
    issingular(model) && error("$formula: a variance is zero")
    model
end

# pbkrtest and .NET take the uncertainty of the variances from the expected curvature of the likelihood for
# Kenward-Roger. lmerTest and .NET take it from the curvature at the data for Satterthwaite.
kenward_roger(model) = small_sample_adjust(model, KenwardRoger(; fim=ExpectedFIM()))
satterthwaite(model) = small_sample_adjust(model, Satterthwaite(; fim=ObservedFIM()))
covariance(adjusted) = collect(eachrow(adjusted.varcovar_adjusted))

function single_test(adjusted, weights, value)
    estimate = dot(weights, coef(adjusted.m))
    standardError = sqrt(dot(weights, adjusted.varcovar_adjusted, weights))
    degreesOfFreedom, _ = compute_dof(adjusted, weights)
    (; estimate, standardError, degreesOfFreedom, statistic=(estimate - value) / standardError)
end

# small_sample_ftest divides by the unadjusted covariance, and tests against zero only. Kenward and Roger (1997) divide
# by the adjusted one, as pbkrtest and .NET do. The adjusted covariance, degrees of freedom and scaling come from the
# package.
function joint_test(adjusted, restrictions, values)
    difference = restrictions * coef(adjusted.m) - values
    spread = Symmetric(restrictions * adjusted.varcovar_adjusted * restrictions')
    degreesOfFreedom, scaling = compute_dof(adjusted, collect(restrictions'))
    statistic = scaling * dot(difference, spread \ difference) / length(values)
    test = (; degreesOfFreedom, statistic)
    adjusted.adj isa KenwardRoger ? (; test..., scaling) : test
end

unit(size) = Matrix(1.0I, size, size)

function slope_case(name, adjusted)
    result = (; name, single=single_test(adjusted, [1, 0.7], 3), joint=joint_test(adjusted, unit(2), [3, 0.3]))
    adjusted.adj isa KenwardRoger ? (; result..., covariance=covariance(adjusted)) : result
end

function crossed_case(name, adjusted)
    truth = [3, 0.3, 0.6]
    pair = [1 0.5 0; 0 -1 1]
    result = (; name, partial=joint_test(adjusted, pair, pair * truth), full=joint_test(adjusted, unit(3), truth))
    adjusted.adj isa KenwardRoger ? (; result..., covariance=covariance(adjusted)) : result
end

function nist_case(name, model)
    size = length(coef(model))
    last = unit(size)[:, size]
    kr, sw = kenward_roger(model), satterthwaite(model)
    (; name, covariance=covariance(kr),
       kenwardRoger=single_test(kr, last, 0), kenwardRogerJoint=joint_test(kr, unit(size), zeros(size)),
       satterthwaite=single_test(sw, last, 0), satterthwaiteJoint=joint_test(sw, unit(size), zeros(size)))
end

correlated = fitted_model(@formula(y ~ 1 + x + (1 + x | school)), unbalanced)
uncorrelated = @formula(y ~ 1 + x + zerocorr(1 + x | school))
readers = fitted_model(@formula(score ~ 1 + x + z + (1 + x | school) + (1 | reader)), crossed)
results = [
    slope_case("satterthwaiteCorrelatedReml", satterthwaite(correlated)),
    slope_case("satterthwaiteUncorrelatedMl", satterthwaite(fitted_model(uncorrelated, unbalanced; REML=false))),
    slope_case("kenwardRogerCorrelated", kenward_roger(correlated)),
    slope_case("kenwardRogerUncorrelated", kenward_roger(fitted_model(uncorrelated, unbalanced))),
    crossed_case("kenwardRogerCrossed", kenward_roger(readers)),
    crossed_case("satterthwaiteCrossed", satterthwaite(readers)),
    nist_case("smallSampleCalibration", fitted_model(@formula(value ~ 1 + (1 | year) + (1 | half)), calibration)),
    nist_case("smallSampleProbes", fitted_model(@formula(value ~ 1 + run + (1 | wafer) + (1 | probe)), probes)),
]
results = JSON.parse(JSON.json(results))

# List each number in a result under its path.
numbers(value::Number, path) = [path => Float64(value)]
numbers(::AbstractString, path) = []
numbers(value::AbstractVector, path) = reduce(vcat, [numbers(value[k], "$path.$(k - 1)") for k in eachindex(value)])
numbers(value, path) = reduce(vcat, [numbers(value[key], "$path.$key") for key in keys(value)])

# Find the number at a path.
at(value, path) =
    foldl((item, key) -> item isa AbstractVector ? item[parse(Int, key) + 1] : item[key], path; init=value)

# Limits relative to the size of a value. README.md gives the differences behind them.
function limit(name, path)
    name == "smallSampleProbes" && path == ".satterthwaiteJoint.degreesOfFreedom" && return 1e-4
    name == "smallSampleProbes" && path == ".covariance.0.0" && return 5e-6
    return 2e-7
end

function compare(expected, actual, source)
    cases = Dict(case.name => case for case in expected)
    for result in actual, (path, value) in numbers(result, "")
        reference = at(cases[result.name], split(path, ".")[2:end])
        abs(value - reference) <= limit(result.name, path) * abs(reference) ||
            error("$(result.name)$path: $source has $reference, this run gives $value")
    end
end

compare(JSON.parsefile("mixed_models.json").cases, results, "mixed_models.json")

file = "mixed_models_julia.json"
if isempty(ARGS)
    write(file, JSON.json((; versions, cases=results); pretty=2) * "\n")
else
    saved = JSON.parsefile(file)
    saved.versions == JSON.parse(JSON.json(versions)) || error("Package versions differ.")
    [case.name for case in saved.cases] == [case.name for case in results] || error("Case names differ.")
    compare(saved.cases, results, file)
    println("$file matches.")
end

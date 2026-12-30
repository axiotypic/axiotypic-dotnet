# Write mixed_models.json from lme4, lmerTest and pbkrtest. README.md says how to run this. With --check, compare the
# file with new results instead, and write nothing.
# cspell:words condsd grpvar
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()
suppressPackageStartupMessages(library(lme4))

i <- 1:96
g <- rep(1:16, each = 6)
school <- factor(g)
x <- rep(c(-2, -1, 0, 0, 1, 2), 16)
shift <- 0.15 * cos(i * 1.1)
effect <- 0.9 * sin(g * 1.7) + x * (0.2 * sin(g * 1.7) + 0.35 * cos(g * 0.9))
noise <- 0.4 * sin(i * 2.3) + 0.2 * cos(i * 0.7)
eta <- 0.4 * x + effect + noise + shift
y <- 3 + eta
hits <- round(20 * plogis(eta - 0.3))
events <- round(exp(eta + 1.2))
keep <- i %% 7 != 0 & (x != 2 | g %% 3 != 0)

# bobyqa compares likelihoods, which rounding makes flat near the maximum. It stops within about 1e-7 of the best
# parameters, at a point that depends on the platform. One Newton step then finds where the slope is zero.
polished <- function(fn, par, lower, upper, control) {
  par <- minqa::bobyqa(par, fn, lower, upper, control)$par
  par <- par - solve(numDeriv::hessian(fn, par), numDeriv::grad(fn, par, method.args = list(d = 0.01)))
  stopifnot(par > lower)
  list(par = par, fval = fn(par), conv = 0, message = "")
}
linear <- lmerControl(optimizer = polished, optCtrl = list(rhoend = 1e-10))
counts <- glmerControl(optimizer = polished, tolPwrss = 1e-13, calc.derivs = FALSE, optCtrl = list(rhoend = 1e-10))

# The standard deviations of the effects of one level, given the responses. lme4 takes the estimates as known.
errors_of <- function(fit, group, level) {
  effects <- as.data.frame(ranef(fit, condVar = TRUE))
  effects$condsd[effects$grpvar == group & effects$grp == level]
}

fit_case <- function(name, fit) {
  list(
    name = name,
    logLikelihood = as.numeric(logLik(fit)),
    dispersion = sigma(fit)^2,
    coefficients = fixef(fit),
    covariance = as.matrix(vcov(fit, use.hessian = FALSE)),
    # The off-diagonal terms are zero for uncorrelated effects. lme4 then has one block for each effect.
    groupCovariance = as.matrix(Matrix::bdiag(VarCorr(fit))),
    firstGroupEffects = I(unlist(ranef(fit)$school[1, ])),
    firstGroupErrors = I(errors_of(fit, "school", 1)),
    firstFittedValue = fitted(fit)[1]
  )
}

# lme4 also has a covariance from the second derivatives of the deviance, for the group factors and the coefficients
# together. It takes them with one fixed step, so take them here with extrapolation instead. A factor at its limit of
# zero stays there.
count_case <- function(name, fit) {
  factors <- getME(fit, "theta")
  free <- factors > getME(fit, "lower")
  known <- seq_len(sum(free))
  par <- c(factors, fixef(fit))
  free <- c(free, rep(TRUE, length(fixef(fit))))
  deviance <- update(fit, devFunOnly = TRUE)
  hessian <- numDeriv::hessian(function(value) deviance(replace(par, free, value)), par[free])
  c(fit_case(name, fit), list(curvatureCovariance = 2 * solve(hessian)[-known, -known]))
}

fits <- list(
  fit_case("correlatedReml", lmer(y ~ x + offset(shift) + (1 + x | school), control = linear)),
  fit_case("uncorrelatedMl", lmer(y ~ x + offset(shift) + (1 + x || school), REML = FALSE, control = linear)),
  fit_case("correlatedMl", lmer(y ~ x + offset(shift) + (1 + x | school), REML = FALSE, control = linear)),
  count_case("binomial", glmer(cbind(hits, 20 - hits) ~ x + offset(shift) + (1 + x | school),
                               family = binomial(), nAGQ = 1, control = counts)),
  count_case("poisson", glmer(events ~ x + offset(shift) + (1 + x | school),
                              family = poisson(), nAGQ = 1, control = counts))
)

# Adaptive quadrature for one random effect. Few nodes give a result that depends on the method, so it tests the method.
# With 25 nodes the likelihood is accurate, and R's integrate finds the same value without lme4.
answer <- as.integer(1.5 * sin(i^2) < eta)
visits <- round(exp(0.8 * eta + 0.4 * sin(i^2)))

quadrature_case <- function(name, response, loading, family, nodes) {
  model <- if (all(loading == 1)) response ~ x + offset(shift) + (1 | school)
           else response ~ x + offset(shift) + (0 + x | school)
  fit <- glmer(model, family = family, nAGQ = nodes, control = counts)
  mean <- fixef(fit)[1] + fixef(fit)[2] * x + shift
  deviation <- sqrt(unlist(VarCorr(fit)))
  log_integral <- function(level) {
    rows <- school == level
    density <- function(u) {
      predictor <- mean[rows] + deviation * loading[rows] * u
      dnorm(u) * prod(if (family == "binomial") dbinom(response[rows], 1, plogis(predictor))
                      else dpois(response[rows], exp(predictor)))
    }
    log(integrate(Vectorize(density), -Inf, Inf, rel.tol = 1e-12, abs.tol = 0, subdivisions = 1000)$value)
  }
  c(count_case(name, fit), integratedLogLikelihood = sum(vapply(levels(school), log_integral, 0)))
}

fits <- c(fits, list(
  quadrature_case("binary5Nodes", answer, rep(1, 96), "binomial", 5),
  quadrature_case("binary25Nodes", answer, rep(1, 96), "binomial", 25),
  quadrature_case("poisson3Nodes", visits, x, "poisson", 3),
  quadrature_case("poisson25Nodes", visits, x, "poisson", 25)
))

# Small-sample tests. Those of lmerTest use a numerical Hessian in unprofiled coordinates.
suppressPackageStartupMessages(library(lmerTest))
library(pbkrtest)

# Test one combination of the coefficients. The default is that the intercept plus 0.7 slopes is 3.
single_test <- function(fit, ddf, weights = c(1, 0.7), value = 3) {
  test <- contest1D(fit, weights, rhs = value, ddf = ddf, confint = TRUE)
  list(estimate = test[["Estimate"]], standardError = test[["Std. Error"]], degreesOfFreedom = test[["df"]],
       statistic = test[["t value"]], pValue = test[["Pr(>|t|)"]], lower = test[["lower"]], upper = test[["upper"]])
}

satterthwaite_joint <- function(fit, restrictions, values) {
  test <- contestMD(fit, restrictions, rhs = values)
  list(degreesOfFreedom = test[["DenDF"]], statistic = test[["F value"]], pValue = test[["Pr(>F)"]])
}

satterthwaite_case <- function(name, fit) {
  list(
    name = name,
    single = single_test(fit, "Satterthwaite"),
    # Test that the intercept is 3 and the slope is 0.3.
    joint = satterthwaite_joint(fit, diag(2), c(3, 0.3)),
    slopeDegreesOfFreedom = coef(summary(fit))["x", "df"]
  )
}

kenward_roger_joint <- function(fit, restrictions, values) {
  test <- KRmodcomp(fit, restrictions, betaH = values)$stats
  list(degreesOfFreedom = test$ddf, scaling = test$F.scaling, statistic = test$Fstat, pValue = test$p.value)
}

kenward_roger_case <- function(name, fit) {
  list(
    name = name,
    covariance = as.matrix(vcovAdj(fit)),
    single = single_test(fit, "Kenward-Roger"),
    joint = kenward_roger_joint(fit, diag(2), c(3, 0.3))
  )
}

unbalanced <- lmer(y ~ x + offset(shift) + (1 + x | school), subset = keep, control = linear)
unbalanced_uncorrelated <- lmer(y ~ x + offset(shift) + (1 + x || school), subset = keep, control = linear)
unbalanced_ml <- lmer(y ~ x + offset(shift) + (1 + x || school), subset = keep, REML = FALSE, control = linear)

# A partial and a full joint test in a model with crossed grouping factors.
reader <- factor((3 * g + i + i %/% 4) %% 5)
z <- sin(i * 0.83)
score <- y + 0.6 * z + c(-1, 0.5, -0.2, 1.3, -0.6)[reader]
crossed <- lmer(score ~ x + z + offset(shift) + (1 + x | school) + (1 | reader), control = linear)
pair <- rbind(c(1, 0.5, 0), c(0, -1, 1))
truth <- c(3, 0.3, 0.6)
crossed_case <- function(name, fit) {
  list(
    name = name,
    covariance = as.matrix(vcovAdj(fit)),
    partial = kenward_roger_joint(fit, pair, truth),
    full = kenward_roger_joint(fit, diag(3), truth),
    firstGroupErrors = c(errors_of(fit, "school", 1), errors_of(fit, "reader", 0))
  )
}
# KRmodcomp takes a value for each coefficient, and contestMD one for each restriction.
crossed_satterthwaite <- list(
  name = "satterthwaiteCrossed",
  partial = satterthwaite_joint(crossed, pair, as.vector(pair %*% truth)),
  full = satterthwaite_joint(crossed, diag(3), truth)
)

# Two sets of NIST measurements. Test the last coefficient against zero, and all of them together.
nist_case <- function(name, dataset, model) {
  case <- Find(function(case) case$name == dataset, nist)
  fit <- lmer(model, data = as.data.frame(lapply(case$data, unlist)), control = linear)
  size <- length(fixef(fit))
  last <- as.numeric(seq_len(size) == size)
  list(
    name = name,
    covariance = as.matrix(vcovAdj(fit)),
    kenwardRoger = single_test(fit, "Kenward-Roger", last, 0),
    kenwardRogerJoint = kenward_roger_joint(fit, diag(size), rep(0, size)),
    satterthwaite = single_test(fit, "Satterthwaite", last, 0),
    satterthwaiteJoint = satterthwaite_joint(fit, diag(size), rep(0, size))
  )
}
nist <- jsonlite::read_json("gaussian_mixed.json")$cases

# Fits with a variance of zero or a correlation of one. The search keeps such a parameter at its limit, and a Newton
# step finds where the slope is zero for the others. The likelihood must fall as a parameter leaves its limit.
bounded <- function(fn, par, lower, upper, control) {
  par <- minqa::bobyqa(par, fn, lower, upper, control)$par
  free <- par > lower + 1e-4
  par[!free] <- lower[!free]
  at <- function(value) fn(replace(par, free, value))
  if (any(free)) {
    step <- solve(numDeriv::hessian(at, par[free]), numDeriv::grad(at, par[free], method.args = list(d = 0.01)))
    par[free] <- par[free] - step
  }
  inside <- vapply(which(!free), function(k) fn(replace(par, k, 1e-3)), 0)
  stopifnot(!all(free), inside > fn(par))
  list(par = par, fval = fn(par), conv = 0, message = "")
}
limit <- lmerControl(optimizer = bounded, optCtrl = list(rhoend = 1e-10), check.conv.singular = "ignore")

flat <- 3 + 0.4 * x + noise + shift
shifted <- flat + 0.5 * sin(g * 1.7)
tied <- flat + 0.5 * sin(g * 1.7) * (1 + 0.6 * x)
no_variance <- lmer(flat ~ x + offset(shift) + (1 | school), subset = keep, control = limit)
correlation_one <- lmer(tied ~ x + offset(shift) + (1 + x | school), subset = keep, control = limit)
no_slope_variance <- lmer(shifted ~ x + offset(shift) + (1 + x || school), subset = keep, control = limit)
tied_score <- tied + 0.6 * z
crossed_limit <- lmer(tied_score ~ x + z + offset(shift) + (1 + x | school) + (1 | reader), control = limit)

count_limit <- glmerControl(optimizer = bounded, tolPwrss = 1e-13, calc.derivs = FALSE, optCtrl = list(rhoend = 1e-10),
                            check.conv.singular = "ignore")
tied_hits <- round(20 * plogis(tied - 3.3))
tied_binomial <- glmer(cbind(tied_hits, 20 - tied_hits) ~ x + offset(shift) + (1 + x | school),
                       family = binomial(), nAGQ = 1, control = count_limit)
shifted_poisson <- glmer(round(exp(shifted - 1.8)) ~ x + offset(shift) + (1 + x || school),
                         family = poisson(), nAGQ = 1, control = count_limit)
limits <- list(
  count_case("binomialCorrelationOne", tied_binomial),
  count_case("poissonNoSlopeVariance", shifted_poisson)
)

inference <- list(
  satterthwaite_case("satterthwaiteCorrelatedReml", unbalanced),
  satterthwaite_case("satterthwaiteUncorrelatedMl", unbalanced_ml),
  kenward_roger_case("kenwardRogerCorrelated", unbalanced),
  kenward_roger_case("kenwardRogerUncorrelated", unbalanced_uncorrelated),
  crossed_case("kenwardRogerCrossed", crossed),
  crossed_satterthwaite,
  nist_case("smallSampleCalibration", "calibration", value ~ 1 + (1 | year / half)),
  nist_case("smallSampleProbes", "probes", value ~ run + (1 | wafer) + (1 | probe)),
  kenward_roger_case("kenwardRogerNoVariance", no_variance),
  kenward_roger_case("kenwardRogerCorrelationOne", correlation_one),
  kenward_roger_case("kenwardRogerNoSlopeVariance", no_slope_variance),
  crossed_case("kenwardRogerCrossedLimit", crossed_limit)
)

# Rounding moves the Satterthwaite degrees of freedom most, and then the covariances from second derivatives. Every
# tolerance in the .NET tests is at least ten times larger.
save_or_check("mixed_models.json", c(fits, limits, inference), packages = c("lme4", "lmerTest", "pbkrtest"),
              tolerance = function(path) {
                freedom <- grepl("^cases[.]satterthwaite.*degreesOfFreedom$", path, ignore.case = TRUE)
                if (freedom) 5e-7 else if (grepl("curvatureCovariance", path)) 1e-8 else 5e-10
              })

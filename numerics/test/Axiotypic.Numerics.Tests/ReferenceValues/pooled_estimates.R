# Write pooled_estimates.json from metafor. README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing.
source("reference_file.R")
use_locked_packages()

pooled_case <- function(name, estimates, standard_errors, level = 0.95) {
  fit <- metafor::rma(yi = estimates, sei = standard_errors, method = "DL", level = level)
  hartung_knapp <- update(fit, test = "knha")
  # metafor gives this as a percentage.
  list(name = name, estimates = I(estimates), standardErrors = I(standard_errors), level = level,
       estimate = as.vector(fit$beta), standardError = fit$se, lower = fit$ci.lb, upper = fit$ci.ub, q = fit$QE,
       iSquared = fit$I2 / 100, betweenStudyStandardDeviation = sqrt(fit$tau2),
       hartungKnappStandardError = hartung_knapp$se, hartungKnappLower = hartung_knapp$ci.lb,
       hartungKnappUpper = hartung_knapp$ci.ub)
}

# The correlations of inoculation against typhoid fever with escaping the disease and with surviving it, from Pearson
# (1904), https://doi.org/10.1136/bmj.2.2288.1243. README.md gives the source. A probable error is the distance from
# the estimate that half of the normal distribution lies within.
probable_errors <- 1 / qnorm(0.75)
escape <- c(0.373, 0.445, 0.191, 0.021, 0.100)
escape_errors <- c(0.021, 0.017, 0.026, 0.033, 0.013)
survival <- c(0.307, -0.010, 0.300, 0.119, 0.194, 0.248)
survival_errors <- c(0.128, 0.081, 0.093, 0.022, 0.022, 0.050)
# The means that Pearson prints.
stopifnot(round(mean(escape), 3) == 0.226, round(mean(survival), 3) == 0.193)

cases <- list(
  pooled_case("escape", escape, escape_errors * probable_errors),
  pooled_case("survival", survival, survival_errors * probable_errors, level = 0.9),
  # The studies differ less than chance alone would explain.
  pooled_case("alike", c(1.1, 0.9, 1, 1.2), c(0.5, 0.4, 0.25, 1)),
  pooled_case("twoStudies", c(-3, 5), c(1, 2)))

# Rounding differs between processors. Every tolerance in the .NET tests is at least ten times larger.
save_or_check("pooled_estimates.json", cases, packages = "metafor",
              tolerance = function(path) if (endsWith(path, ".q")) 1e-10 else 1e-12)

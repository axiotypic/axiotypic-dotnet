# Fit the NIST measurements with nlme and lme4. gaussian_mixed.jl fits the same rows with MixedModels.jl.
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# The checksum identifies the version of each file, including its header and line endings.
measurements <- function(path, sha256, skip) {
  url <- paste0("https://www.itl.nist.gov/div898/", path)
  file <- tempfile()
  on.exit(unlink(file))
  download.file(url, file, mode = "wb", quiet = TRUE)
  if (tools::sha256sum(file) != sha256) {
    stop("Unexpected checksum for ", url)
  }
  list(
    source = list(url = url, sha256 = sha256, retrieved = "2026-12-26",
                  license = "NIST. No separate license stated in the data file."),
    rows = read.table(file, skip = skip)
  )
}

reference <- function(name, source, data, fit, groups) {
  if (inherits(fit, "lme")) {
    # VarCorr.lme prints rounded values. The fitted matrices are relative to the residual variance.
    variances <- nlme::pdMatrix(fit$modelStruct$reStruct)
    variances <- vapply(variances, as.numeric, 0) * sigma(fit)^2
    coefficients <- nlme::fixef(fit)
  } else {
    variances <- vapply(lme4::VarCorr(fit), as.numeric, 0)
    coefficients <- lme4::fixef(fit)
  }
  list(
    name = name,
    engine = if (inherits(fit, "lme")) "nlme" else "lme4",
    method = if (inherits(fit, "lme")) fit$method else if (lme4::isREML(fit)) "REML" else "ML",
    source = source,
    data = data,
    groups = I(groups),
    coefficients = I(unname(coefficients)),
    standardErrors = I(sqrt(diag(as.matrix(vcov(fit))))),
    groupVariances = I(variances[groups]),
    dispersion = sigma(fit)^2,
    logLikelihood = as.numeric(logLik(fit)),
    firstFittedValue = fitted(fit)[1]
  )
}

mass <- measurements("handbook/datasets/MASS.DAT",
                     "a6af3a1bcc44ef189dcd184ccef3d36c2d0bdfc5b5a44e6d02ce31f27e0260d5", 25)
date <- mass$rows$V1
# Work in deviations from a nearby constant so sums of squares do not lose digits.
calibration <- list(year = floor(date), half = floor(2 * date) %% 2, value = round(mass$rows$V3 + 19.5, 5))
nested <- nlme::lme(value ~ 1, random = ~ 1 | year/half, data = as.data.frame(calibration),
                    control = nlme::lmeControl(msTol = 1e-12, tolerance = 1e-10, rel.tol = 1e-13))

gauge <- measurements("handbook/datasets/MPC61.DAT",
                      "2ab7c750254435982b166a7005c767d1c509ae7e220221302e3b82f5c0d40bb9", 50)
probes <- with(gauge$rows, list(run = V1 - 1, wafer = V2, probe = V3, value = round(V8 - 100, 4)))
# After the search, lme4 can estimate second derivatives, only to warn if they look wrong. Here the likelihood is so
# flat that the estimate for wafers is mostly rounding error. The analysis of variance below checks the fit instead.
crossed <- lme4::lmer(value ~ run + (1 | wafer) + (1 | probe), data = as.data.frame(probes),
                      control = lme4::lmerControl(calc.derivs = FALSE))

# Each wafer meets each probe six times per run. Balance gives a check on the optimizer: remove the three main
# effects, then subtract the residual mean square from each group mean square and divide by 60 rows per group.
with(probes, {
  stopifnot(table(run, wafer, probe) == 6)
  residual <- value - ave(value, wafer) - ave(value, probe) - ave(value, run) + 2 * mean(value)
  noise <- sum(residual^2) / (length(value) - 10)
  expected <- c(wafer = var(tapply(value, wafer, mean)), probe = var(tapply(value, probe, mean))) - noise / 60
  actual <- vapply(lme4::VarCorr(crossed), as.numeric, 0)
  stopifnot(abs(actual[names(expected)] / expected - 1) < 2e-5, abs(sigma(crossed)^2 / noise - 1) < 1e-7)
})

resistance <- measurements("strd/anova/SiRstv.dat",
                           "5a4f02d7f256e18c30dcad1b81e0260bb810b5ac113f6107e06dee168d07663e", 60)
instruments <- with(resistance$rows, list(instrument = V1, value = round(V2 - 196, 4)))
boundary <- lme4::lmer(value ~ 1 + (1 | instrument), data = as.data.frame(instruments), REML = FALSE)
stopifnot(!lme4::isSingular(crossed), lme4::VarCorr(boundary)$instrument[1, 1] == 0)

cases <- list(
  reference("calibration", mass$source, calibration, nested, c("year", "half")),
  reference("probes", gauge$source, probes, crossed, c("wafer", "probe")),
  reference("instruments", resistance$source, instruments, boundary, "instrument")
)

# Compare fitted results relative to their size. Everything else, including the data and the zero variance, is exact.
names(cases) <- vapply(cases, function(case) case$name, "")
allowed <- function(path) {
  parts <- strsplit(path, ".", fixed = TRUE)[[1]]
  name <- parts[2]
  field <- parts[3]
  if (!field %in% c("coefficients", "standardErrors", "groupVariances", "dispersion", "logLikelihood", "firstFittedValue")) {
    return(0)
  }
  value <- cases[[name]][[field]]
  if (length(parts) == 4) {
    value <- value[as.integer(parts[4]) + 1]
  }
  relative <- if (name == "instruments") {
    1e-12
  } else if (field == "logLikelihood") {
    1e-10
  } else if (name == "probes" && field %in% c("standardErrors", "groupVariances")) {
    2e-5
  } else {
    1e-7
  }
  relative * abs(value)
}

save_or_check("gaussian_mixed.json", unname(cases), packages = c("nlme", "lme4"), tolerance = allowed)

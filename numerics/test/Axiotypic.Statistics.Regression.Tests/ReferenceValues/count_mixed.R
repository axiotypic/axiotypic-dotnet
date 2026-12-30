# Read the output of count_mixed.jl on standard input. Only write the two fits if both engines agree.
# cspell:words codetools glmm RTMB
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()
# Loading glmmTMB also loads codetools. Name it here so renv sees the dependency.
invisible(loadNamespace("codetools"))
suppressPackageStartupMessages(library(glmmTMB))

julia <- jsonlite::parse_json(readLines("stdin"))
stopifnot(is.character(julia$julia), is.character(julia$MixedModels))
cases <- jsonlite::fromJSON("real_data.json", simplifyDataFrame = FALSE)$cases
table_for <- function(name) {
  entry <- Filter(function(item) item$name == name, cases)
  stopifnot(length(entry) == 1)
  as.data.frame(entry[[1]]$data)
}

h <- table_for("smallpoxHampstead")
h$group <- paste(h$sex, h$age)
h$vaccinated <- as.integer(h$vaccinated == "yes")
a <- table_for("alphaParticles")
alpha <- data.frame(particles = rep(a$particles, a$intervals), group = rep(a$experiment, a$intervals))

# Absolute differences for both the comparison between engines and a repeat run. See README.md.
tolerance <- function(path) {
  if (endsWith(path, "logLikelihood")) return(1e-9)
  if (grepl("variance", path)) return(2e-8)
  if (grepl("coefficients|modes", path)) return(1e-6)
  0
}

reference <- function(name, data, formula) {
  fit <- glmmTMB(formula, data = data, family = poisson())
  stopifnot(fit$fit$convergence == 0, fit$sdr$pdHess)
  groups <- unique(data$group)
  r <- list(
    coefficients = I(fixef(fit)$cond),
    variance = VarCorr(fit)$cond$group[1, 1],
    modes = ranef(fit)$cond$group[groups, 1],
    logLikelihood = as.numeric(logLik(fit))
  )
  other <- julia[[name]]
  found <- differences(jsonlite::parse_json(json_text(r)), other, tolerance)
  if (length(found) > 0) {
    stop(name, ": glmmTMB and MixedModels.jl disagree.\n", paste(found, collapse = "\n"))
  }
  # The covariance comes from the second derivatives of the log likelihood. MixedModels.jl takes the variance as known.
  r$covariance <- unname(vcov(fit)$cond)
  list(name = name, groups = groups, glmmTMB = r,
       mixedModels = c(list(julia = julia$julia, version = julia$MixedModels), other))
}

fits <- list(
  reference("smallpoxHampstead", h, deaths ~ vaccinated + offset(log(cases)) + (1 | group)),
  reference("alphaParticles", alpha, particles ~ 1 + (1 | group))
)
save_or_check("count_mixed.json", fits, c("glmmTMB", "TMB", "RTMB", "Matrix"), tolerance)

# Rebuild the two Bernoulli datasets and their glmmTMB fits. See README.md for the sources and the Julia check.
# cspell:words glmm Granwald Máté Lengyel Guitart Masip Behavioural Behaviour Sangramjit Maity
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()
suppressPackageStartupMessages(library(glmmTMB))

factory <- list(
  citation = paste("Tobias Granwald, Peter Dayan, Máté Lengyel and Marc Guitart Masip (2025). Behavioural data,",
                   "A Task-Invariant Prior Explains Trial-by-Trial Active Avoidance Behaviour Across Gain and Loss Tasks."),
  doi = "10.5281/zenodo.13745011", version = "1", file = "extractedData.csv",
  sha256 = "cba99998ddc3691748ba5393f1f90cb13ca87e8336fd9621a9a909165c872cfc",
  retrieved = "2026-12-26", license = "https://creativecommons.org/licenses/by/4.0/",
  changes = "First four factory trials. Count active and passive choices by participant and whether loss exceeds cost."
)
faces <- list(
  citation = paste("Sangramjit Maity (2026). Decomposing Pupil Dynamics to Reveal Attention-Dependent Processing",
                   "of Emotional Faces."),
  doi = "10.5281/zenodo.20373275", version = "1.0", file = "Master_Accuracy_Trials.csv",
  sha256 = "0cbc1a65fce98e4c4db59affa6cb93b0d20e0878be7b5a53c19feb6d287e60f3",
  retrieved = "2026-12-26", license = "https://creativecommons.org/licenses/by/4.0/",
  changes = "Count correct and incorrect responses by participant and condition (control or main), across emotions."
)

read_deposit <- function(source) {
  path <- file.path(Sys.getenv("BINARY_DATA"), source$file)
  if (!file.exists(path) || tools::sha256sum(path) != source$sha256) {
    stop("Set BINARY_DATA to the directory with the original ", source$file, " from ", source$doi, ".")
  }
  read.csv(path)
}

# A likelihood comparison loses precision near the maximum. Take one Newton step using the gradient from glmmTMB.
polished <- function(par, fn, gr, control, ...) {
  fit <- nlminb(par, fn, gr, control = list(rel.tol = 1e-10))
  stopifnot(fit$convergence == 0)
  fit$par <- fit$par - solve(numDeriv::jacobian(gr, fit$par), gr(fit$par))
  fit$objective <- fn(fit$par)
  fit
}

# Hold the estimates fixed. Each participant shares one normal intercept across all four trials.
integrated_log_likelihood <- function(rows, fit) {
  contributions <- vapply(split(rows, rows$subject), function(group) {
    eta <- fit$intercept + fit$slope * group$x
    likelihood <- function(z) {
      value <- dnorm(z)
      for (i in seq_along(eta)) {
        value <- value * plogis(eta[i] + sqrt(fit$variance) * z, lower.tail = group$y[i] == 1)
      }
      value
    }
    result <- integrate(likelihood, -Inf, Inf, rel.tol = 1e-13, abs.tol = 0)
    stopifnot(result$value > 0, result$abs.error <= 1e-13 * result$value)
    log(result$value)
  }, 0)
  sum(contributions)
}

reference <- function(name, source, id, x, y) {
  # Keep participants in order of first appearance. Only the four counts per participant go into the file.
  rows <- data.frame(subject = factor(match(id, unique(id))), x = as.integer(x), y = as.integer(y))
  stopifnot(!anyNA(rows), rows$x %in% 0:1, rows$y %in% 0:1)
  counts <- with(rows, table(subject, x, y))
  data <- list(failures0 = counts[, "0", "0"], successes0 = counts[, "0", "1"],
               failures1 = counts[, "1", "0"], successes1 = counts[, "1", "1"])
  model <- glmmTMB(y ~ x + (1 | subject), data = rows, family = binomial(),
                   control = glmmTMBControl(optimizer = polished))
  stopifnot(model$sdr$pdHess, max(abs(model$sdr$gradient.fixed)) < 1e-7)
  coefficients <- fixef(model)$cond
  fit <- list(intercept = coefficients[1], slope = coefficients[2], variance = VarCorr(model)$cond$subject[1, 1],
              firstMode = ranef(model)$cond$subject[1, 1], logLikelihood = as.numeric(logLik(model)),
              # This comes from the second derivatives of the log likelihood.
              covariance = unname(vcov(model)$cond))
  entry <- list(name = name, source = source, data = data, glmmTMB = fit)
  if (name == "factory") {
    entry$integratedLogLikelihood <- integrated_log_likelihood(rows, fit)
    entry$laplaceError <- fit$logLikelihood - entry$integratedLogLikelihood
  }
  entry
}

# A trial number can appear again after a missed response. Require one decision per participant and trial number.
choices <- subset(read_deposit(factory), task == "factory" & trial < 4 & act != "noResponse")
stopifnot(nrow(choices) == 279 * 4, choices$trial %in% 0:3, table(choices$subjID_anon, choices$trial) == 1)
accuracy <- read_deposit(faces)
trials <- with(accuracy, table(Participant, Experiment))
stopifnot(nrow(accuracy) == 35 * 390, trials[, "Control"] == 120, trials[, "Main"] == 270)
cases <- list(
  with(choices, reference("factory", factory, subjID_anon, offers > cost, act)),
  with(accuracy, reference("faces", faces, Participant, Experiment == "Main", Correct))
)
save_or_check("binary_mixed.json", cases, c("glmmTMB", "TMB", "numDeriv"), tolerance = function(path) {
  if (grepl("[.](logLikelihood|integratedLogLikelihood|laplaceError)$", path)) {
    return(1e-9)
  }
  if (grepl("[.]glmmTMB[.]", path)) 1e-8 else 0
})

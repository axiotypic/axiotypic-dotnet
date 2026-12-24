# Write real_data.json: six datasets from old publications, and R's glm fits to them. README.md gives the sources and
# says how to run this. With --check, compare the file with new results instead, and write nothing.
source("../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# The day the scans were read. Change it when you read them again.
retrieved <- "2026-12-24"

# The default epsilon of 1e-8 stops while the last digits still move.
precise <- glm.control(epsilon = 1e-13)

# Stop unless the transcribed values give a number that the publication prints.
expect_printed <- function(what, computed, printed) {
  if (!identical(as.numeric(computed), as.numeric(printed))) {
    stop(what, ": the values give ", toString(computed), ". The publication prints ", toString(printed), ".")
  }
}

# Printed rates are sometimes rounded and sometimes cut off, so allow less than one unit in the last printed digit.
expect_rate <- function(what, computed, printed, unit) {
  wrong <- abs(computed - printed) >= unit
  if (any(wrong)) {
    stop(what, ": the values give ", toString(signif(computed[wrong], 5)), ". The publication prints ",
         toString(printed[wrong]), ".")
  }
}

source_of <- function(citation, doi, record) {
  list(
    citation = citation,
    doi = doi,
    scan = paste0("https://zenodo.org/records/", record),
    retrieved = retrieved,
    license = "Published before 1929. Zenodo marks the scan CC0 1.0."
  )
}

# Fit the rows with glm. The file gets the table, which holds the same data in the form that the publication prints.
# The weights say how many equal observations a row stands for. If convert is a matrix, the file gets that matrix times
# the coefficients of glm.
reference <- function(name, source, table, formula, family, rows = table, weights = rep(1, nrow(rows)),
                      convert = NULL) {
  # glm looks for the weights where the formula was written, so give it a column.
  rows$count <- weights
  fit <- glm(formula, family = family, data = rows, weights = count, control = precise)
  # glm takes the standard errors from the weights before its last step, so fit again from the final coefficients.
  fit <- glm(formula, family = family, data = rows, weights = count, control = precise, start = coef(fit))
  if (!fit$converged || fit$boundary || fit$rank != length(coef(fit))) {
    stop("glm did not fit ", name, ".")
  }
  coefficients <- coef(fit)
  covariance <- vcov(fit)
  if (!is.null(convert)) {
    coefficients <- drop(convert %*% coefficients)
    covariance <- convert %*% covariance %*% t(convert)
  }
  list(
    name = name,
    source = source,
    data = as.list(table),
    formula = paste(deparse(formula, width.cutoff = 500), collapse = " "),
    terms = names(coefficients),
    coefficients = unname(coefficients),
    standardErrors = unname(sqrt(diag(covariance))),
    deviance = deviance(fit),
    logLikelihood = as.numeric(logLik(fit))
  )
}

# Grieve's cases of smallpox, as the review gives them on page 224. "Older" means over 20 years of age.
smallpox_hampstead <- function() {
  table <- data.frame(
    sex = rep(c("male", "female", "male", "female"), each = 2),
    age = rep(c("younger", "older"), each = 4),
    vaccinated = rep(c("yes", "no"), 4),
    cases = c(1210, 491, 1103, 410, 1506, 170, 1154, 177),
    deaths = c(87, 251, 79, 225, 248, 94, 153, 68)
  )
  # Pages 223 and 224 also give these totals.
  expect_printed("Cases by sex", with(table, tapply(cases, sex, sum))[c("male", "female")], c(3377, 2844))
  expect_printed("Deaths by sex", with(table, tapply(deaths, sex, sum))[c("male", "female")], c(680, 525))
  expect_printed("Cases by vaccination", with(table, tapply(cases, vaccinated, sum))[c("no", "yes")], c(1248, 4973))
  expect_printed("Deaths by vaccination", with(table, tapply(deaths, vaccinated, sum))[c("no", "yes")], c(638, 567))
  # The printed percentages of the first and seventh groups are wrong. README.md explains why.
  right <- c(2:6, 8)
  expect_rate("Percentage of deaths", (100 * table$deaths / table$cases)[right],
              c(51.12, 7.16, 54.87, 16.46, 55.29, 38.41), 0.01)
  rows <- transform(table, sex = factor(sex, c("male", "female")), age = factor(age, c("younger", "older")),
                    vaccinated = factor(vaccinated, c("no", "yes")))
  reference(
    "smallpoxHampstead",
    source_of(paste("Review of R. Grieve, The Influence of Vaccination, Age, Sex, and Occupation on the Mortality in",
                    "Smallpox. American Journal of the Medical Sciences, January 1873, pages 222-224."),
              "10.1097/00000441-187301000-00038", 1679615),
    table, cbind(deaths, cases - deaths) ~ sex + vaccinated * age, binomial(), rows
  )
}

# Crombie's officers, from Tables II, III and V. Table I also has 19 officers with a previous attack, but no table gives
# their ages. The age is the middle of the printed band. Each officer is one row of the fit.
typhoid_officers <- function() {
  bands <- c(18.5, 23, 28, 33, 38, 43)
  table <- data.frame(
    inoculated = rep(c("never", "once", "twice"), c(6, 6, 5)),
    age = c(bands, bands, bands[1:5]),
    officers = c(10, 9, 24, 18, 15, 9, 28, 26, 16, 11, 5, 3, 5, 2, 3, 2, 1),
    cases = c(5, 7, 10, 3, 1, 2, 5, 10, 4, 2, 1, 2, 4, 1, 2, 2, 1)
  )
  printed <- c(50, 77.7, 41.7, 16.6, 6.6, 22.2, 17.8, 38.4, 25, 18.2, 20, 66.7, 80, 50, 66.7, 100, 100)
  expect_rate("Percentage of cases", 100 * table$cases / table$officers, printed, 0.1)
  expect_printed("Officers", with(table, tapply(officers, inoculated, sum)), c(85, 89, 13))
  expect_printed("Cases", with(table, tapply(cases, inoculated, sum)), c(28, 24, 10))
  # Table IV adds Tables II and III.
  both <- table[table$inoculated != "never", ]
  expect_printed("Officers inoculated", tapply(both$officers, both$age, sum), c(33, 28, 19, 13, 6, 3))
  expect_printed("Cases inoculated", tapply(both$cases, both$age, sum), c(9, 11, 6, 4, 2, 2))
  officers <- table[rep(seq_len(nrow(table)), table$officers), ]
  officers$attacked <- unlist(Map(function(n, k) rep(c(1, 0), c(k, n - k)), table$officers, table$cases))
  officers$inoculated <- factor(officers$inoculated, c("never", "once", "twice"))
  reference(
    "typhoidOfficers",
    source_of(paste("A. Crombie, Some further statistics regarding the effect of inoculation against typhoid fever in",
                    "South Africa. The Lancet, 16 August 1902, pages 426-427, Tables II, III and V."),
              "10.1016/s0140-6736(01)41591-1", 1974790),
    table, attacked ~ inoculated + age, binomial(), officers
  )
}

milnes <- function(place) {
  source_of(paste("A. Milnes, Statistics of Small-Pox and Vaccination. Journal of the Royal Statistical Society,",
                  "September 1897,", place),
            "10.2307/2979712", 2213683)
}

# The model of the tests uses the calendar year, whose origin is far from the data. That costs glm several digits, and
# how many depends on the platform. So glm counts the years from 1887, and the results are converted. The deviance and
# the log likelihood are the same.
smallpox_india <- function() {
  table <- data.frame(
    year = 1880:1894,
    cases = c(17, 17, 44, 105, 78, 12, 22, 40, 111, 153, 36, 14, 18, 33, 13),
    deaths = c(4, 1, 4, 9, 8, 0, 1, 2, 10, 17, 4, 1, 3, 4, 3)
  )
  expect_printed("Total", colSums(table[c("cases", "deaths")]), c(713, 71))
  reference("smallpoxIndia", milnes("page 566, Table VII."), table,
            cbind(deaths, cases - deaths) ~ I(year - 1887), binomial(),
            convert = rbind("(Intercept)" = c(1, -1887), year = c(0, 1)))
}

# The second digit of the strength in 1885 is badly printed. Of the ten digits that it could be, only 5 agrees with both
# printed rates when they are rounded.
smallpox_egypt <- function() {
  table <- data.frame(
    year = 1882:1889,
    strength = c(6198, 7897, 6468, 9593, 11062, 5272, 3346, 3431),
    admissions = c(3, 8, 25, 52, 51, 26, 14, 42)
  )
  deaths <- c(0, 3, 1, 4, 3, 4, 4, 6)
  expect_rate("Admissions per 1,000", 1000 * table$admissions / table$strength,
              c(0.5, 1, 3.8, 5.4, 4.6, 4.9, 4.2, 12.2), 0.1)
  expect_rate("Deaths per 1,000", 1000 * deaths / table$strength,
              c(0, 0.37, 0.15, 0.42, 0.27, 0.76, 1.19, 1.75), 0.01)
  reference("smallpoxEgypt", milnes("page 567, Table VIII."), table,
            admissions ~ I(year - 1882) + offset(log(strength)), poisson())
}

# Student's four distributions of yeast cells over the 400 squares of a slide. The fit gives each number of cells the
# number of squares as its weight. With a row for each of the 1,600 squares, the sums in glm lose more digits, and the
# result differs between platforms by more than --check allows. The likelihood is the same.
yeast_cells <- function() {
  squares <- list(
    I = c(213, 128, 37, 18, 3, 1),
    II = c(103, 143, 98, 42, 8, 4, 2),
    III = c(75, 103, 121, 54, 30, 13, 2, 1, 0, 1),
    IV = c(0, 20, 43, 53, 86, 70, 54, 37, 18, 10, 5, 2, 2)
  )
  table <- data.frame(
    distribution = rep(names(squares), lengths(squares)),
    cells = sequence(lengths(squares)) - 1,
    squares = unlist(squares, use.names = FALSE)
  )
  rows <- table[rep(seq_len(nrow(table)), table$squares), ]
  rows$distribution <- factor(rows$distribution, names(squares))
  expect_printed("Squares", table(rows$distribution), rep(400, 4))
  moment <- function(power) {
    c(tapply(rows$cells, rows$distribution, function(x) mean((x - mean(x))^power)))
  }
  expect_rate("Mean", c(tapply(rows$cells, rows$distribution, mean)), c(0.6825, 1.3225, 1.80, 4.68),
              c(0.0001, 0.0001, 0.01, 0.01))
  expect_rate("Second moment", moment(2), c(0.8117, 1.2835, 1.96, 4.46), c(0.0001, 0.0001, 0.01, 0.01))
  # The third moment of II is 1.3572, and the paper prints 1.3574. A wrong count cannot explain that. If it kept the
  # number of squares, the mean and the second moment, it would change the third by at least 6 / 400.
  expect_rate("Third moment", moment(3), c(1.0876, 1.3574, 2.529, 4.98), c(0.001, 0.001, 0.001, 0.01))
  reference(
    "yeastCells",
    source_of(paste("Student, On the error of counting with a haemacytometer. Biometrika, February 1907,",
                    "pages 356-357."),
              "10.2307/2331633", 1620891),
    table, cells ~ distribution, poisson(),
    transform(table, distribution = factor(distribution, c("I", "II", "III", "IV"))),
    weights = table$squares
  )
}

# The number of intervals in which Rutherford and Geiger saw each number of alpha particles. In a Poisson distribution,
# the log of the expected number of intervals is linear in the number of particles, apart from the log of its factorial.
# The 60 cells of the table are not independent observations. This fit checks arithmetic. It does not model the experiment.
alpha_particles <- function() {
  intervals <- rbind(
    I = c(15, 56, 106, 152, 170, 122, 88, 50, 17, 12, 3, 0, 0, 1, 0),
    II = c(17, 39, 88, 116, 120, 98, 63, 37, 4, 9, 4, 1, 0, 0, 0),
    III = c(15, 56, 97, 139, 118, 96, 60, 26, 18, 3, 3, 1, 0, 0, 0),
    IV = c(10, 52, 92, 118, 124, 92, 62, 26, 6, 3, 0, 2, 0, 0, 1)
  )
  expect_printed("Intervals", rowSums(intervals), c(792, 596, 632, 588))
  expect_printed("Particles", drop(intervals %*% 0:14), c(3179, 2334, 2373, 2211))
  expect_printed("Sum", colSums(intervals), c(57, 203, 383, 525, 532, 408, 273, 139, 45, 27, 10, 4, 0, 1, 1))
  table <- data.frame(
    experiment = rep(rownames(intervals), each = 15),
    particles = rep(0:14, 4),
    intervals = c(t(intervals))
  )
  rows <- transform(table, experiment = factor(experiment, c("I", "II", "III", "IV")))
  reference(
    "alphaParticles",
    source_of(paste("E. Rutherford and H. Geiger, The probability variations in the distribution of alpha particles.",
                    "Philosophical Magazine, October 1910, page 701."),
              "10.1080/14786441008636955", 1430880),
    table, intervals ~ experiment * particles + offset(-lfactorial(particles)), poisson(), rows
  )
}

cases <- list(smallpox_hampstead(), typhoid_officers(), smallpox_india(), smallpox_egypt(), yeast_cells(),
              alpha_particles())
names(cases) <- vapply(cases, function(case) case$name, "")

# The largest difference that --check allows. The units are the standard error for a coefficient or a standard error, and
# the size of the value for the deviance and the log likelihood. Everything else must match exactly.
allowed <- function(path) {
  # A path is cases, the name of the dataset, the field and perhaps an index from zero.
  parts <- strsplit(path, ".", fixed = TRUE)[[1]]
  case <- cases[[parts[2]]]
  unit <- switch(parts[3],
    coefficients = ,
    standardErrors = case$standardErrors[as.integer(parts[4]) + 1],
    deviance = ,
    logLikelihood = abs(case[[parts[3]]]),
    0
  )
  5e-13 * unit
}

save_or_check("real_data.json", unname(cases), packages = character(), tolerance = allowed)

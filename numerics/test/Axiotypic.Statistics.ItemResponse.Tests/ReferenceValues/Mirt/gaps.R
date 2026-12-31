# Write gaps.json from the R package mirt. ../README.md says how to run this. With --check, compare the file with new
# results instead, and write nothing. Run ../shape.py first, because this script takes the answers from its file.
source("../../../Axiotypic.Numerics.Tests/ReferenceValues/reference_file.R")
use_locked_packages()

# mirt finds some of its own functions by name, so the search path must hold the package.
suppressPackageStartupMessages(library(mirt))

data <- jsonlite::read_json("../shape.json", simplifyVector = TRUE)
answers <- as.data.frame(t(vapply(strsplit(data$answers, ""), as.numeric, numeric(10))))

# Everyone answered every item, so the weights of mirt's "empirical" density are those of the library. mirt cannot do this
# for a Rasch fit, because it does not accept a shared discrimination here.
fit <- mirt(answers, 1, itemtype = "2PL", verbose = FALSE, TOL = 1e-10, quadpts = 121,
            technical = list(NCYCLES = 20000, theta_lim = c(-9, 9)))
gaps <- RMSD_DIF(fit, dentype = "empirical", probfun = FALSE)
cases <- list(list(name = "two-parameter", gaps = I(gaps[["S(theta)"]])))

save_or_check("gaps.json", cases, packages = "mirt", tolerance = function(path) 1e-6)

# Functions for the R scripts that write reference values. A script sources this file from its own directory, where its
# renv.lock is.

# Load the library that renv made for this directory, and stop unless it has exactly the versions in renv.lock.
use_locked_packages <- function() {
  # The loop below makes a stricter check than renv does.
  options(renv.config.synchronized.check = FALSE)
  renv::load(quiet = TRUE)
  lock <- renv::lockfile_read()
  if (lock$R$Version != getRversion()) {
    stop("renv.lock needs R ", lock$R$Version, ". This is R ", getRversion(), ".")
  }
  for (package in lock$Packages) {
    installed <- suppressWarnings(packageDescription(package$Package, lib.loc = .libPaths(), fields = "Version"))
    if (!identical(installed, package$Version)) {
      stop("renv.lock needs ", package$Package, " ", package$Version, ", and the library has ", installed,
           ". Restore the library as README.md describes.")
    }
  }
  # A package can fall back to another method with only a warning. A user's profile can also change the contrasts.
  options(warn = 2, contrasts = c("contr.treatment", "contr.poly"))
}

# Stop if a script or a user's profile loaded a package that renv.lock does not have in that version. renv itself can
# differ, because it runs before it loads the library.
check_loaded_packages <- function() {
  locked <- vapply(renv::lockfile_read()$Packages, function(package) package$Version, "")
  loaded <- setdiff(loadedNamespaces(), c(rownames(installed.packages(priority = "base")), "renv"))
  versions <- vapply(loaded, getNamespaceVersion, "")
  wrong <- !(loaded %in% names(locked)) | versions != locked[loaded]
  if (any(wrong)) {
    stop("renv.lock does not have these loaded packages: ", toString(paste(loaded, versions)[wrong]), ".")
  }
}

# Write each number with the fewest digits, from 15 to 17, that give the same double.
number_text <- function(values) {
  # A result that R does not return is NULL, which has no values.
  stopifnot(length(values) > 0, is.finite(values))
  text <- sprintf("%.15g", values)
  for (format in c("%.16g", "%.17g")) {
    changed <- jsonlite::fromJSON(paste0("[", toString(text), "]")) != values
    text[changed] <- sprintf(format, values[changed])
  }
  text
}

# A named list is an object and a matrix is a list of its rows. One number or string is a scalar unless I() marks it as
# a list. Only the top level and the cases have a line for each field, which keeps each vector on one line.
json_text <- function(value, indent = NULL) {
  if (is.matrix(value)) {
    rows <- apply(value, 1, function(row) json_text(I(unname(row))))
    return(paste0("[", toString(rows), "]"))
  }
  if (is.list(value)) {
    named <- !is.null(names(value))
    inner <- if (!is.null(indent)) paste0(indent, "  ")
    items <- vapply(seq_along(value), function(i) {
      # The list of cases is the only field that goes on several lines.
      nested <- !named || identical(names(value)[i], "cases")
      json_text(value[[i]], if (nested) inner)
    }, "")
    if (named) {
      items <- paste0('"', names(value), '": ', items)
    }
    ends <- if (named) c("{", "}") else c("[", "]")
    if (is.null(indent)) {
      return(paste0(ends[1], toString(items), ends[2]))
    }
    return(paste0(ends[1], "\n", paste0(inner, items, collapse = ",\n"), "\n", indent, ends[2]))
  }
  text <- if (is.character(value)) paste0('"', value, '"') else number_text(as.vector(value))
  if (length(text) == 1 && !inherits(value, "AsIs")) text else paste0("[", toString(text), "]")
}

# List each value in a document under its path, and each object and list too. A case has its name in its path.
flatten <- function(value, path = "") {
  if (!is.list(value) || length(value) == 0) {
    return(setNames(list(value), path))
  }
  keys <- names(value)
  if (is.null(keys)) {
    keys <- vapply(seq_along(value), function(i) {
      name <- if (is.list(value[[i]])) value[[i]][["name"]]
      if (is.character(name)) name else as.character(i - 1)
    }, "")
  }
  children <- do.call(c, unname(Map(function(item, key) flatten(item, if (path == "") key else paste0(path, ".", key)),
                                    value, keys)))
  kind <- as.name(if (is.null(names(value))) "a list" else "an object")
  if (path == "") children else c(setNames(list(kind), path), children)
}

describe <- function(value) {
  if (is.null(value)) {
    "null"
  } else if (is.list(value)) {
    "an empty list or object"
  } else if (is.character(value)) {
    dQuote(value, FALSE)
  } else {
    format(value)
  }
}

# Describe each value that differs by more than its tolerance, and each path that is missing, extra or repeated.
differences <- function(saved, computed, tolerance) {
  saved <- flatten(saved)
  computed <- flatten(computed)
  found <- lapply(union(names(saved), names(computed)), function(path) {
    if (!path %in% names(saved)) {
      return(sprintf("%s: the file does not have this", path))
    }
    if (!path %in% names(computed)) {
      return(sprintf("%s: only the file has this", path))
    }
    old <- saved[[path]]
    new <- computed[[path]]
    if (is.numeric(old) && is.numeric(new)) {
      if (abs(new - old) <= tolerance(path)) {
        return(NULL)
      }
      return(sprintf("%s: the file has %.17g, this run gives %.17g, difference %.1e", path, old, new, new - old))
    }
    if (!identical(old, new)) {
      sprintf("%s: the file has %s, this run gives %s", path, describe(old), describe(new))
    }
  })
  repeated <- unique(names(saved)[duplicated(names(saved))])
  c(sprintf("%s: the file has more than one", repeated), unlist(found))
}

# Write the cases to a file. With --check, compare the file with them instead, and write nothing. The tolerance is a
# function that gives the largest absolute difference allowed for the value at a path.
save_or_check <- function(filename, cases, packages, tolerance) {
  arguments <- commandArgs(trailingOnly = TRUE)
  if (!all(arguments == "--check")) {
    stop("The only option is --check.")
  }
  # Rscript takes an option before the name of the script as its own.
  if ("--check" %in% setdiff(commandArgs(), arguments)) {
    stop("Put --check after the name of the script.")
  }
  repeated <- anyDuplicated(vapply(cases, function(case) case$name, ""))
  if (repeated > 0) {
    stop("Two cases have the name ", cases[[repeated]]$name, ".")
  }
  versions <- c(list(R = as.character(getRversion())),
                sapply(packages, packageDescription, fields = "Version", simplify = FALSE))
  text <- json_text(list(versions = versions, cases = cases), "")
  check_loaded_packages()
  if (length(arguments) == 0) {
    file <- file(filename, "wb")
    on.exit(close(file))
    writeLines(text, file, sep = "\n")
    return(invisible())
  }
  found <- differences(jsonlite::read_json(filename), jsonlite::fromJSON(text, simplifyVector = FALSE), tolerance)
  if (length(found) > 0) {
    message(paste(c(sprintf("%s differs in %d places.", filename, length(found)), found), collapse = "\n"))
    quit(status = 1)
  }
  cat(filename, "matches.\n")
}

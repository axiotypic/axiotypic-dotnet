# Write DAGitty's example graphs to standard output, one record per line and one field per tab. The graphs come from the
# installed package, so this repository holds none of them. A graph with a two-headed arrow is left out.
library(dagitty)

context <- V8::v8()
invisible(context$source(system.file("js", "example-dags.js", package = "dagitty")))
examples <- context$get(V8::JS("examples"))
for (i in seq_len(nrow(examples))) {
  graph <- getExample(examples$l[i])
  arrows <- edges(graph)
  if (all(arrows$e == "->")) {
    # names() sorts the variables. Each one starts a line of the file, in one of two formats, so use that order.
    text <- if (is.na(examples$v[i])) examples$d[i] else examples$v[i]
    starts <- sub("^\\s*\"?([^\" []+).*", "\\1", strsplit(text, "\n")[[1]])
    places <- match(names(graph), utils::URLdecode(starts))
    stopifnot(!anyNA(places))
    cat(paste0("graph\t", examples$l[i], "\n"))
    cat(paste0("variable\t", names(graph)[order(places)], "\n"), sep = "")
    cat(paste0("arrow\t", arrows$v, "\t", arrows$w, "\n"), sep = "")
  }
}

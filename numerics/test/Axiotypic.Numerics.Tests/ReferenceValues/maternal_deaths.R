# Read maternal_deaths.csv, and stop unless the three ages add up to the total that the source prints for each group.
# README.md gives the source.
read_maternal_deaths <- function() {
  table <- read.csv("maternal_deaths.csv")
  for (rows in split(table, table$group)) {
    ages <- rows[rows$age != "all", ]
    stopifnot(nrow(ages) == 3, colSums(ages[, -(1:2)]) == unlist(rows[rows$age == "all", -(1:2)]))
  }
  table[table$age != "all", ]
}

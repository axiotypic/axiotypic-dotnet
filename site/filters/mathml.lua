-- Writes each formula as MathML without the copy of its LaTeX source that pandoc adds. The search index would otherwise
-- hold every formula twice, once as LaTeX.

function Math(formula)
  local html = pandoc.write(pandoc.Pandoc({ pandoc.Plain({ formula }) }), "html", { html_math_method = "mathml" })
  return pandoc.RawInline("html", (html:gsub("<annotation.->.-</annotation>", "")))
end

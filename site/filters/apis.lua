-- Adds links to the APIs that a page lists in its front matter. site/Build.cs checks the names and writes the links of
-- each page to obj/apis.json. The filter does not read the names itself, because pandoc reads front matter as Markdown
-- and removes the backticks from the name of a generic method.

local function read_links()
  local path = pandoc.path.join({ quarto.project.directory, "obj", "apis.json" })
  local file = io.open(path, "r")
  if file == nil then
    error("Run site/Build.cs first. It writes " .. path .. ".")
  end
  local text = file:read("a")
  file:close()
  return quarto.json.decode(text)
end

function Pandoc(document)
  if document.meta.apis == nil then
    return nil
  end

  local page = pandoc.path.make_relative(quarto.doc.input_file, quarto.project.directory):gsub("\\", "/")
  local links = read_links()[page]
  if links == nil then
    error("There are no links for the page " .. page .. ".")
  end

  local content = { pandoc.Strong("API:") }
  for index, link in ipairs(links) do
    content[#content + 1] = index == 1 and pandoc.Space() or pandoc.Str(", ")
    content[#content + 1] = pandoc.Link(pandoc.Code(link.name), quarto.project.offset .. "/" .. link.href)
  end

  document.blocks:insert(1, pandoc.Para(content))
  return document
end

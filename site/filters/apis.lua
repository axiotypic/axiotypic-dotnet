-- Adds links to the APIs that a page lists in its front matter. site/Build.cs checks the names and writes the links to
-- obj/apis.json, relative to the root of the site.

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
  local apis = document.meta.apis
  if apis == nil then
    return nil
  end

  local links = read_links()
  local content = { pandoc.Strong("API:") }
  for index, api in ipairs(apis) do
    local link = links[pandoc.utils.stringify(api)]
    if link == nil then
      error("There is no link for the API " .. pandoc.utils.stringify(api) .. ".")
    end
    content[#content + 1] = index == 1 and pandoc.Space() or pandoc.Str(", ")
    content[#content + 1] = pandoc.Link(pandoc.Code(link.name), quarto.project.offset .. "/" .. link.href)
  end

  document.blocks:insert(1, pandoc.Para(content))
  return document
end

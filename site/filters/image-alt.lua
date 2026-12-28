-- The Markdown writer puts the figure description between the brackets. Quarto uses that text as a caption
-- and leaves the image without an alternative unless we also give it fig-alt.
function Image(image)
  if not image.attributes["fig-alt"] then
    image.attributes["fig-alt"] = pandoc.utils.stringify(image.caption)
  end
  return image
end

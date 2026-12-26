// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Only inspect ordinary paragraphs and list items. Quotes, code blocks and tables have their own layout.
function* paragraphs(tokens) {
  for (const token of tokens) {
    if (token.type === "paragraph" && token.startLine < token.endLine) {
      yield token;
    } else if (["content", "listOrdered", "listUnordered"].includes(token.type)) {
      yield* paragraphs(token.children);
    }
  }
}

function minimumLines(paragraph, width) {
  // Quarto divs and math can look like prose to the Markdown parser.
  if (width < 1 || /(?:^|\n) *:::|\t/u.test(paragraph.text)) return;
  let text = "";
  for (const part of paragraph.children) {
    switch (part.type) {
      case "lineEnding":
        text += " ";
        break;
      case "linePrefix":
      case "listItemIndent":
      case "lineSuffix":
        break;
      case "data":
        if (part.text.includes("$")) return;
        text += part.text;
        break;
      case "link":
      case "codeText":
      case "strong":
      case "emphasis":
      case "autolink":
      case "literalAutolink":
      case "characterEscape":
      case "characterReference":
        if (part.startLine !== part.endLine) return;
        // Count source characters, keeping each inline element and any adjoining punctuation together.
        text += part.text.replaceAll(" ", "_");
        break;
      default:
        // Preserve explicit breaks, HTML, images and any syntax we do not recognize.
        return;
    }
  }

  // Filling each line from the left gives the fewest lines without splitting words or changing their order.
  let lines = 1;
  let used = 0;
  for (const word of text.trim().split(/ +/u)) {
    if (word.length > width) return;
    if (used && used + 1 + word.length > width) {
      lines++;
      used = 0;
    }
    used += (used ? 1 : 0) + word.length;
  }
  return lines;
}

export default {
  names: ["no-redundant-wrap"],
  tags: ["prose"],
  description: "Paragraph could use fewer lines",
  parser: "micromark",
  function(params, onError) {
    const limit = params.config.line_length ?? 120;
    for (const paragraph of paragraphs(params.parsers.micromark.tokens)) {
      const { startLine, startColumn, endLine } = paragraph;
      const actual = endLine - startLine + 1;
      const needed = minimumLines(paragraph, limit - startColumn + 1);
      if (needed !== undefined && needed < actual) {
        onError({
          lineNumber: startLine,
          detail: `Fits in ${needed} of ${actual} lines at ${limit} columns`,
        });
      }
    }
  },
};

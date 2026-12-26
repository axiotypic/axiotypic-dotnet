// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

import assert from "node:assert/strict";
import test from "node:test";
import { lint } from "markdownlint-cli2/markdownlint/promise";
import rule from "./no-redundant-wrap.mjs";

const cases = [
  ["short soft wrap", "One\ntwo.", [1]],
  ["fits exactly", "1234567\n1234", [1]],
  ["one character over", "12345678\n1234", []],
  ["requires reflow of three lines", "aaa bbb\nccc ddd\neee fff", [1]],
  ["might move a word but no line saved", "one two\nthree four", []],
  ["multiple paragraphs", "A\nB\n\nC\nD", [1, 4]],
  ["adjacent list items", "- One\n- Two", []],
  ["list continuation", "- One\n  two", [1]],
  ["bullet width", "- 12345\n  12345", []],
  ["nested list", "- Top\n  - One\n    two", [2]],
  ["ordered list width", "1. 1234\n   12345", []],
  ["fenced code", "```cs\nx\ny\n```", []],
  ["indented code", "    x\n    y", []],
  ["tables", "|a|b|\n|-|-|\n|c|d|", []],
  ["two trailing spaces", "One  \ntwo", []],
  ["backslash break", "One\\\ntwo", []],
  ["HTML break", "One<br>\ntwo", []],
  ["blockquote", "> One\n> two", []],
  ["inline code cannot split", "12345\n`a b c d`\n12345", []],
  ["inline link cannot split", "12345\n[a b](url)\n12345", []],
  ["short link", "a\n[b](c)", [1]],
  ["multiline code span", "`x\ny`", []],
  ["image", "One\n![x](y)", []],
  ["Quarto delimiter", "Text\n:::", []],
  ["multiline emphasis", "*one\ntwo*", []],
  ["emphasis cannot split", "12345\n*a b c d*\n12345", []],
  ["heading and prose", "## One\ntwo", []],
  ["unbreakable word", "x\nabcdefghijklmn\ny", []],
  ["code containing a dollar sign", "x\n`$y`", [1]],
  ["display math", "$$\nx\n$$", []],
  ["CRLF and front matter", "---\r\na: b\r\n---\r\nOne\r\ntwo", [4]],
];

for (const [name, text, expected] of cases) {
  test(name, async () => {
    const results = await lint({
      strings: { text },
      config: { default: false, "no-redundant-wrap": { line_length: 12 } },
      customRules: [rule],
    });
    assert.deepEqual(results.text.map((result) => result.lineNumber), expected);
  });
}

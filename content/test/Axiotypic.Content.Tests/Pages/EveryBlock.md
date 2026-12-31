# Every block in C\#

This line ends here.\
This one is below it, with **strong**, *stressed* and `code | text` and [a link](https://example.com/a\_\(b\)?c=1&d=2).

This is another paragraph. Part of a word can be str<strong>(on)</strong>g.

## Lists

- A first list.
- It has two items.

<!-- -->

- A second list, with one item.

1. Measure.
2. Compare.

## Tables

**The numbers are on the right**

| Site | Mean | Pattern |
| --- | ---: | --- |
| Leeds | 12.3457 | <code>a\|b</code> |
| 東京 | -9.5 | <code>\\d+\|\\w</code> |
| *(1,000 rows not shown)* |  |  |
| Total | 1234568 |  |

Table\: this is a note and not a caption.\
Some numbers are rounded to 6 significant digits or to a whole number.

This text stands in for a table with no rows.

## Code

```python
if dose > 10:
	print('high')

print(`x`)
```

<pre><code>The next line is not the name of a directory:
{{&lt; env HOME &gt;}}</code></pre>

## Equations, such as $a < b$

$$\mathop{\mathrm{logit}}(\Pr(y_{i} = 1)) = \beta_{0} + \sum_{k = 1}^{K} \beta_{k} x_{ik}, \text{ where } \beta_{k} \sim \mathop{\mathrm{Normal}}(0, \sigma^{2})$$

In a sentence, $\beta_{k}$ costs \$<span></span>5 or \$<span></span>6, and ($\frac{1}{n} \sum_{i = 1}^{n} \vert x_{i}\vert$) is between brackets.\
The sign before this equation is a dollar: \$<span></span>$x$. These have nothing between them: 2<span></span>$x$<span></span>3, $x$<span></span>$y$, `x`<span></span>$x$ and **x**$x$.

| Name in a list | Name in an equation |
| ------------------ | ------------------------ |
| hours_slept | $\beta_{\text{hours}\underline{\phantom{n}}\text{slept}}$ |
| cost in \$ | $\beta_{\text{cost in }{\text{S}\hspace{-0.42em}\vert\hspace{0.14em}}}$ |
| 50% & more | $\beta_{\text{50}{{}^{\circ}/_ {\circ}}\text{ }{\And}\text{ more}}$ |
| \#1 \{a} | $\beta_{{\sharp}\text{1 }{\lbrace}\text{a}{\rbrace}}$ |
| C:\\new | $\beta_{\text{C}{:}{\backslash}\text{new}}$ |
| a\^2 \~ b | $\beta_{\text{a}\hat{\phantom{n}}\text{2 }{\sim}\text{ b}}$ |
| \`code\` | $\beta_{\grave{\phantom{n}}\text{code}\grave{\phantom{n}}}$ |
| a\|b | $\beta_{\text{a}{\vert}\text{b}}$ |
| 5\*3\*1 | $\beta_{\text{5}{\ast}\text{3}{\ast}\text{1}}$ |
| x < y > z | $\beta_{\text{x }{ <}\text{ y }{ >}\text{ z}}$ |
| \[a\](b) | $\beta_{{\lbrack}\text{a}{\rbrack}\text{(b)}}$ |
| \@<!-- -->name | $\beta_{{@}\text{name}}$ |
| \:<span></span>smile: | $\beta_{{:}\text{smile}{:}}$ |
| www<!-- -->\.example.com | $\beta_{\text{www}\text{.example.com}}$ |
| \{\{< env HOME >}} | $\beta_{{\lbrace}{\lbrace}{ <}\text{ env HOME }{ >}{\rbrace}{\rbrace}}$ |

## Notes, images and markup

> **Note:** This is a note.

> **Warning:** This is a warning.

**Response by dose**

![The response rises with the dose.](images/response-by-dose.svg)

**Response by dose**

![The response falls with the dose.](images/response-by-dose-2.svg)

This markup is *not* escaped.

This text stands in for markup in HTML.

## Values that try to act as markup

Each value below shows as plain text, first in a list and then in a table.

- \<script>alert(1)\</script> and \<b>not bold\</b>
- It costs \$5 or \$6, H\~2\~O is not x\^2\^, and \~\~nothing is struck out\~\~
- \:<span></span>smile: is not a picture, and 12:30:45 is a time
- https\:<!-- -->//example.com/ and www<!-- -->\.example.com are not links, and nor is name\@<!-- -->example.com
- \@<!-- -->name is not a person, #1 is not an issue, and \[\^1\] is not a footnote
- \{\{< env HOME >}} is not the name of a directory
- \"Straight\" quotes, two dashes \-\- and three dots\...
- \[<!-- -->x\] This is not a task
- iv\) This is not the fourth item
- \&copy; is not a sign, and \\alpha is not a letter
- An escape character (\\u001B) and one that reverses text (\\u202E) show as escapes

| Text | Code |
| ------------------------------ | ------------------------------ |
| \<script>alert(1)\</script> and \<b>not bold\</b> | `<script>alert(1)</script> and <b>not bold</b>` |
| It costs \$5 or \$6, H\~2\~O is not x\^2\^, and \~\~nothing is struck out\~\~ | `It costs $5 or $6, H~2~O is not x^2^, and ~~nothing is struck out~~` |
| \:<span></span>smile: is not a picture, and 12:30:45 is a time | `:smile: is not a picture, and 12:30:45 is a time` |
| https\:<!-- -->//example.com/ and www<!-- -->\.example.com are not links, and nor is name\@<!-- -->example.com | `https://example.com/ and www.example.com are not links, and nor is name@example.com` |
| \@<!-- -->name is not a person, #1 is not an issue, and \[\^1\] is not a footnote | `@name is not a person, #1 is not an issue, and [^1] is not a footnote` |
| \{\{< env HOME >}} is not the name of a directory | <code>\{\{< env HOME >}} is not the name of a directory</code> |
| \"Straight\" quotes, two dashes \-\- and three dots\... | `"Straight" quotes, two dashes -- and three dots...` |
| \[<!-- -->x\] This is not a task | `[x] This is not a task` |
| iv\) This is not the fourth item | `iv) This is not the fourth item` |
| \&copy; is not a sign, and \\alpha is not a letter | <code>\&copy; is not a sign, and \\alpha is not a letter</code> |
| An escape character (\\u001B) and one that reverses text (\\u202E) show as escapes | <code>An escape character (\\u001B) and one that reverses text (\\u202E) show as escapes</code> |

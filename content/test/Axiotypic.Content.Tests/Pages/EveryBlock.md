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

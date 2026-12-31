---
summary: Returns a string without the double quotes around it.
syntax:
  - "%stripq(text)"
categories: [String]
related: ["%quote", "%replace", "%stripansi"]
---

`%stripq` takes off the double quotes at the start and end of a text, for example when a variable holds a name with
quotes around it.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to clean. |

## Details

- When the text starts and ends with a double quote (`"`), returns what is between them. Two double quotes in a row
  inside become one.
- Any other text is returned as it is: a quote that is part of the text stays. Single quotes are kept.

## Examples

```
#SHOW %stripq("a""b")
```
Shows `a"b`: the quote inside the text is kept.

## Differences from cMUD

- None.

---
summary: Tests whether a value is a whole number.
syntax:
  - "%isnumber(value)"
categories: [Comparison, Conversion]
related: ["%isfloat", "%int", "%float"]
---

`%isnumber` is true when the text reads as a whole number. For a number with a decimal point, use [[%isfloat]].

## Parameters

| Parameter | Description |
|---|---|
| `value` | The value to test. |

## Details

- Returns 1 for a whole number and 0 otherwise. A number with a decimal point (`1.5`), an empty value and text such as
  `3+5` (an expression that has not been computed) give 0; `-3` and `1e3` give 1.

## Examples

```
#VAR c {3+5}
#MATH d {3+5}
#SHOW %isnumber(@c) %isnumber(@d)
```
Shows `0 1`: `c` holds the text `3+5` and `d` the number 8.

---
summary: Returns the nth item of a list, or the nth key and value of a record.
syntax:
  - "%item(list, n)"
categories: [Lists, Extraction]
related: ["%numitems", "%ismember", "%delnitem", "%dbkey", "%word"]
---

`%item` picks one entry out of a string list. It also reads a record (database variable) by position.

## Parameters

| Parameter | Description |
|---|---|
| `list` | A string list, items separated by `\|`, or a record. |
| `n` | The position, counting from 1. |

## Details

- Returns the item. When `list` is a record, this is the key and its value as `key=value` (use [[%dbkey]] for the key
  alone and [[%db]] for the value of a key).
- Returns an empty string when `n` is below 1 or past the end, and for an empty list.

## Examples

```
#SHOW %item("Athos|Bertrand|Caesar", 3)
```
Shows `Caesar`.

```
#SHOW %item("Name=Zugg|Race=Dwarf", 2)
```
Shows `Race=Dwarf`, the record's second key and its value.

```
#SHOW %item("a|b", 5)
```
Shows an empty line: the list has only two items.

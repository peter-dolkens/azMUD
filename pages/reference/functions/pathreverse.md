---
summary: Returns the speedwalk path that undoes a path, walking it backwards.
syntax:
  - "%pathreverse(path)"
categories: [Paths, Speedwalking]
related: ["%pathexpand", "%pathcompress", "%reversedir", "%pathfrom"]
---

`%pathreverse` takes a speedwalk path and returns the way back: the steps in the opposite order, each direction turned
into its opposite.

## Parameters

| Parameter | Description |
|---|---|
| `path` | The speedwalk path. A leading `.` is ignored. |

## Details

- Returns the reversed path as a string that starts with your speedwalk character (`.` unless you changed it). Counts
  stay with their direction.
- The opposite of each direction comes from your direction settings, so `n` becomes `s` and `e` becomes `w`.
- A command in parentheses is kept as it is and is not reversed, only moved. When it comes after directions in the
  result, it starts a new speedwalk: `%pathreverse("3n(open)e")` is `.w;.(open)3s`.
- Characters that are not directions are left out with their counts. When nothing is left, the result is empty.

## Examples

```
#SHOW %pathreverse("3ens")
```
Shows `.ns3w`.

```
#SHOW %pathreverse("2s2wn")
```
Shows `.s2e2n`.

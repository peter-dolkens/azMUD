---
summary: Turns a list of moves into a compact speedwalk path.
syntax:
  - "%pathcompress(list)"
categories: [Paths, Speedwalking]
related: ["%pathexpand", "%pathreverse", "%pathfrom", "#PATH"]
---

`%pathcompress` writes a list of moves the short way: runs of the same direction become a count and a letter. It is
the reverse of [[%pathexpand]].

## Parameters

| Parameter | Description |
|---|---|
| `list` | The moves, separated by `|`. |

## Details

- Returns the speedwalk path as a string that starts with your speedwalk character (`.` unless you changed it). Runs of the same direction are written with a count (`3n`).
- A move that is one of your directions (by its letter or its command, such as `north`) is written as its letter.
- Any other command is written in parentheses, as `(open door)`. When it comes after directions, it starts a new
  speedwalk: `;.` is written in front of it.
- A run is at most 999 long. Empty items are skipped.

## Examples

```
#SHOW %pathcompress("n|n|n|e|w")
```
Shows `.3new`.

```
#SHOW %pathcompress("n|open door|n")
```
Shows `.n;.(open door)n`.

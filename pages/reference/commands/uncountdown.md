---
summary: "Removes a countdown."
syntax:
  - "#UNCOUNTDOWN name"
categories: [Removing settings, User interface]
related: ["#COUNTDOWN", "%countdown"]
---

`#UNCOUNTDOWN` removes a countdown made with [[#COUNTDOWN]] or in the countdowns editor. Its commands do not run.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The countdown's name. Upper and lower case do not matter. |

## Details

- A name that no countdown has is an error.
- `#COUNTDOWN name delete` does the same. To keep the countdown and only stop it, use `#COUNTDOWN name stop`.

## Examples

```
#TRIGGER {^Your shield shatters} {#UNCOUNTDOWN Shield}
```
Removes the countdown when the shield breaks early.

```
#COUNTDOWN Potion 5m {#ECHO Potion worn off.;#UNCOUNTDOWN Potion}
```
Makes a countdown that removes itself when it is done.

## Differences from cMUD

- `#UNCOUNTDOWN` is azMUD's own.

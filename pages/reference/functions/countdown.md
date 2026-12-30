---
summary: Returns the seconds a countdown has left, and can change them.
syntax:
  - "%countdown(name [, seconds])"
categories: [Time]
related: ["#COUNTDOWN", "#UNCOUNTDOWN", "%alarm"]
---

`%countdown` reports how long a countdown made with [[#COUNTDOWN]] still runs. With a second argument it also changes the
time left.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The countdown's name. |
| `seconds` | Optional. The new time left, in seconds. |

## Details

- Returns whole seconds, rounded up. A paused countdown gives the time it is held at.
- Returns 0 when the countdown is stopped or done, and -1 when there is no countdown of that name.
- With `seconds`, a stopped or finished countdown starts with that time and a paused one stays paused. Setting 0 ends a
  running one, so its commands run.
- In a condition, put a name with spaces in quotes: `%countdown("Ice Shield")`.

## Examples

```
#IF (%countdown(Shield) > 0) {#ECHO Shield holds.} {cast shield}
```
Casts the spell only when the countdown is not running.

```
#CALL %countdown(Shield, %eval(%countdown(Shield) + 30))
```
Gives the countdown another 30 seconds.

## Differences from cMUD

- `%countdown` is azMUD's own.

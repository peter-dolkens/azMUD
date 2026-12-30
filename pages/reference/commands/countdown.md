---
summary: "Shows a countdown as a gauge, and runs commands when it reaches zero."
syntax:
  - "#COUNTDOWN name duration [{commands} [place [left top]]]"
  - "#COUNTDOWN name [start|pause|resume|stop|reset|delete]"
  - "#COUNTDOWN"
categories: [User interface]
related: ["#UNCOUNTDOWN", "%countdown", "#ALARM", "#GAUGE", "#SUSPEND", "#RESUME"]
---

`#COUNTDOWN` shows how long something still lasts: a spell, a skill's cooldown, a shop's restock. It is a gauge with a
name and a time that empties as the time runs out. Run it from a trigger to start the countdown when the spell is cast.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The countdown's name. Put a name with spaces in braces. If there is a countdown of that name, it is changed and started again. |
| `duration` | How long it runs: `120` (seconds), `2:00`, `00:02:00`, `2m`, `1h 30m`, a variable, or a sum in seconds such as `{@minutes*60}`. |
| `commands` | Optional. The commands to run at zero. Leave them out, or write `{}`, to keep the ones the countdown has. |
| `place` | Optional. `statusbar`, a button bar (`1` to `4`), `0` for over the output, or a window's name. Without it, a new countdown goes on the status bar and an existing one stays where it is. |
| `left top` | Optional, for places `0` to `4`. The position in pixels from the left and top. |

With a word instead of a duration:

| Word | Effect |
|---|---|
| `start`, `resume` or nothing | Starts a stopped or finished countdown from its full time, or goes on with a paused one. |
| `pause` | Holds it where it is. |
| `stop` | Goes back to the full time and waits. The commands do not run. |
| `reset` | Goes back to the full time. A running countdown keeps running. |
| `delete` | Removes it, as [[#UNCOUNTDOWN]] does. |

With no arguments, `#COUNTDOWN` lists the countdowns with the time each has left.

## Details

- Click a countdown to pause it, and again to go on. Right-click it to stop, reset, edit or delete it.
- The variable or sum in `duration` is worked out when the command runs. In the countdowns editor (**Countdowns** on the
  toolbar), a variable is read each time the countdown starts.
- [[#SUSPEND]] and [[#RESUME]] with its name pause it and go on with it, unless an alarm, trigger or thread has that name.
- A window that does not exist is made, and a closed one opens. The keyboard stays in the command line.
- Countdowns are kept with the session. A running one goes on while azMUD is closed, while the computer sleeps and while
  you are disconnected. If it ends while azMUD is closed or the computer sleeps, it shows Done and its commands do not run.
- A session has at most 200 countdowns.
- [[#TIMER]] is something else: the tick timer.

## Examples

```
#TRIGGER {^A shimmering shield surrounds you} {#COUNTDOWN Shield 2m {#ECHO Shield is down.}}
```
Starts a two minute countdown on the status bar when the shield goes up.

```
#COUNTDOWN Bash 30 {} 1
```
Shows it on button bar 1, after the buttons.

```
#COUNTDOWN Bash 30 {} 0 10 200
```
Shows it over the output, 10 pixels from the left and 200 from the top.

```
#COUNTDOWN {Stone Skin} 15m {cast stone skin} {Buffs}
```
Shows it at the top of the window Buffs, and casts the spell again when the time is up.

```
#COUNTDOWN {Stone Skin} pause
```
Holds it.

## Differences from cMUD

- `#COUNTDOWN` is azMUD's own.

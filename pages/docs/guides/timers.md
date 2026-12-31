# Countdowns, alarms and the tick timer

azMUD has three kinds of timer. A **countdown** is a gauge on the screen that empties as its time runs out. An **alarm**
runs commands at a time you choose. The **tick timer** counts down to your MUD's regular tick, so you can see it coming.

## Countdowns

Click **Countdowns** on the toolbar (or choose **Tools › Countdowns…**), give it a name, a duration and the commands to
run at zero, and click **Save and Start**. Or make one from a script with [[#COUNTDOWN]]:

```
#COUNTDOWN Shield 120
#COUNTDOWN {Ice Shield} 00:02:00 {#ECHO Shield is down.}
#TRIGGER {^A shimmering shield surrounds you} {#COUNTDOWN {Shield} {2m} {#ECHO Shield is down.}}
```

Click the gauge to pause it, and again to go on. Right-click it to stop, reset, edit or delete it. From a script:

| Command | Effect |
|---|---|
| `#COUNTDOWN Shield 2m {commands}` | Makes a countdown and starts it, or changes and restarts the one of that name. |
| `#COUNTDOWN Shield pause` | Holds it. [[#SUSPEND]] `Shield` does the same. |
| `#COUNTDOWN Shield resume` | Goes on. [[#RESUME]] `Shield` does the same. |
| `#COUNTDOWN Shield stop` | Goes back to the full time and waits. |
| `#COUNTDOWN Shield start` | Starts it again. `#COUNTDOWN Shield` does the same. |
| `#COUNTDOWN Shield reset` | Goes back to the full time without stopping. |
| `#COUNTDOWN Shield delete` | Removes it. [[#UNCOUNTDOWN]] `Shield` does the same. |
| `#COUNTDOWN` | Lists them. |

[[%countdown]] gives the seconds left:

```
#IF (%countdown(Shield) > 0) {#ECHO Shield holds.} {cast shield}
```

In a condition, put a name with spaces in quotes: `#IF (%countdown("Ice Shield") > 0) {…}`.

### Where a countdown is shown

A countdown goes on the status bar, beside the [gauges](windows.md), unless you give it another place after the commands:

| Place | Example |
|---|---|
| The status bar | `#COUNTDOWN Shield 2m {} statusbar` |
| A [button bar](buttons.md), 1 to 4 | `#COUNTDOWN Shield 2m {} 1` |
| Over the output, at a left and top in pixels | `#COUNTDOWN Shield 2m {} 0 10 200` |
| The top of a named window | `#COUNTDOWN Shield 2m {} {Buffs}` |

![Countdowns on button bar 1, on the status bar (one of them paused) and at the top of the Chat window](../images/shots/countdowns.png){ .shot }

In the editor, the same places are under **Show on**. With **Layout › Lock Buttons** off, you can drag a countdown on a
button bar or over the output to a new place, as you would a button.

A running countdown goes on while azMUD is closed or your computer sleeps. If it ends meanwhile it shows Done, and its
commands do not run.

## Alarms

An alarm is a trigger that fires on time instead of on text. Use one for a repeating chore, a job at a fixed hour, or a
delayed command.

In the [package editor](package-editor.md), choose **New ▾ › Alarm**. Type the **Time** (the hint shows `*5 = every 5
seconds`) and the script. Tick **Temporary (fires once)** for a one-time alarm.

From a script, use [[#ALARM]]:

```
#ALARM {-30:00} {save}
#ALARM {3:00:00} {gossip "Why aren't you sleeping?"}
#ALARM {+5} {save}
```

### Time patterns

A time pattern is `hours:minutes:seconds`. Hours and minutes are optional, and a missing field counts as `*`.

| Pattern | Fires |
|---|---|
| `*5` | Every 5 seconds. |
| `30` | At 30 seconds past every minute. |
| `*5:00` | Every 5 minutes. |
| `3:00:00` | Daily at 3 am, by your computer's clock. |
| `*10` | Every multiple of 10 (10, 20, 30...). |
| `+5` | Once, in 5 seconds. The alarm deletes itself. |
| `-30:00` | Every 30 minutes of connection time, and only while connected. |
| `*0.501` | About twice a second. A repeating alarm cannot fire more often than every half second. |

Seconds can have decimals. One-time alarms have no limit on how short they are.

Variables and functions in a time pattern are worked out once, when the alarm is created:

```
#ALARM {+@wait} {#SHOW done}
```

uses whatever `@wait` holds at that moment. To change the time later, run `#ALARM id {newtime}` with the alarm's id, or
change the **Time** field.

### Name and control an alarm

Give an alarm an id as the first argument and you can change it or pause it:

```
#ALARM autosave {-30:00} {save}
#ALARM autosave {-10:00}
```

[[#SUSPEND]] and [[#RESUME]] pause and restart an alarm, and [[%alarm]] reads or changes how long is left. `#ALARM` with
no arguments lists your alarms. To wait inside a script without an alarm, use [[#WAIT]].

### Examples

Drink a potion 20 seconds after a spell wears off, once:

```
#TRIGGER {^Your armor spell fades} {#ALARM {+20} {quaff potion}}
```

Keep a character from idling out:

```
#ALARM {*5:00} {look}
```

Remind yourself every connection hour:

```
#ALARM {-60:00} {#SAY One hour online}
```

## The tick timer

Many MUDs have a tick: a heal, a day change, a spawn. The tick timer counts down to it.

### Start and set it

| Command | Effect |
|---|---|
| [[#TIMER]] `1` | Starts the timer. `#TIMER 0` stops it, and `#TIMER` alone toggles. |
| [[#TSET]] `60` | Sets the length of the tick, in seconds. |
| [[#TSET]] | With no value, tells the timer a tick has just arrived. The time since the last `#TSET` becomes the length, if it is between 1 second and an hour. |
| [[#TZERO]] | Restarts the countdown. |
| [[#T?]] | Shows the seconds left. `%tick` gives the same to scripts. |

The menu **Actions › Tick Timer…** opens the tick timer's preferences (**Preferences › Scripting › Tick timer**), and
**Actions › Sync Timer** does the same as `#TSET` with no value. The status bar shows the countdown ("Tick 23") when "Show tick timer" is on in **Preferences › User Interface ›
Command line** (it is off by default), and the connection timer beside it.

The best way to teach the timer is a trigger on the MUD's own tick message. The timer then corrects itself every tick:

```
#TIMER 1
#TRIGGER {^You feel a surge of energy} {#TSET}
```

### Before the tick

Five seconds before the tick, azMUD shows `TICK IN 5 SECONDS.`. Triggers can match that line, and the `onTickWarning` event
is raised at the same moment. When the tick itself arrives, `onTick` is raised. You can also set a script and the warning
time with `#TIMER`:

```
#TIMER 1 {#SAY Tick soon} 1 10
```

This starts the timer and, 10 seconds before each tick, says `Tick soon` and shows the message. The arguments after the
state are the commands, whether to show the message (`0` hides it) and the margin in seconds (at least 1).

React with an event:

```
#EVENT onTickWarning {#SAY Heal now}
#EVENT onTick {#ADD ticks 1}
```

See [events](events.md) for the event handlers.

---
summary: Reads or changes a preference by its name, returning the previous value.
syntax:
  - "%pref(name [, value])"
categories: [Settings, System]
related: ["#DEFAULT", "%getglobal", "%setglobal"]
---

`%pref` reads or sets one of the client's preferences by name. It is an advanced function: it reaches settings that
you would normally change in the Preferences window, so use it with care.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The preference's name, for example `Clock`, `HistoryNum` or `TickTime`. The case does not matter. |
| `value` | Optional. The new value. Without it, the preference is only read. |

## Details

- Returns the value the preference has **after** the call. When you set a value, the result is therefore the new one, or
  the old one if the value was refused. Read `%pref(name)` first if you need the old value.
- Preferences the Preferences window has are read and changed there, so a new value takes effect at once. A value that
  is not valid for the preference changes nothing. A preference of the application as a whole is changed for every
  session; any other is kept with the current session and applied again when it opens.
- The special-character preferences (`iComChar`, `iSepChar`, `iVarChar`, `iParamChar`, `iMoveChar`, `iQuoteChar`, `iClassChar`,
  `iHistChar`, `iFocusChar`, `iMapDirChar`, `iDBChar`), the tick timer (`TickOn`, `TickTime`, `TickMargin`, `TickCommand`,
  `TickMess`), word wrap (`WordWrap`, `AutoWrap`, `WrapCol`), `HistoryNum`, `DoParse` and `zMUDCompat` are always
  available.
- Any other name is only stored with the session under that name and read back. It does not change how azMUD behaves.
  Many names come from zMUD and have no use in cMUD or azMUD.
- Yes/no preferences are 1 and 0.
- The special-character preferences are character codes: `%pref(iClassChar)` is 47, the code of `/`.

## Examples

```
#CALL %pref(clock, 0)
```
Turns the clock off.

```
#SHOW %pref(HistoryNum)
```
Shows how many commands the command history keeps.

```
#VAR old %pref(TickTime)
#CALL %pref(TickTime, 60)
```
Keeps the old tick time, then sets it to 60 seconds.

## Differences from cMUD

- The names are cMUD's. A name azMUD has no setting for is stored and read back, but does nothing.

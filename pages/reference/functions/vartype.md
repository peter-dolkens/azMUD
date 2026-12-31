---
summary: Returns the type of a variable, and can change it.
syntax:
  - "%vartype(variable [, type])"
categories: [Variables, Conversion]
related: ["#VAR", "%isnumber", "%isfloat", "%int", "%float", "%string"]
---

Variables in zScript have a type that decides how a value is handled: a whole number, text that is expanded when it is used,
a list and so on. Most of the time the type follows from what you store. `%vartype` shows it and lets you force a
different one.

## Parameters

| Parameter | Description |
|---|---|
| `variable` | The name of the variable, **without** the `@` (`a`, or `$a` for a local variable). |
| `type` | Optional. The type to change the variable to: its number or its name. |

The types:

| Number | Name | Type |
|---|---|---|
| 0 | `auto` | The type follows the value. |
| 1 | `integer` | Integer. |
| 2 | `string` | Expanded string, such as `{@a+1}`. |
| 3 | `literal` | Literal string, such as `"@a+1"`. |
| 4 | `stringlist` | String list. |
| 5 | `record` | Database variable (a record). |
| 6 | `array` | Array. |
| 7 | `float` | Floating point number. |
| 8 | `com` | Object reference, such as the result of `%sql` or `%url`. |

## Details

- Returns the **name** of the type, such as `integer`. It is the type the variable had **before** the call, so when you
  change it the function returns the old type.
- Returns an empty value when there is no such variable.
- An unknown type sets the variable back to Auto.
- How you assign decides the type: `b = @a+1` is Auto, `b = "@a+1"` is a literal string and `b = {@a+1}` is an expanded
  string. Variables that hold JSON or an expression report `record` and `string`.

## Examples

```
a = 1
#CALL %vartype(a, 7)
#SHOW (@a / 2)
```
Makes `a` a floating point number, so the result is `0.5`.

```
#SHOW %vartype(b)
```
Shows the name of `b`'s type, such as `auto`.

## Differences from cMUD

- None.

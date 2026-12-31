---
summary: "Sends the look command and reloads the current room's name, description and exits from the answer."
syntax:
  - "#LOOK [command]"
categories: [Automapper]
related: ["#FIND", "#FINDLIKE", "#MAKEROOM", "#TAG", "#NOMAP"]
---

`#LOOK` is for fixing a room on the map. It sends the MUD's look command, and the mapper copies the name, description and
exits that come back into the room it thinks you are in.

## Parameters

| Parameter | Description |
|---|---|
| `command` | Optional. The command to send. Without it, the map's look command is used. |

## Details

- Exits the MUD lists are added. An unexplored exit the MUD does not list is removed, and links to other rooms stay. When
  the MUD lists no exits at all, as in a dark room, none are removed.
- It needs a map. Without one, a warning says so.
- To find which room you are in rather than fix the one you are in, use [[#FIND]] with no arguments, or [[#FINDLIKE]]
  if the MUD's descriptions change.

## Examples

```
#LOOK
```
Re-reads the current room.

---
summary: "Finds the room on the map that is most like the one you are in, when the text does not match exactly."
syntax:
  - "#FINDLIKE"
categories: [Automapper]
related: ["#FIND", "#LOOK", "#TELEPORT", "#NODIR"]
---

`#FINDLIKE` works out where you are on a MUD that sends no room numbers and changes its descriptions with the weather, the
time of day or an event. [[#FIND]] needs a room whose text matches exactly. `#FINDLIKE` tries that first, and if no room
matches it takes the one that is most like what the MUD shows.

It is azMUD's own command. **Actions › Find Likely Location on MUD** in the map window does the same.

## Details

- It sends the MUD's look command and compares the answer with every room on the map: its sentences, its exits, the
  directions the text names, and the rooms you walked through just before. Lines in front of the room, such as chat, do
  not matter.
- **It is a guess.** The more rooms you have just walked through, the better it is. The status bar names the room it chose
  and says when several rooms are as much like it. It then takes the one nearest to where the map had you.
- In Follow mode the marker moves to the room. In Map mode azMUD asks first, because new rooms would be linked to the
  wrong place if the guess is wrong.
- If you move before the search is done, its result is not used.
- If no room is enough like the one you are in, your position stays as it is.
- Moves still waiting in the queue are dropped.
- It needs a map, and the mapper in Follow or Map mode. The name cannot be shortened: `#FIN` is [[#FIND]].
- On a big map the first search takes about a quarter of a second, and later ones less. You can go on typing meanwhile.

## Examples

```
#FINDLIKE
```
Finds the room most like the one you are in.

```
#ALIAS lost {#FINDLIKE}
```
Type `lost` when the map has lost you.

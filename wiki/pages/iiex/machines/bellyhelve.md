---
stages:
  forming-bellyhelve:
    - Standards
    - Cam ring
    - Helve
    - Prop
    - Anvil
    - Faces
---

The belly helve is a cast iron hammer that the line shaft lifts and lets fall. It beats puddled balls into blooms, welds piles of blooms into ingots, rods and plates, and breaks pigs. Once it runs it works alone: you only lay the work on.

:::before
- The belly helve diagram, and a vice bench to make the stock and to work the castings.
- The floor flask, and the long flask with its cope.
- A vanilla anvil for the helve lifter, the prop post, the hammer face and the hammer pad.
- A line shaft that a breast wheel turns.
- A wrench and a hammer for the stages.
- Hot puddled balls, or pigs to break.

The helve lies across the shaft, one block wide and four long. Its stock sits in a pit one block deep, two blocks from the shaft, and the shaft runs just above the floor. The cam ring takes the place of one block of the shaft, so leave that block of the line open.

The cams lift only when the shaft turns the right way. On a straight line, stand at the breast wheel and look along the shaft: the pit goes on the right side.
:::

:::build
Stand on the pit's side of the line, look at the shaft and set the block in the pit. The rest is paid on the block. Once the cam ring is in, the line runs through the helve, and the next shaft joins on its other side.
:::

:::run
1. **Knock the prop out.** A new helve is held up by its prop. Right click the handle of the prop. The helve strikes three blows to every turn of the shaft.

   > Belly helve
   >
   > :msg[bellyhelve-info-working]{0=60 1=1.53}
2. **Lay the work on.** Right click the anvil with one hot piece. A ball or a pile has to be at 750 C or more. A pig may be cold.
3. **Let it work.** Nobody has to stand by. The block info shows how hot the piece is and how far it is worked. A finished ball or pile drops off the anvil by itself, still hot.
4. **Pile the blooms.** The anvil takes no single bloom. Lay blooms together in the hand grid, heat the pile and lay it on the anvil.
5. **Stop it.** Right click the prop's handle again. A working helve loads the line whether or not anything lies on the anvil, so set the prop when you have no more work for it.

| You lay on | You get |
|---|---|
| Puddled ball | 1 iron shingled bloom |
| Two blooms side by side | 1 iron ingot |
| Two blooms one above the other | 1 iron rod |
| Four blooms | 1 iron plate |
| Pig | 3 pig iron chunks |

The ingot, the rod and the plate are No. 2 iron. To take work off early, right click the anvil with an empty hand. A ball or a pile comes back as you laid it, and the blows it has had are lost. A pig that is already breaking comes off as chunks.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where it would go. Step aside.

### No blow lands

- :msg[game:ingameerror-iiex-bellyhelve-backward] You can also put a pair of line gears between two shafts, which reverses the turn.
- :msg[bellyhelve-info-propped] Knock the prop out.
- :msg[bellyhelve-info-still] The shaft stands. Open the sluice of the breast wheel, or look for a gap in the line.
- :msg[bellyhelve-info-riding] The shaft runs over 40 turns a minute. Close the sluice a quarter, or gear the line down.
- :msg[bellyhelve-info-stalled] The line is too weak. Open the sluice further, or take another machine off the line.

### The anvil takes no work

- :msg[game:ingameerror-iiex-pad-cold]{0=640 1=750} Heat the piece and lay it on again.
- :msg[game:ingameerror-iiex-pad-lonebloom] Two or four blooms make a pile.
- :msg[game:ingameerror-iiex-pad-full] One piece lies on the anvil at a time.

### The blows change nothing

- :msg[bellyhelve-info-pad-cold] The piece has cooled on the anvil. Take it off with an empty hand, heat it and lay it back.
:::

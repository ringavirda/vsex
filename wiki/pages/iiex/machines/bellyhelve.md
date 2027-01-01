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

The belly helve is a cast iron hammer that your line shaft lifts and drops. It beats puddled balls into blooms, welds piles of blooms into ingots, rods and plates, and breaks pigs. Once it's running it works by itself, and you only have to lay the work on it.

:::before
- The belly helve diagram, and a vice bench to make the stock and finish the castings
- The floor flask, and the long flask with its cope
- A vanilla anvil, to smith the helve lifter, the prop post, the hammer face and the hammer pad
- A line shaft turned by a breast wheel
- A wrench and a hammer for the stages
- Hot puddled balls, or pigs to break

The helve lies across the shaft. It's one block wide and four long. Its stock sits in a pit one block deep, two blocks from the shaft, and the shaft runs just above the floor. The cam ring takes the place of one block of the shaft, so leave that block of the line open.

The cams that lift the hammer only work if the shaft turns the right way. On a straight line, stand at the breast wheel and look along the shaft. The pit belongs on the right side.
:::

:::build
Stand on the pit's side of the line, look at the shaft and place the block in the pit. You add everything else to the block in stages. Once the cam ring is in, the line runs on through the helve, and you can join the next shaft on its other side.
:::

:::run
1. **Knock the prop out.** A prop holds up the hammer of a new helve. Right click the handle of the prop to knock it out. The helve then strikes three times for every turn of the shaft.

   > Belly helve
   >
   > :msg[bellyhelve-info-working]{0=60 1=1530}
2. **Lay the work on.** Right click the anvil with one hot piece. A ball or a pile has to be at 750 C or more. A pig can be cold.
3. **Let it work.** You don't have to stay. The block info shows how hot the piece is and how far along it is. A finished ball or pile drops off the anvil by itself, still hot.
4. **Pile the blooms.** The anvil doesn't take a single bloom. Put blooms together in the hand grid, heat the pile and lay it on the anvil.
5. **Stop it.** Right click the prop's handle again. A running helve takes power from the line even when nothing is on the anvil, so put the prop back when you have no more work for it.

| You lay on | You get |
|---|---|
| Puddled ball | 1 iron shingled bloom |
| Two blooms side by side | 1 iron ingot |
| Two blooms one above the other | 1 iron rod |
| Four blooms | 1 iron plate |
| Pig | 3 pig iron chunks |

The ingot, the rod and the plate are No. 2 iron. Under a vanilla helve hammer, the same piles only give No. 1 iron.

To take work off early, right click the anvil with an empty hand. You get a ball or a pile back as you laid it, but you lose the blows it has had. A pig that has started to break comes off as chunks.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.

### No blow lands

- :msg[game:ingameerror-iiex-bellyhelve-backward] The shaft turns the wrong way for the helve. You can put a pair of line gears between two shafts, which reverses the turn.
- :msg[bellyhelve-info-propped] Knock the prop out.
- :msg[bellyhelve-info-still] The shaft isn't turning. Open the sluice of the breast wheel, or look for a gap in the line.
- :msg[bellyhelve-info-riding] The shaft turns faster than 40 times a minute, so the hammer never lands. Straight from a breast wheel, the helve slows the shaft down by itself within a few turns. If the line is geared up and stays too fast, gear it down.
- :msg[bellyhelve-info-stalled] The line is too weak. Open the sluice further, or take another machine off the line.

### The anvil takes no work

- :msg[game:ingameerror-iiex-pad-cold]{0=640 1=750} Heat the piece and lay it on again.
- :msg[game:ingameerror-iiex-pad-lonebloom] Put two or four blooms together to make a pile.
- :msg[game:ingameerror-iiex-pad-full] The anvil only holds one piece at a time.

### The blows change nothing

- :msg[bellyhelve-info-pad-cold] The piece has cooled on the anvil. Take it off with an empty hand, heat it and lay it back.
:::

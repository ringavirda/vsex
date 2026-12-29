---
stages:
  crafting-workbench:
    - Top
    - Leg vice, optional
---

Here your drawings become iron and wood. Put a diagram in, lay out the materials and work them with your own tools. Fit a leg vice later, and the same bench files and drills your castings until they fit.

The [Bagge Blowing Machine](/current/bbm/machines/blower/), a separate mod that needs this one, has patterns cut and parts fitted at this bench too.

:::build
Craft the frame in the hand grid and place it. It stands two blocks long. With the top on, the bench is ready.

The leg vice can wait until you have castings to work. Smith its parts from iron, one ingot each: a fixed leg, a hinged leg, two jaws, a spring and a screw blank. Cut the thread on the blank with a screw plate in your main hand and the blank in the off hand. Put them together in the hand grid with an iron rod, iron nails and strips and :item[iiex:bolt]:

::grid{recipe=legvice}

Then right click the finished bench with the vice in hand.
:::

:::run
### Make a part from a diagram

::pic{name=window-vicebench.webp window alt="The Vice bench window with the riveted tuyere chosen: the diagram, what it makes, the materials laid in the grid, the result and the work step with its tool"}

1. **Put the diagram in.** Right click the bench to open it and choose a part from the list.

   > Window
   >
   > :msg[workbench-choose]
2. **Lay the materials.** The grid shows a faint shadow of every item. Lay each item on its shadow.

   > Window
   >
   > :msg[workbench-worked]
3. **Work it.** Close the window, take the tool and hold right click on the bench until the step is done. The bench then names the next step and its tool. You may let go and come back: the strokes you made are kept. With a wrong tool nothing is lost: the bench tells you which one this step needs.
4. **Take it.** A part with one step goes straight into your inventory. A part with several steps waits in the Finished work slot of the window.

### Work a casting

1. **Set it in the vice.** Right click the vice with the casting in hand, and the jaws close on it. A big casting goes on the bench top instead: take the diagram and everything else out of the bench first, then right click the top.

   > Over the hotbar
   >
   > :msg[workbench-top-notvice]
2. **Say what it becomes.** Some castings can become two different parts. The bench asks you which one before it takes the casting.

   > Window
   >
   > :msg[workbench-pick-route]
3. **Work it step by step.** Hold the tool the bench names and hold right click on the piece. Look at the bench to see how far you are. The tools are a file, a scraper, calipers, a ratchet brace, a screw plate, and a chisel with a hammer in the off hand.
4. **Take it.** Click the finished part with an empty hand. The metal the tools took off comes with it.

You can take a casting out half worked. It remembers its steps and what it was going to become, and goes on from there when you put it back.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal stand where the bench or its next part would go. Step aside.

### The bench does not work

- :msg[workbench-outputfull] Open the bench and empty the Finished work slot.
- :msg[workbench-onekind-brick] The grid mixes two kinds of brick. Lay one kind only.
- :msg[workbench-viceheld] Take the casting out of the vice with an empty hand.

### The casting does not go on

- :msg[workbench-top-grid] Clear the grid.
- :msg[workbench-top-diagram] Take the diagram out.
- :msg[workbench-top-loaded] Take the last piece with an empty hand.
- :msg[workbench-top-room] A long piece hangs over the ends of the bench. Clear the blocks round it.

### The vice does not go on

- :msg[game:ingameerror-iiex-workbench-viceblocked] A block stands in one of those three places.
- :msg[workbench-top-vicefit] Take the piece, then fit the vice.
:::

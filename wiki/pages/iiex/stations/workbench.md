---
stages:
  crafting-workbench:
    - Top
    - Leg vice, optional
---

At the vice bench you turn your diagrams into real parts. Put a diagram in, lay out the materials and work them with your own tools. Later you can add a leg vice, and then you can also file and drill your castings here until they fit.

The [Bagge Blowing Machine](/current/bbm/machines/blower/) is a separate mod that needs this one. You cut its patterns and finish its parts at this bench too.

:::build
Craft the frame in the hand grid and place it. It's two blocks long. Once you've added the top, you can use the bench.

You don't need the leg vice until you have castings to work on. Smith its parts from one iron ingot each: a fixed leg, a hinged leg, two jaws, a spring and a screw blank. To cut the thread on the blank, hold a screw plate in your main hand and the blank in your off hand, then hold right click. Put the parts together in the hand grid with an iron rod, iron nails and strips and :item[iiex:bolt]:

::grid{recipe=legvice}

Then right click the finished bench with the vice in your hand. It needs three free blocks: the one above the bench, the one in front of the vice, and the one above that.

Cutting the thread takes about eight seconds and wears the screw plate by 4 points.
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
3. **Work it.** Close the window, take the tool and hold right click on the bench until the step is done. The bench then names the next step and its tool. You can let go and come back later, because the bench keeps the work you've done. Using the wrong tool does no harm. The bench just tells you which one it should be.

   If the window shows no tool for the part, you don't have to work it, and you can just press Craft. That's how you make brick parts such as molten canal pieces, the brick bedding floor and the breast wheel.
4. **Take it.** A part with one step goes straight into your inventory. A part with several steps waits in the Finished work slot of the window.

### Work a casting

1. **Put it in the vice.** Right click the vice with the casting in your hand, and the jaws close on it. If the casting is too big for the vice, put it on top of the bench instead. Take the diagram and everything else out of the bench first, then right click the top.

   > Over the hotbar
   >
   > :msg[workbench-top-notvice]
2. **Choose what to make.** You can make some castings into two different parts. The bench has you choose which one before it takes the casting.

   > Window
   >
   > :msg[workbench-pick-route]
3. **Work it step by step.** Take the tool that the bench names and hold right click on the piece. Look at the bench to see how far along you are. The tools are a file, a scraper, calipers, a ratchet brace, a screw plate, and a chisel with a hammer in your off hand.
4. **Take it.** Click the finished part with an empty hand. You also get the metal that the tools took off.

You can take a casting out when it's only half done. It remembers its steps and what you were making, and you carry on from there when you put it back.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.

### The bench does not work

- :msg[workbench-busy] Only one player can work at a bench at a time. Once the other player lets go of the button, the bench is free again.
- :msg[workbench-outputfull] Open the bench and empty the Finished work slot.
- :msg[workbench-onekind-brick] There are two kinds of brick in the grid. Use only one kind.
- :msg[workbench-viceheld] There's a casting in the vice. Take it out with an empty hand.

### The casting does not go on

- :msg[workbench-top-grid] Clear the grid.
- :msg[workbench-top-diagram] Take the diagram out.
- :msg[workbench-top-loaded] Take the last piece off with an empty hand.
- :msg[workbench-top-room] A long piece sticks out over the ends of the bench. Clear the blocks round it.

### The vice does not go on

- :msg[game:ingameerror-iiex-workbench-viceblocked] There's a block in one of those three places.
- :msg[workbench-top-vicefit] There's still a piece on the bench. Take it off, then fit the vice.
:::

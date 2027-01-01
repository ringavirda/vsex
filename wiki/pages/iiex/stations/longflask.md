---
stages:
  casting-longflask:
    - Sand
    - Cross bars
    - First side
    - Second side
    - First end
    - Second end
    - Cope, optional
    - Bolts and rods of the cope
---

The long flask is for your biggest castings: machine beds, frames and wheel parts. It's an iron box in the ground, five blocks long. The lower box is called the drag. Later you can add a hinged lid, called the cope, for parts that are shaped on both sides.

The [Bagge Blowing Machine](/current/bbm/machines/blower/) is a separate mod that needs this one. You cast some of its parts in this flask too.

:::before
- The flask diagram, which has the patterns of both the drag and the cope, 1 sand and green sand
- The parts of the drag, which you cast in the floor flask
- For the cope, its own castings. You cast its two hinge side halves and its staple side in the long flask itself, once the drag is standing
:::

### What to cast

You need 16 castings and 4770 units of cast iron for the drag. All of them come from the floor flask, one to a pour.

| Casting of the drag | Units each | You need |
|---|---|---|
| Side section | 358 | 6 |
| Left corner | 409 | 2 |
| Right corner | 409 | 2 |
| North end | 367 | 1 |
| South end, notched for the pouring box | 367 | 1 |
| Cross bar | 63 | 4 |

You also need 4 bundles of bolts and nuts, one for each side and one for each end.

The cope takes another 15 castings and 4430 units, and 1 bundle of bolts and nuts and 4 iron rods to hang it.

| Casting of the cope | Units each | You need | Where you cast it |
|---|---|---|---|
| East side half, with the hinge | 607 | 2 | Long flask, 2 to a pour |
| West side half and staple half | 1222 | 1 | Long flask, 1 to a pour |
| Plain side | 320 | 2 | Floor flask, 2 to a pour |
| North end | 490 | 1 | Floor flask, 1 to a pour |
| South end | 340 | 1 | Floor flask, 1 to a pour |
| Cross bar | 123 | 4 | Floor flask, 4 to a pour |
| Hinge leaf | 12 | 2 | Floor flask, 2 to a pour |
| Anchor plate | 4 | 2 | Floor flask, 2 to a pour |

:::build
Dig a pit two blocks by five and one deep, with solid ground below and a solid block along every side. The canal takes the place of a block in one of the short sides. Stand at that end when you lay the flask. With the diagram in your main hand and the sand in your off hand, right click the floor of the pit. If you use the cope later, metal can only come in at this end.

Once both ends are on, you can cast every part that doesn't need the cope. Add the cope when you need it. As you stand at the canal, it folds back to the right, so keep a strip five blocks long and two high clear there, and also the space over the flask.
:::

:::run
### Cast in the open drag

1. **Ram, press and pour.** This works in the same way as with the small flask. Press the pattern once for each piece you want. You can pour from a canal, a ladle or a crucible, at both ends at once. With a ladle or a crucible you can also pour onto a pressed piece. If you've already added the cope, leave it open.
2. **Shake it out.** When the metal has set, right click with an empty hand.

### Cast under the cope

1. **Press the pattern.** Ram the drag with green sand first. If the part has a core, set the dry core now.

   > Flask
   >
   > :msg[iiex:longflask-cope-bedded]{0=1 1=1}
2. **Close the cope.** Right click it with an empty hand.
3. **Ram the cope.** Right click it with green sand. You use this sand up, so you need one more for each cast under the cope.
4. **Drive the wedges.** The wedges hold the cope down. Right click both cramps with a hammer to drive them in.

   > Flask
   >
   > :msg[iiex:longflask-cope-ready]
5. **Pour.** The metal goes in at the end where you stood when you laid the flask. If you use a ladle or a crucible, pour into the pouring box there.
6. **Open it.** Let the metal cool to about 350 C. Knock out both wedges with the hammer, lift the cope with an empty hand and shake the casting out.
:::

:::wrong
- :msg[game:placefailure-entityintersecting] You or an animal is standing in the way. Step aside.

### The cope does not go on

- :msg[game:ingameerror-iiex-longflask-copeblocked] Clear the strip beside the flask and the space over it.

### The pattern does not go in, or the cope does not close

- :msg[game:ingameerror-iiex-longflask-needscope] This part is shaped on both sides. Build the cope first.
- :msg[game:ingameerror-iiex-longflask-copeclosed] Right click the cope with an empty hand to lift it.
- :msg[game:ingameerror-iiex-longflask-coreclosed] Lift the cope, set the core and close it again.
- :msg[game:ingameerror-iiex-longflask-openwork] You don't need the cope for this part. Leave it open and pour.
- :msg[game:ingameerror-iiex-longflask-nopattern] Ram the drag and press the pattern first.

### The metal does not come in, or is lost

- :msg[iiex:longflask-cope-unrammed] You haven't packed the cope with green sand yet. The flask doesn't take any metal until you do.
- :msg[iiex:longflask-cope-runout] A wedge was missing when the metal came in. Drive in both before you open the tap.

### The casting does not come out

- :msg[game:ingameerror-iiex-longflask-unwedgehot] The metal is still too hot. Under the cope it has to cool further than in the open drag.
- :msg[game:ingameerror-iiex-longflask-wedged] There are two cramps. Knock the wedges out of both.
- :msg[game:ingameerror-iiex-longflask-liftfirst] Right click the cope with an empty hand to lift it.
:::

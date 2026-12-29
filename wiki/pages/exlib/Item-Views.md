# Item Views

An item or block is drawn in three places the game does not compute for you: the inventory slot
(`guiTransform`), the seraph's hand (`tpHandTransform`) and the ground (`groundTransform`). A stack
of items left at the game's defaults for those shows a 40-voxel rod sticking out of the slot, a
spear held by its tip, or a plate standing on edge. exlib computes the three transforms and the held
animations from the item's drawn shape, so a mod that sets none of them gets views that match
the vanilla item of the same kind.

## The default

At the end of asset loading, exlib looks at every item and block whose mod lists `exlib` in its
dependencies. For each one:

- A transform equal to the game's default for its type is replaced by the computed one. A transform
  the item authors is kept.
- A held animation that is absent is filled: a longtool that is not a long item takes the spear's idle and hit animations,
  a bulky item, a long item and every block the two-handed carry. The game's own animations stay on other items.
- A shape that does not load leaves the item as it is and logs a warning with the item's code and
  the shape.
- On the client, an animation an item names that the player's entity type does not map, through its
  animation list, to a clip of its shape is logged once as a warning naming the animation and the items. The
  game's default animations (`helditemready`, `breakhand`, `interactstatic`, `heldblockready`,
  `twohandplaceblock`) are not warned. The hands then stay at their idle layers.

Items and blocks of the `game` domain and of mods that do not depend on exlib are not touched. An
item with no shape, drawn from a texture alone, keeps the game's defaults.

## The declarative form

`attributes.itemViews` carries the kind, the working end and the slot rotation:

```json
"attributes": { "itemViews": { "kind": "bar", "tip": "+y", "guiRotation": [0, 90, 0] } }
```

`kind` is the lower-case name of an `ItemViewKind` and overrides the one the drawn box gives.
`kind: "none"` skips the load pass for that item and leaves its transforms to the game. `tip` is a
sign and an axis letter in the shape's frame (`"+y"`, `"-x"`); without it a longtool or tool takes
the working end the drawn elements give, and a lump, bar, plate or bulk is laid out unoriented. A declared tip holds an item of the lump, bulk, bar and plate kinds by the
other end, the working end up and out of the fist at the angle the game's iron knife is held, in one hand
with the game's default clip (a bulk item gives up its two-hand clip); a tipped lump is held at true size, scale 1.0, as the game's hammer and knife are; a longtool and a carried tool keep their own hold and take the tip only to choose the
working end. A tipped item is boxed along its shape's own axes, not the tilted frame of least volume, so a
cranked or bent shape keeps the frame its tip names. The slot and ground views of a lump, bar, plate or bulk are the same with or without a tip.

`guiRotation` is the slot rotation in degrees about x, y and z. The slot view takes it as written and
computes its origin and, for every kind but a longtool, its scale for it, so the rotated drawing fills the
slot as the kind's own does; a longtool keeps the spear's close-up scale whatever the rotation; the
hand and ground views are as without it, and a `guiTransform` the item authors still wins. A value
that is not an array of three numbers leaves the item at the game's views and is logged as an error.
A `pile` ignores `guiRotation` and `tip`: its slot keeps the nails' rotation.
It applies to blocks the same way: a cube takes the rotation at the game's scale, and a partial or
multicell block takes its slot scale for it.

`grips` is `{ "right": [x, y, z], "left": [x, y, z] }`, the two points of the item's shape, in voxels, that the
hands hold. An item whose idle clip puts the left hand on it declares both, and the view gate G17 `hand.left`
reads the distance from its left grip to the left hand in that clip, at most half a voxel. A value that is not
an object with two arrays of three numbers leaves the item at the game's views and is logged as an error.

`grip` is `[x, y, z]`, the point of a tipped lump, bar, plate or bulk item's shape, in voxels, that the right hand
closes on, for a handle that does not run along the working end, such as a cranked trowel. The item is held by
that point, and of the two axes across the working end the one along which the point lies farther off the box
centre points up out of the fist, as the back of the game's knife does. The view gate G14 `hand.tip` reads the
distance from the declared grip to the hand, at most half a voxel. A value that is not an array of three numbers
leaves the item at the game's views and is logged as an error. A longtool, a tool and an item held in one of the long
carries ignore it.

`held` is `"hidden"` for a collectible that shows nothing in the hand: a course of bricks, which in the world
is a pile and not something a player carries, a block of more than one cell, an item that drawn in the hand would
cover more than 8.5 % of the screen or 8 % of the field round the crosshair, and a machine's frame, standard, bed or
sole at any size. A casting and the part machined from it are hidden together. Its slot and ground views are those of its kind. Its
third-person, first-person and off-hand transforms scale the drawing to nothing, it names no idle or ready
clip, so the player's arms take the empty-hand pose, and a `heldRightTpIdleAnimation` or hand transform it
authors is replaced. Any other value leaves the item at the game's views and is logged as an error naming it. The view
gate G18 `hand.hidden` checks a hidden collectible in third and first person in place of the hand gates.

In code, `ExItemDef.Views(kind, tip, guiRotation, grips)` and `ExBlockDef.Views(kind, guiRotation)` write it,
`ExItemDef.HandGrip(point)` writes the grip, and `ExItemDef.HiddenInHand()` and `ExBlockDef.HiddenInHand()` write the hold, in either order with `Views`:

```csharp
ExItemDef.Create(domain, "rabble").Shape($"{domain}:item/rabble").Views(ItemViewKind.Longtool, "+y");
ExBlockDef.Create(domain, "brickbed").Shape($"{domain}:block/brickbed").HiddenInHand();
```

## The explicit API

`ItemViews.Compute(api, collectible)` returns the `ItemViewSet` the load pass would write: the kind,
the slot, hand and ground transforms, the held clips, the drawn box, the grip and `Hidden`, whether the
collectible declares the hidden hold (its hand transform then has scale 0 and its clips are null). It returns null
for an item that declares `none`, has no drawn box, or declares a kind of the other family.
`ItemViews.Compute(api, shape, kind, tip, guiRotation)` computes it for a composite shape and a kind with no
collectible. The existing `GuiTransform`, `TpHandTransform` and `GroundTransform` setters stay the
way to author a view by hand.

## Tongs

The load pass also gives every collectible it covers the game's tongs transforms (`onTongTransform`,
`onMetalTongTransform` and `tongOpening`), so a hot piece sits between the jaws. A collectible that states a
tongs transform of its own keeps it. A work item, and a piece that draws a game piece's shape, take that game
piece's transforms; a piece held as nothing draws nothing in tongs. Any other piece is laid by its drawn box:
the jaws close across its thinnest side, a piece up to ten voxels long stands across them, a longer one or a
rod at least four times as long as it is wide lies along them, gripped at the near end, and a block or a
chunky piece keeps the way up its shape has. A piece is drawn at most seven voxels across its middle side and
32 long.

A piece held on one of the long carries gives that carry up while it is hotter than the game lets a hand touch and
the left hand holds tongs; cold, or without tongs, it is carried as before.

A collectible that draws a mesh made at run time passes the pose of that mesh from `OnBeforeRender`:

```csharp
TongPose? pose = TongViews.PoseOf(mesh); // once, when the mesh is made
TongViews.Hold(this, pose);              // every draw; null for the shape's own
```

## The kinds

The drawn box counts only enabled elements with a face whose texture is not `#null`, with element
rotations applied. The first row that matches gives the kind.

| Kind | Chosen when | Views copy |
|---|---|---|
| `workpiece` | the class derives from the game's work item | the vanilla work item, as shipped |
| `longtool` | longest side at least 32 voxels and middle side at most a sixth of it | the iron spear |
| `tool` | the item has a `tool` field | the vanilla item with the same `tool` value |
| `plate` | shortest side at most a third of the middle, and middle at least half the longest | the iron metal plate |
| `bulk` | longest side under three times the middle, middle at least 10 voxels | the iron ingot, carried in both hands |
| `bar` | longest side at least three times the middle | the iron rod |
| `lump` | any other item | the iron ingot |
| `pile` | only `attributes.itemViews.kind: "pile"`; the box never gives it | the game's nails and strips, held past the fist |
| `cube` | a block with every side from 15 to 16.5 voxels | the game's block rotations and scales |
| `multicell` | a block with a side over 16.5 voxels | the block rotations, scaled to a large block's size |
| `partial` | any other block | the block rotations, scaled to a partial block's size |

A `pile` is a heap of small parts. Its hand takes the nails' rotation, origin and scale with the grip at a fixed
fraction of the drawn box; its slot view is top-down at the plate's slot span with the box centred; its ground view
rests the box on the ground at the plate's scale.

A `bar`, `longtool` or `multicell` block whose longest side is over 16 voxels and at least three times its
middle side is held in two hands, level, its long side across the seraph, at its true size: a two-block piece
is two blocks across. It rests on the hands of the carry its length picks, `exlib-longcarry1` (up to 24 voxels),
`exlib-longcarry2` (up to 40) or `exlib-longcarry3`, for its idle, ready and hit clips, and takes `twohandplaceblock`
to place. An item that names its own clips or sets its hand transform keeps them.
Game items keep their kind's hold.

A mod item that draws the same shape as a game item, with no `attributes.itemViews` key, takes that
item's own views. A mod block that draws the same shape as a game block, with no `attributes.itemViews`
key other than `held`, takes that block's own slot, hand and ground transforms, the first game block by
code when several draw the shape; a generic shape under `game:block/basic/` names no twin. A game base ending in `*` matches a mod base in
the same directory that starts with the text before the star, and the hand.up gate allows a twinned block
the twin's own tilt plus 10% where that is above 20 degrees.

# Motion

A block's shape file carries clips, and the game's animator moves the drawing by them. That animator needs a client. When
the server has to know where a moving part stands, or a selection box has to follow it, `ShapeMotion` answers from the
same shape file with no animator: it gives the place an element has at a frame of a clip, as the game draws it.

```csharp
using System.Numerics;
using ExpandedLib.Motion;

ShapeMotion motion = ShapeMotion.From(shape);
Matrix4x4 pose = motion.Pose(MotionState.At("feed", 12.5f), "Carriage");
Vector3 tip = Vector3.Transform(new Vector3(8, 14, 3), pose);
```

`From` reads a `Shape` as its file gives it: the shape is not changed and need not be resolved first. Reading costs more than
posing, so keep the `ShapeMotion` rather than reading the shape again; it never changes, and any thread may ask it.

## What Pose returns

`Pose` returns the transform from the element's rest place to where it stands now, its ancestors' motion included. It is in
voxels (16 to the metre) of the shape's own frame, the block facing north. Give it a point of the element as the shape
draws it at rest, through `Vector3.Transform`, and the result is that point in the moved element.

| Case | Result |
| --- | --- |
| No clip and no offset touches the element or an ancestor | `Matrix4x4.Identity`, exactly |
| The shape has no clip of that code | The clip counts as rest |
| The shape has no element of that name or path, asked for or named by an offset | `ArgumentException` with the name |
| Two elements share the name | The later in file order, the one the game gives the keys to |

Clip codes match in any case; element names match exactly. A clip with no `code` answers to its `name`.

## The state

`MotionState` says what the shape is doing at one moment. `MotionState.At(clip, frame)` is one clip at full weight. The
constructor takes a list of clips and a list of offsets:

```csharp
var state = new MotionState(
  [new MotionClip("feed", 12.5f), new MotionClip("clamp", 4f, Weight: 0.5f)],
  [new MotionOffset("Chuck", new Vector3(angle, 0, 0), Vector3.Zero)]
);
```

- `MotionClip.Frame` may be a fraction. A frame outside the clip wraps round it.
- `MotionClip.Weight` runs from 0, the rest place, to 1, the clip's full pose; a value outside is clamped. Clips add up,
  each by its weight, as animations of the blend mode `Add` do in the game.
- `MotionOffset` adds degrees about x, y and z at the element's rotation origin, and a shift in voxels, on top of the
  clips. Several offsets on one element add up.

## How a frame between keys is read

The rules are the game's:

- Offset, rotation and stretch are keyed apart. Each runs between the keyframes that set it, and a keyframe that sets only
  the others does not interrupt it.
- After its last key a channel runs toward its first key of the next pass. A clip that must stand still at its end needs a
  key on its last frame.
- A clip with `"onAnimationEnd": "Hold"` stays on its last keyframe for its last frame and does not start back toward the
  first.
- A rotation keyed with `rotShortestDistanceX`, `Y` or `Z` turns the shorter way round to the next keyframe of the clip. The game
  does not apply the weight to such a rotation, so it shows whole at any weight.
- An axis a key leaves out while it sets another of the same channel stands at rest: 0 for offset and rotation, 1 for
  stretch. The game's own animator needs all three written, so write them.

## Drawing a machine

The `Motion` block entity behaviour (`BEBehaviorMotion`) draws the moving parts of a block at the pose its own state
gives, with no animator. Declare it on the block and hand it the machine's state from the entity's `Initialize`, on both
sides:

```csharp
_motion = GetBehavior<BEBehaviorMotion>();
_motion.Drive(
  new MotionSetup {
    State = () => MotionState.At("feed", _fraction * 29),
    Values = name => name == "needle" ? _pressure : null,
    Attachments = () => _piece == null ? [] : [new MotionAttachment(_piece) { Element = "Bed" }],
  }
);
```

A clip's frames run from 0 to one less than its count, 29 for a clip of 30, and a frame outside wraps round.

`MotionAttachment.Place` moves a carried mesh before its element's motion. A machine tool's mounted piece turns with
its kind's spindle this way ([Extending processes](Extending-Processes)).

A change of pose needs no call: the functions are asked again each frame a part is seen. Call `Refresh` when what is
drawn changes, such as a tool fitted or an element hidden; a built stage is followed by itself. What is unchanged is
kept, and a clip in play goes on from where it stood.

A part is an element some clip of the shape keys, or one that a `value` or `spin` part of the layout names, or one
listed in `MotionSetup.Sourced`, with everything under it down to the next such element. The rest is the still body,
which the behaviour adds to the chunk mesh in place of the block's own mesh, so the block's `drawtype` has to be `json`
or another whose chunk asks the entity to tesselate.

`MotionSetup.Textures` answers the textures the shape wears in place of the block's own, such as a fitted cutter's
metal or a paid brick: a key that names them and a function that makes the source, or null for the block's. Machines
that answer one key share their meshes. It is asked at each `Refresh`, so call `Refresh` when the answer changes.

```csharp
Textures = () => _metal is { } metal
  ? new MotionTextures(metal, () => new CutterSource(capi.Tesselator.GetTextureSource(Block), metal))
  : null,
```

`MotionSetup.Glow` makes a part glow: it is asked for each part, by its element's path, each frame, and answers a level
from 0 to 255, added in steps of 17, and a colour. An attachment has its own `Glow`. The colour turns the part's light
toward it by the level's share of 255, so it shows less under a bright sky. The still body does not glow: name the
element in `Sourced` to draw it as a part.

A carried or moving work piece states its temperature in `MotionGlow.WorkTempC`. While it glows the part is drawn by
itself, as `HeatShader.Work` draws a piece ([Heat Glow](Heat-Glow)), in place of the level and colour.

```csharp
new MotionAttachment(_piece) {
  Glow = () => new MotionGlow(0) { WorkTempC = _pieceTempC },
}
```

For a piece that is an item stack, keep a `MotionHeat` and hand it the stack. It reads the stack's temperature, which
allocates, only when something has changed, and answers null for a cold piece.

```csharp
private readonly MotionHeat _heat = new();
// ...
new MotionAttachment(_piece) { Glow = () => _heat.Of(Api.World, _slot.Itemstack) }
```

A smithing work item's mesh, as `ItemWorkItem.GenMesh` makes it, is marked `WorkItem`. It is drawn by itself with the
anvil's work item shader, as `HeatShader.BeginWork` draws it, hot or cold, so each voxel keeps its glow-sub and slag
looks as it does on an anvil. `WorkTempC` states its temperature; the level and colour are not read.

```csharp
new MotionAttachment(mesh) {
  WorkItem = true,
  Glow = () => new MotionGlow(0) { WorkTempC = _workTempC },
}
```

The parts and what is carried are drawn without blending, so a see-through face draws whole, or not at all below a
tenth. Body and parts stand turned and offset as the block's shape says.

A part's light is read where its middle stands, at once when it moves to another cell. A light that changes around a
part is taken up in the next frame while the client draws up to 64 parts, and one frame later for each further 64.

`BEBehaviorTurningParts` draws the parts that only turn with an "mpshaft" run through the same renderer, with no
`Motion` behaviour, no shadow and no offset of the shape ([Block-Networks](Block-Networks)).

When the still body changes, as at a construction stage, the behaviour asks for one redraw of the chunk, and the parts
drawn until then stay until the chunk has been given the new body. A change of attachments alone is drawn at once.

`Play(clip, seconds)` runs a clip by itself, for a door or a cover, and `TurnBack(playing, back, seconds)` sends it back
from where it is along a second clip that keys the same swing in the opposite order. The first clip goes at once,
whatever its `easeOut`:

```csharp
_motion.Play("coveropen", 0.5f);
// Clicked shut before it is open.
_motion.TurnBack("coveropen", "coverclosed", 0.5f, hold: false);
```

`Throw(clip, opposite, seconds)` plays a clip and holds it for a door with a clip each way. An opposite caught mid way
turns back from where it stands, as `TurnBack` does; one that had arrived or is not in play leaves `clip` to run from its
start; nothing happens while `clip` is already in play. The two clips must key the same swing in opposite order, which
`ClipLaws.Mirrored` checks ([Testing Harness](Testing-Harness)).

Two clips that swing one element with timings of their own take `Throw(clip, opposite, seconds, element)`: an opposite
in play is taken off and `clip` starts where the element stands nearest to where it was.

`MoveTo(clip, to, seconds)` moves one clip from where it stands to a place in it, 0 to 1, forward or back, and holds it
there, for a lever thrown and taken back on a single clip. `seconds` is what the whole clip takes, first frame to last; 0
shows the place at once, and a clip not in play starts from its first frame.

With `hold: false` a clip is dropped on reaching its end. `easeIn` brings a clip in from the rest place and `easeOut`
takes it off by degrees once it is stopped, or has ended without `hold`, where it then stands; each is the share of
weight gained or lost a second, and 0, the default, is at once. An entity that tesselates its own block, as one that
reshapes it by state does, sets `MotionSetup.OwnBody`: the behaviour then draws the parts and attachments alone, adds
nothing to the chunk and asks for no redraw. `PoseOf(element)` answers where an element stands now, for
whatever the machine draws itself. The behaviour is also the block's `IMotionSource`, so the boxes of a layout's moving
parts follow the same state; on a server the clips started by `Play` are not in it.

# Helpers & Renderers

Writing a machine block for Vintage Story, you meet the same small problems every time. The block
can be placed facing any of four directions, so every port, collision box and particle has to be
turned to match. It draws a custom mesh, which must not be rebuilt each frame and must not leak the
copy it uploaded to the GPU. Its code runs twice, once on the server and once on the client, and
half of what it does belongs to one side only. It reads a click, counts the player's items, writes a
tooltip line, plays a sound. None of that is what your machine is about, and all of it is fiddly
enough to get subtly wrong.

This page is the drawer of small parts that answer those, pulled out of the family mods once each
had written its own. They are static classes and extension methods: nothing to derive from, nothing
to register. Add `using ExpandedLib.Helpers;` and call them. Everything here ships in the base
`ExpandedLib` package except `ExParticles` and `ExSounds`, which live in
`ExpandedLib.Industry.Helpers` and need the [industry package](Installing) referenced too.

## `ExOrientation` - rotation math

A block that can face four ways is usually one definition with a `side` variant group - a variant
group being the game's way of generating a family of blocks from one definition, here
`yourmod:pipe-north`, `-east`, `-south`, `-west`. A placed block reads `Variant["side"]` to learn
which one it is, and everything it does in world space then has to be turned by the same amount:
where its output port is, where its collision boxes sit, which face a particle leaves from. Written
by hand that is a `switch` on the side name in a dozen places, and one of the dozen is always
rotated the wrong way. `ExOrientation` turns the side name into an angle once and rotates offsets,
boxes and facings by it.

```csharp
int angle = ExOrientation.AngleFromSide(Variant["side"]);
BlockPos port = ExOrientation.GlobalPos(Pos, 0, 0, 1, angle);   // one step "north" in the block's own frame
```

```csharp
public static class ExOrientation
{
    public static int AngleFromSide(string? side);                 // north 0, west 90, south 180, east 270
    public static Vec3i RotateOffset(Vec3i off, int angle);        // rotate a structure-local offset (Y untouched)
    public static Vec3i RotateOffset(int x, int y, int z, int angle);
    public static BlockPos GlobalPos(BlockPos origin, int localX, int localY, int localZ, int angle);
    public static Vec3i ReadOffset(JsonObject? node, Vec3i fallback);     // read { x, y, z } from JSON
    public static Vec3d ReadOffsetD(JsonObject? node, Vec3d fallback);    // double-precision (particle anchors)
    public static BlockPos WorldPosFromAttr(BlockPos origin, JsonObject? node, Vec3i fallback, int angle);
    public static Cuboidf[] RotateBoxes(Cuboidf[] boxes, int angle);     // rotate collision/selection boxes around centre
    public static BlockFacing RotateFacing(BlockFacing baseFace, int angle);
    public static void RotateAroundCenter(ref float x, ref float z, int angle, float center = 0.5f);
}
```

`AngleFromSide` is where almost every use starts. `WorldPosFromAttr` saves the most: a block's JSON
attributes name a position in the block's own frame (the cell its power port sits in, say), and this
reads it, rotates it and adds it to the origin in one call - exactly
`origin + RotateOffset(ReadOffset(node), angle)`.

`RotateBoxes` returns copies rather than rotating in place (and returns the input unchanged for
angle 0), so cache what it gives you in a field rather than recomputing it each frame.
`AllowedOrientations`-style lookups should likewise be cached props.

`ExOrientation.SegmentedCode` is for the rarer job of rewriting a code rather than a position. It
splits a block code's path on `-` so a caller can index, rewrite and rejoin one dash-segment at a
time: that is how a multiblock layout finds which segments of a code name an orientation, and
rotates just those to a placed structure's angle while leaving the rest of the code alone.

`ExVariantCodes.WithVariant` and `WithVariants` build the code of a block with some variant groups
set to other states: `block.WithVariant("side", "e")` turns `crafting-workbench-n` into
`crafting-workbench-e`. Vanilla's `CodeWithVariant` and `CodeWithVariants` start from the code's
first dash-segment and would give `crafting-e`, a block that does not exist.
The helpers take each state to be one dash-segment: the stem is the code less one segment per
variant group, so a state holding a dash, such as `light-oak`, cuts into the stem.

## `ExChunkMesh` - an item mesh for the chunk

A block entity that adds an item to its chunk mesh from `OnTesselation` (stock in a fire, a plate on an
anvil) cannot use `tesselator.TesselateItem(item, out mesh)`: that mesh's textures are on the item atlas, the
chunk tesselator draws a face only when its texture lies on the block atlas, and a face on neither pool makes
it throw `RetryTesselationException`, so the chunk is requeued every pass and never drawn. `ExChunkMesh.OfItem(capi,
tesselator, item)` returns the item's own shape, or its voxelized texture, with every texture inserted into the
block atlas, and null when the tesselator gives none. `ExChunkMesh.Textures(capi, collectible, shape)` is the
texture source it tesselates with, for a caller that tesselates a shape of its own. Pass the tesselator
`OnTesselation` receives. An item drawn by a renderer or held in the hand needs none of this.

```csharp
if (ExChunkMesh.OfItem(capi, tesselator, plate) is { } mesh)
  mesher.AddMeshData(mesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0, MeshAngle, 0));
```

## `ExMeshCache` - mesh and mesh-ref cache

A block entity that draws something the blocktype's own shape cannot - a barrel with a visible fill
line, a mold with metal in it - builds its own `MeshData` and uploads it to the GPU as a
`MultiTextureMeshRef`. Both are expensive to build, so both must be cached rather than rebuilt per
frame, and the uploaded ref must be disposed or the video memory is lost. Left alone, every such
block grows its own dictionary and its own disposal loop, and the disposal loop is the part people
forget. `ExMeshCache` is that dictionary written once. `GetOrCreate` caches a plain `MeshData`;
`GetOrCreateRef(capi, group, key, build)` caches the uploaded ref, so the first call for a key
uploads and later calls reuse. Refs are grouped, so `DisposeGroup(api, group)` disposes every ref a
blocktype ever uploaded in one call from `OnUnloaded`. Build the key from everything that changes
the mesh, or two states render as one.

```csharp
renderinfo.ModelRef = ExMeshCache.GetOrCreateRef(
  capi, "moltenBarrelMeshRefs:" + Code, key, () => GenMeshWithContent(capi, metal, fillRatio, glow)
);
```

### `IDrawsShape` - the shape an entity draws

A block entity that tessellates a shape chosen at runtime (a canal piece drawing `slope-5` for a
block whose type carries `slope-1`) implements `IDrawsShape` and returns the shape's location from
`DrawnShape`, as a blocktype's `shape.base` names it. The setup scene dump writes it as the cell's
`shape`, and the scene renderer draws that shape in place of the block's.

## `HeatGlow`, `HeatShape`, `HeatTextures` - how a hot part shows its heat

A block entity that answers the temperature of its parts draws them glowing; see [Heat-Glow](Heat-Glow).

## `ExHighlightSlots` - highlight slot ids

`world.HighlightBlocks` draws a coloured outline over a set of positions - a multiblock's build
outline, a network run traced from a wrench. It takes a slot id, an integer you choose, and a second
call with the same id replaces the first call's highlight. Pick literals by hand and sooner or later
two features pick the same one, each erasing the other with no error to explain it. `Reserve(key)`
hands out an id per key instead: the same id for the same key every time, a fresh one for a new key.
Reserve it once into a static field and nothing else can take it.

```csharp
private static readonly int HighlightSlotId = ExHighlightSlots.Reserve("yourmod:network-highlight");
```

## `ExCoursePreview` - tint the cells a click would change

A tool that acts on the block you aim at is easier to use when the game shows what it will do before
the click. `ExCoursePreview` is that, on the client: given the cells a click would change and the
cells that would refuse it, it tints the first set green and the second red through its own
`ExHighlightSlots` slot. The item calls `Drive` every held tick; the cells are worked out again only
when the selected block or the held item is not the one of the last call, so a steady aim costs a
comparison. The tint comes off when the crosshair leaves every block, when the player switches to
another item and when the player leaves the world.

```csharp
// OnLoaded, client side only
_preview = new ExCoursePreview(capi, "yourmod:preview-" + Code);

// OnHeldIdle
_preview.Drive(
    player, this, player.CurrentBlockSelection,
    sel => (cellsTheClickChanges(sel), cellsThatRefuse(sel)));
```

`course` runs on a recompute only and returns the positions as world cells; either list may be empty.
Pass `changeColor` and `refuseColor` (ARGB) to the constructor to replace the defaults. Create one per
item (`OnLoaded` runs once per item code), with a slot key unique to the item such as `"yourmod:preview-" + Code`, not
per stack; two previews on one key clear each other's tint. An item whose click changes the world calls `Clear()` after
the click, so the next `Drive` works out the cells against the changed blocks.

## `ExParticles` - particle catalogue

The game spawns particles from a `SimpleParticleProperties` object you fill in field by field:
colour, a position box, a velocity range, quantity, lifetime, gravity, size, and how opacity and size
evolve over a particle's life. Steam that looks like steam rather than like snow means getting every
one of them right, with no reference to copy from. `ExParticles` is the family's answers as named
presets and one-line effects: `ChimneySmoke` or `WaterJet` for the effect the family mods use,
`Spawn` for the full set of knobs without assembling the object. It ships in `ExpandedLib.Industry`.

```csharp
ExParticles.WaterJet(Api.World, Pos, outFace);
```

```csharp
public static class ExParticles
{
    // Colour presets (int ARGB):
    public static readonly int Vapor, Exhaust, GasLeakTint, Water, Smoke, GlowSpark, MetalSpark, Dust, AirTint,
        Ember, CoalSmoke;

    public static void Spawn(IWorldAccessor world, int color, Vec3d minPos, Vec3d maxPos,
        Vec3f minVelocity, Vec3f maxVelocity, float minQuantity, float maxQuantity,
        float lifeLength, float gravityEffect, float minSize, float maxSize,
        EnumParticleModel model = EnumParticleModel.Quad,
        EvolvingNatFloat? opacityEvolve = null, EvolvingNatFloat? sizeEvolve = null,
        bool shouldDieInLiquid = false);
    // The same with the particles' shader flags (glow); every parameter is required.
    public static void Spawn(IWorldAccessor world, int color, Vec3d minPos, Vec3d maxPos,
        Vec3f minVelocity, Vec3f maxVelocity, float minQuantity, float maxQuantity,
        float lifeLength, float gravityEffect, float minSize, float maxSize,
        EnumParticleModel model, EvolvingNatFloat? opacityEvolve, EvolvingNatFloat? sizeEvolve,
        bool shouldDieInLiquid, byte vertexFlags);

    public static Vec3d FaceCenter(BlockPos pos, BlockFacing face);
    public static Vec3f OutVel(BlockFacing face, float speed, float spread);
    public static int? GasColor(string gasType, bool ventAir = true);

    // High-level effects:
    public static void RisingPlume(/* box bounds + timing */);
    public static void ChimneySmoke(IWorldAccessor world, BlockPos chimneyPos, string gasType);
    public static void SteamPlume(IWorldAccessor world, BlockPos cell, int count);
    public static void SteamPuff(IWorldAccessor world, Vec3d pos, int count);
    public static void AirInhale(IWorldAccessor world, Vec3d mouth, int count);
    public static void SmokeCloud(IWorldAccessor world, Vec3d pos, int count);
    public static void GasLeak(IWorldAccessor world, BlockPos pos, BlockFacing face, float intensity = 1f);
    public static void GasVent(IWorldAccessor world, BlockPos pos, BlockFacing face, string gasType);
    public static void WaterJet(IWorldAccessor world, BlockPos pos, BlockFacing face, float intensity = 1f);
    public static void WaterSpill(IWorldAccessor world, BlockPos cell);
    public static void FallingDust(IWorldAccessor world, BlockPos pos);
    public static void MetalSparks(IWorldAccessor world, Vec3d pos, float temperatureC);
    // A fuel bed's ember sparks and smoke, the game forge's; air is 0 (still) to 1 (full blast), clamped.
    // At or below 0.15 a fire shows the coal pile's few sparks and slow smoke; above it sparks grow as air cubed.
    public static void FireSparks(IWorldAccessor world, Vec3d minPos, Vec3d maxPos, float air, Vec3f? blow = null);
    public static void FireSmoke(IWorldAccessor world, Vec3d minPos, Vec3d maxPos, float air);
}
```

## `ExSounds` - sound catalogue

Sound has two traps. Finding one: the game ships hundreds of sound assets under paths nobody
remembers, and a mistyped `AssetLocation` plays nothing and reports nothing. And which side plays it:
a sound the server plays reaches every player near the position, a sound the client plays is heard by
that player alone. `ExSounds` answers both, with `AssetLocation` constants for every sound the family
reuses (many of them repurposed vanilla sounds) and play helpers that each state the side they are
for. It ships in `ExpandedLib.Industry`.

```csharp
ExSounds.Play(world.Api, blockSel.Position, ExSounds.Ingot, 0.7f);
```

```csharp
public static class ExSounds
{
    // Constants (AssetLocation), grouped: molten/heat (Sizzle, MoltenMetal, PourMetal, Embers, Fire,
    // Extinguish, Ignite), mechanical (Latch, Bellows, Ingot, AnvilHit, Build, StoneCrush, ToggleSwitch,
    // CokeOvenDoorOpen/Close, HeavyMetalHit, ...), fluids/venting (SmallSplash, WaterPour, Watering,
    // ExtinguishHiss), steam ambience (Cooking, Lava, Creek, MetalGrinding, Swoosh, PlanetaryGears,
    // GearboxTurn, *Explosion, ...).

    public static float MachineVolume { get; set; }   // client-side, 0-3, set by .exmod sound
    public static long ClipLengthMs(AssetLocation sound);  // 0 outside the catalogue

    public static void Play(ICoreAPI? api, BlockPos pos, AssetLocation sound, float volume = 1f, float range = 24f);  // server only
    public static void PlayThrottled(ICoreAPI? api, BlockPos pos, AssetLocation sound, ref long lastMs, long intervalMs, float volume = 1f, float range = 24f);
    public static void PlayLocal(IWorldAccessor world, BlockPos pos, AssetLocation sound, float volume = 1f, float range = 16f, bool randomizePitch = true);  // client-safe, no side gate
    public static void PlayLoop(IWorldAccessor world, BlockPos pos, AssetLocation sound, ref long lastMs, long intervalMs, float volume = 1f, float range = 16f);  // client-safe
    public static void PlayAt(IWorldAccessor world, BlockPos pos, AssetLocation sound, IPlayer? byPlayer = null, bool randomizePitch = true, float range = 32f, float volume = 1f);
    public static void PlayChance(IWorldAccessor world, BlockPos pos, AssetLocation sound, double chance, bool randomizePitch = true, float range = 32f, float volume = 1f);
    public static ILoadedSound? CreateLoop(ICoreAPI? api, BlockPos pos, AssetLocation sound, float volume = 1f, float range = 16f, float pitch = 1f);  // client only, gapless ambient loop
    public static void SplashSound(IWorldAccessor world, BlockPos pos);   // quiet splash ~30% of the time
    public static void HissSound(IWorldAccessor world, BlockPos pos);     // soft steam/gas hiss ~30% of the time
}
```

`Play` and `PlayThrottled` do nothing unless called on the server; `PlayLocal` and `PlayLoop` carry
no side gate and are the ones for client code. A one-shot the server plays travels to each player in
range over exlib's own channel, so every client plays it through its own volume. The throttled pair
take a `ref long lastMs` you keep in a field and play again only once the interval and the clip
(`ClipLengthMs`) have both run out, which is what stops a sound called from a tick handler from
stacking copies until the game runs out of voices.

Every play is scaled by `MachineVolume`, the player's `.exmod sound` setting (0 to 3 in tenths,
default 1, saved per player; above 1 a sound plays louder than the volume its helper was given).
One-shots and loops both play as the game's Sound type, as vanilla machines do, so the game's
sound-effects slider applies on top.

The library's own one-shots (a held craft step's strike, a hand-assembly fix, cap fit or take-off, and a
paid construction stage's place sound) go through the same helpers when the industry module is loaded,
so `.exmod sound` scales them too.

For a continuous machine hum, hold an `ExSoundLoop` instead of a raw `ILoadedSound`:

```csharp
private readonly ExSoundLoop _hum = new(ExSounds.PlanetaryGears, volume: 0.5f);

// Each client tick: loads once, starts and stops with the machine, follows MachineVolume.
_hum.Update(Api, Pos, running);

public override void OnBlockRemoved() { _hum.Dispose(); base.OnBlockRemoved(); }
public override void OnBlockUnloaded() { _hum.Dispose(); base.OnBlockUnloaded(); }
```

A turning thing calls `Follow` in place of `Update`, every frame or client tick, with its speed and the
speed its clip was recorded for:

```csharp
private readonly ExSoundLoop _spin = new(clip, volume: 0.25f, range: 18f) { Rank = SoundRank.Flywheel };

_spin.Follow(Api, Pos, turning.SpeedRadS(0), nominal: 2.33f);
```

It is silent up to 2 % of the nominal speed, at full volume from a third of it, and plays at the speed
over nominal, held within 0.6 to 1.4. Volume, pitch and place ease over a fraction of a second.

A loop with a `Rank` shares a cap: one player hears at most eight ranked loops, counted only within
their range. Past eight the lowest `SoundRank` falls silent first, and within a rank the farthest. A
loop without a rank, a fire or a pipe, is neither counted nor silenced.

A line of shafts is one voice, not one a cell. Each cell calls `BEBehaviorTurningParts.SoundAsLine`
with the same `MpLineSound` once it is initialised; the loop plays at the point of the rigid run
nearest the player and follows them along it.

A loaded loop takes a new `MachineVolume` the moment it is set, with no `Update` call, so a
`.exmod sound` change reaches every playing machine at once. A disposed `ExSoundLoop` never loads
again. `ExSoundLoop.PitchForSpeed(speed, nominal, basePitch)` gives the hum's `Pitch` for a run's speed: `basePitch` times the speed's size over `nominal`, held within 0.6 to 1.4. The harness's `SoundUse` check fails a type that holds an
`ILoadedSound` itself, an `ExSoundLoop` that `OnBlockRemoved()` or `OnBlockUnloaded()` never
disposes (stopping it is not enough), a `PlaySoundAt` or `LoadSound` call made past `ExSounds`, or a
`PlayThrottled`/`PlayLoop` call whose interval is shorter than its clip.

## `ExInventory` - counting & consuming items

"Does the player have four iron plates, and if so take them" sounds like one question. In the API it
means walking every inventory the player owns - hotbar, backpack, each bag - asking each slot whether
its stack matches, then walking them again to remove the right number. `ExInventory` is that walk,
written once and driven by a predicate you supply.

```csharp
int had = ExInventory.Count(byPlayer, stack => Matches(stack, r.Codes));
```

```csharp
public static class ExInventory
{
    public static int Count(IPlayer player, Func<ItemStack, bool> matches);            // all inventories
    public static int Take(IPlayer player, Func<ItemStack, bool> matches, int quantity);
    public static int CountHotbar(IPlayer player, Func<ItemStack, bool> matches);      // hotbar only
    public static int TakeHotbar(IPlayer player, Func<ItemStack, bool> matches, int quantity);
}
```

`Take` and `TakeHotbar` remove up to `quantity` matching items and return how many were actually
taken, which may be fewer. Check that return: a build cost that assumes it got everything it asked
for hands the player a free machine when they were one plate short. The hotbar-only pair is for a
cost the player should be holding rather than carrying in a bag.

## Finding block entities

A block entity is the object the game keeps beside a block to hold state and to tick - the thing
that remembers how hot your furnace is. Asking for one gives you the base type or null, so every
call site writes the same cast and the same null guard, four times over in a machine that reaches
for four neighbours. `accessor.BlockEntity<T>(pos)` is `GetBlockEntity(pos) is X be` with the null
guard already done:

```csharp
public static class ExBlockAccess
{
    public static T? BlockEntity<T>(this IBlockAccessor accessor, BlockPos pos) where T : class;
    public static bool TryGetBlockEntity<T>(this IBlockAccessor accessor, BlockPos pos, [NotNullWhen(true)] out T? be) where T : class;
    public static T? Neighbour<T>(this IBlockAccessor accessor, BlockPos pos, BlockFacing facing) where T : class;
    public static IEnumerable<(BlockFacing Facing, T Entity)> Neighbours<T>(this IBlockAccessor accessor, BlockPos pos, IEnumerable<BlockFacing>? facings = null) where T : class;
}
```

`T` can be an interface as well as a concrete type, so a port asks for `IMyPort` rather than naming
a block entity class it should not have to know. `Neighbours` walks `BlockFacing.ALLFACES` by
default, or a subset such as `BlockFacing.HORIZONTALS`, and yields only the faces that carry a
match, which makes it a straight substitution for a hand-rolled loop over the facings.

## Giving a player a stack

The game's `TryGiveItemstack` answers true when any part of the stack fits and leaves the rest on the
stack, so dropping the stack only on false loses the rest. `world.GiveOrDrop` gives the stack and
spawns what found no room at `at`; it answers true when all of it went into the inventory. A null
player drops the whole stack, a null or empty stack does nothing. `Give` leaves the rest on the
stack, for a slot that keeps it. `slotNotifyEffect` flashes the slots that took some of it.

```csharp
public static class ExDrops
{
    public static bool GiveOrDrop(this IWorldAccessor world, IPlayer? player, ItemStack? stack,
        Vec3d at, bool slotNotifyEffect = false);
    public static bool Give(this IPlayerInventoryManager? inventory, ItemStack? stack,
        bool slotNotifyEffect = false);
}
```

```csharp
world.GiveOrDrop(byPlayer, stack, pos.ToVec3d().Add(0.5, 0.6, 0.5));
```

Both run on the server and change the stack's size: pass a clone of a stack that is held elsewhere.
The harness's `GiveUse` names a source file that calls `TryGiveItemstack` itself.

## Spawning a stack onto a block

An item entity spawned inside a collision box falls through it. `accessor.OnTop(at)` raises a point
out of the boxes of its cell, onto a deck or a bed, and leaves a point that is clear where it is:

```csharp
public static class ExDrops
{
    public const float Rise = 0.01f;
    public static Vec3d OnTop(this IBlockAccessor accessor, Vec3d at);
}
```

```csharp
world.SpawnItemEntity(stack, world.BlockAccessor.OnTop(pos.ToVec3d().Add(0.5, 0.6, 0.5)));
```

## Which side

The game runs your mod twice. The server owns the world and decides what actually happens; the
client draws it and handles input. Most of a block entity's code executes on both, so "spend the
fuel" has to happen on the server only and "spawn the smoke" on the client only. Skip the guard and
the client changes state it does not own, which the next sync quietly undoes, or the server spawns
particles no player will ever see. `ExSide` decides none of that for you; it just makes the question
short enough that you write it at every branch that needs it:

```csharp
public static class ExSide
{
    public static bool IsServer(this ICoreAPI api);
    public static bool IsClient(this ICoreAPI api);
    public static bool IsServer(this IWorldAccessor world);
    public static bool IsClient(this IWorldAccessor world);
}
```

These read the same `Side` the engine exposes, so `api.IsServer()` is `Api.Side ==
EnumAppSide.Server` and nothing more. There is a world-accessor overload as well, for the handlers
that are handed an `IWorldAccessor` rather than an API.

## Reading a click

An interact handler is handed the world, the player and a `BlockSelection`, and the facts it wants
are spread across all three: what is in the player's active hotbar slot, whether that is a wrench,
whether they were sneaking, which face they hit. Written inline, each guard digs them out again and
each dig needs its own null check. `ExInteraction.Of(world, byPlayer, blockSel)` answers all of it
once, as an `Interaction`:

```csharp
public readonly struct Interaction
{
    public Interaction(IWorldAccessor world, IPlayer player, BlockSelection selection);

    public ItemStack? Held { get; }                 // active hotbar stack, or null
    public CollectibleObject? HeldCollectible { get; }
    public bool HeldIs(EnumTool tool);
    public bool HeldIs(AssetLocation code);         // exact code, or a wildcard with '*'
    public bool HandEmpty { get; }
    public bool Sneaking { get; }                   // the player's sneak control
    public BlockFacing? Face { get; }               // selection.Face
    public bool IsServer { get; }
    public bool IsClient { get; }
}
```

`Interaction` only answers questions; it never decides which side runs a mutation, so the handler
still writes its own `if (interaction.IsServer) { ... }` around whatever the click triggers. A null
player or null selection reads as empty-handed / not-sneaking / no-face rather than throwing.

## Block info lines

`GetBlockInfo` fills the panel a player sees when they look at a block. Every line in it is a
translation key put through `Lang.Get` and appended to a `StringBuilder`, so the method becomes a
column of near-identical `dsc.AppendLine(Lang.Get(...))` calls with the occasional `if` round one.
Lines carrying a number have a second problem: the player picks their display units, so 800 deg C
must become 1472 deg F before it reaches the format string, and the block should not have to know
that. `ExInfo` folds those into one call each, as extension methods on `StringBuilder`:

```csharp
public static class ExInfo
{
    public static StringBuilder Lang(this StringBuilder dsc, string key, params object[] args);
    public static StringBuilder LangIf(this StringBuilder dsc, bool condition, string key, params object[] args);
    public static StringBuilder Measure(this StringBuilder dsc, string key, float value, string unit);
    public static StringBuilder Indented(this StringBuilder dsc, string key, params object[] args);
    public static string Plain(string info);
}
```

`dsc.Lang("iiex:some-key")` is `dsc.AppendLine(Lang.Get("iiex:some-key"))`; `LangIf` skips the line
when the condition is false. `Measure` folds the value through `ExMeasure` in the named unit
(`volume`, `pressure`, `temperature`, `power`, `speed`, `flowrate` or `energy`) before handing it to
`Lang.Get`, so the line reads correctly in whichever measurement system the player has chosen,
metric or imperial, without the block calling `ExMeasure` itself.

`Indented` is for a text that begins with spaces. The game sizes the block info box to the ink of each
line and leaves leading spaces out, so the longest indented line loses its end; `Indented` puts an empty
`<font></font>` before the line, which makes the game count them. `Plain` takes that element out again,
for comparing or printing the text elsewhere.

## `ExItems`, `ExCreativeTabs`, `ExBlockNames`

Three small helpers for chores too small for pages of their own. `ExItems.WrenchStacks` feeds
interaction help, the hint that tells a player which tool to hold: one cached stack per registered
wrench across every loaded mod, so the hint stays right when another mod adds one. `ExItems.SetHeat` gives
a stack a temperature in degrees C that cools on from there, and writes nothing at or below the game's default, so cold
stacks still merge; `ExItems.CarryHeat` gives one stack the heat another has, for a stack made from a hot one.
`ExCreativeTabs.EnsureTab` adds your mod's own creative-inventory tab, which the API keeps internal;
call it once from `Start`. `ExBlockNames.Decorate` appends the material a block was made from to its
display name as a parenthetical suffix, so one lang key covers every material it ships in, and
`ExBlockNames.AddVariantQualifier` adds a variant group of your own to the ones it recognises; a group
already taken by another mod is taken over with a Warning naming both.

```csharp
ItemStack[] wrench = ExItems.WrenchStacks(world);        // interaction-help stacks
ExCreativeTabs.EnsureTab(Mod.Info.ModID);                // once, from Start
string name = ExBlockNames.Decorate(this, base.GetHeldItemName(itemStack));
```

```csharp
public static class ExItems
{
    public static ItemStack[] WrenchStacks(IWorldAccessor world);   // one stack per registered wrench, cached, for interaction help
    public static void SetHeat(IWorldAccessor world, ItemStack stack, float temperature);   // degrees C; nothing for a cold one
    public static void CarryHeat(IWorldAccessor world, ItemStack from, ItemStack to);       // `to` takes the heat `from` has now
}

public static class ExCreativeTabs
{
    public static void EnsureTab(string tabCode);   // append a custom creative tab (reflection; no-op if internal type absent)
}

public static class ExBlockNames
{
    public static string Decorate(Block block, string baseName);    // append material/rock/brick variant + refractory tier
}
```

## `ExContentGate` - disabling content

Sooner or later a mod ships something a pack does not want: a block that overlaps another mod's, a
tool mold the pack replaces. The obvious fix, not registering it when a config says so, breaks every
world that already has one placed, since a block the save references and the game no longer knows is
a hole in the world. `ExContentGate` leaves it registered, so old saves keep working, and hides it
from the two places a player finds new things: the creative inventory and the handbook. It returns
how many collectibles it matched, which is worth logging - a gate that hides nothing usually means
the code pattern is wrong.

```csharp
ExContentGate.HideFromCreativeAndHandbook(api, c => c.Code?.Path.StartsWith("toolmold-") == true);
```

```csharp
public static class ExContentGate
{
    public static int HideFromCreativeAndHandbook(ICoreAPI api, Func<CollectibleObject, bool> match);
}
```

Call it after content has resolved, from `StartServerSide`/`StartClientSide` rather than `Start`, or
there is nothing registered yet to match against. Pair it with a config toggle when players
should be able to bring the items back.

## Surface files

The surfaces a block's renderers draw (a metal line in a canal, the bath of a ladle) can stand in a file
beside the shape, so a resource pack or an add-on that redraws the shape moves them with it. The file of the
shape `<domain>:<path>` is `assets/<domain>/surfaces/<path>.json`; a block may name another one, which lets
several shapes share it. The files are read once per world on both sides, after the JSON patches.

A file is schema 1 (`build/schemas/surfaces.1.json` in the package). Lengths and heights are in voxels, 16 to
a block, in the north frame:

```json
{
  "schema": 1,
  "regions": [
    {
      "name": "metal",
      "boxes": [[7, 0, 0, 9, 16, 9]],
      "fill": { "value": "fill", "from": 14, "rise": 1 },
      "material": "metal",
      "temperature": "temperature"
    }
  ]
}
```

- `regions`: one entry per surface, each with a `name` the block's code asks for. It covers exactly one of
  `elements` (paths of the shape's elements, a trailing `/*` for the children too, `{n}` once for a number),
  `boxes` (`[x1, y1, z1, x2, y2, z2]`) or the elements `fill.steps` names.
- `fill`: the `value` the code supplies, a level of 0 to 1, and one of `rise` (with `from`, the height at
  empty), `travel` (how far below the drawn height the elements stand at empty), `levels` (heights at equal
  steps, `lift` added to each) or `steps` (one element per equal share, the least full first).
- `material`, `temperature`: the values that texture and light the surface.
- `slope` (`start`, `end`): inclines a surface of `boxes` with `fill.rise` along z. Each number is added to the
  fill's height, `start` at the lowest z of the boxes and `end` at the highest.
  `MoltenSurfaceRenderer.Incline` draws it.
- `axis` (`x`, `z`, `pivot`, `tilt`) and `taper` (`radius`, `perVoxel`): the upright axis a surface is posed
  about and the round wall it is narrowed to.
- `forms`: named sets of numbers and words the code builds geometry from; a field is a number, a string or a
  list of either.

A block that reads surface files implements `ISurfaceSource`: each `SurfaceUse` it returns names a shape, a
`SurfaceContext` of the values, regions and forms the code supplies and reads, and the file when the shape's
path does not name it. After the assets load every use is checked both ways, names and element paths, and each
failure is logged once. `ShapeSurfaces.For(shape, file)` gives the `SurfaceAsset` of the loaded world;
`SurfaceLoader.Load` parses a text and throws `SurfaceException` naming the file and the field.

## `SurfaceRenderer` - flat fluid surfaces

A tank with a visible water line, a canal with molten metal in it: the fluid is a flat horizontal
quad drawn inside the block at a height that changes as it fills. A blocktype's shape cannot do that,
since the height is state rather than geometry, so it falls to an `IRenderer` registered with the
client - which means shader setup, a vertex buffer and a disposal path before anything is drawn at
all. `SurfaceRenderer`, under `Helpers/Rendering/`, is that scaffolding as a base class: it owns the
quad geometry built from the block's footprint boxes and the standard-shader plumbing, and you
answer four questions - draw this frame or not, at what height, in what tint, with what texture.

```csharp
_renderer = new MoltenRenderer(Pos, capi, boxes, rotationY: 0f, fillStartY: 0f, fillHeightLevels: 16);
api.Event.RegisterRenderer(_renderer, EnumRenderStage.Opaque);
```

```csharp
public abstract class SurfaceRenderer : IRenderer
{
    protected SurfaceRenderer(BlockPos pos, ICoreClientAPI api, Cuboidf[] footprintBoxes, float rotationY, bool combine);

    public abstract double RenderOrder { get; }
    public virtual int RenderRange => 24;

    // Implement:
    protected abstract bool ShouldRender { get; }                     // draw this frame?
    protected abstract float SurfaceY { get; }                        // absolute surface height in block units
    protected abstract void ConfigureShader(IStandardShaderProgram shader, IRenderAPI render);  // tint/glow
    protected abstract bool BindSurfaceTexture(IRenderAPI render);    // bind texture; false to skip drawing

    // Optionally override:
    protected virtual int SelectMeshIndex() => 0;                     // which box-mesh to draw (combine == false)
    protected virtual bool UseBlend => false;                         // alpha blending for translucent surfaces
    protected virtual void DrawBeyond(IRenderAPI render, IStandardShaderProgram shader, Vec3d camPos);  // more drawn with the surface's shader state

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage);
    public virtual void Dispose();
}
```

`combine: true` merges all footprint boxes into one always-drawn mesh; `combine: false` keeps one
mesh per box and lets `SelectMeshIndex` pick the cross-section by fill level. The meshes are uploaded at
the first frame that draws the surface, not as the renderer is made.

`DrawBeyond` runs after the surface is drawn, before the shader stops, with the same tint, glow, texture and
light; it draws nothing by default. `MoltenSurfaceRenderer` uses it for the face of metal at a joint: where its
surface meets another molten renderer's at the block's edge and stands higher, it draws a vertical quad down to the
lower level, as wide as the channel the two share and in its own texture. Renderers find each other by block
position per client, from construction to `Dispose`; the face is one mesh uploaded on first use and scaled to
the levels each frame, so no mesh is built as a fill rises.

> **Re-init on `OnExchanged`.** `rotationY` is captured at construction. A wrench-rotated block
> renders its fluid surface in the pre-rotation orientation unless you rebuild the renderer in the
> block entity's `OnExchanged`. Surface glow is push-based, so a hot mold/tap/barrel also needs a
> client tick calling its update path or it freezes hot and snaps cold on interaction.

## `StreamRenderer` - falling columns of liquid

A tap pouring into a barrel, a launder lip running into a basin: the column is state, drawn only while
metal moves, so it falls to an `IRenderer` like the surface. `StreamRenderer`, under `Helpers/Rendering/`,
draws a still, thin column from a lip point down to a landing height, turned with the block: it necks from
the spout's opening (its width and depth in voxels) to 1 x 1 voxel within 2 voxels of the lip, and spreads to
2 x 2 voxels over the last voxel above the landing; neither the neck nor the spread takes more than a third of
the fall. The texture does not move: v runs one texture height a block of fall. The block entity pushes
`Visible`; the subclass answers the shader tint and glow and the texture. `StreamMesh` is the pure form of the
mesh it uploads, and `StreamBox` the spout's opening carried down to the landing, whose centre and floor place
the sparks.
`ExParticles.MetalSparks` is the spark burst for the landing.

```csharp
// A renderer on a source block that pours from its spout; the numbers are the block's own.
_stream = new SpoutStreamRenderer(Pos, capi, new Vec3f(8f, 1.83f, 8f), -1.6f, 1.5f, 1f,
    Block.Shape.rotateY * GameMath.DEG2RAD);
api.Event.RegisterRenderer(_stream, EnumRenderStage.Opaque);
_stream.Visible = Pouring;
```

```csharp
public abstract class StreamRenderer : IRenderer
{
    protected StreamRenderer(BlockPos pos, ICoreClientAPI api, Vec3f lip, float landingY, float width, float depth, float rotationY);

    public bool Visible;
    public abstract double RenderOrder { get; }
    public virtual int RenderRange => 24;

    public static Cuboidf StreamBox(Vec3f lip, float landingY, float width, float depth, float rotationY);
    public static MeshData StreamMesh(Vec3f lip, float landingY, float width, float depth, float rotationY);

    // Implement:
    protected abstract void ConfigureShader(IStandardShaderProgram shader, IRenderAPI render);  // tint/glow
    protected abstract bool BindStreamTexture(IRenderAPI render);     // bind texture; false to skip drawing

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage);
    public virtual void Dispose();
}
```

The lip is the centre of the column's top face and the box is built in the block's north frame. The rotation is
in radians, as `SurfaceRenderer` takes it. A rotated block's entity rebuilds its renderer in `OnExchanged`, and
disposing it unregisters from the Opaque stage, where the entity registers it.

## `ScrollingMeshRenderer` - textures that run

A running belt does not turn: its strap slides. `ScrollingMeshRenderer`, under `Helpers/Rendering/`, draws a
mesh the block entity builds in its cell's 0-1 space with the standard shader and slides the texture along one
axis, `U` or `V`, at `Speed` texture lengths a second. The texture is its own image, loaded through
`GetOrLoadTexture`, which leaves it repeating, so the mesh's UVs count texture lengths and run past 1 on a long
strap. A positive speed moves the pattern toward the axis' increasing coordinate. The entity sets `Speed` as
often as it likes, from its shaft every frame if it wants: the scroll carries on from where it is, it never
jumps. `Visible` hides the mesh and holds the scroll. `Advance` and `Offset` are the pure scroll the frame runs.

```csharp
// A belt along +x on the block's south side, one texture length per block.
_belt = new ScrollingMeshRenderer(capi, Pos, stripMesh, new AssetLocation("game:block/leather/plain"), ScrollAxis.U);
capi.Event.RegisterRenderer(_belt, EnumRenderStage.Opaque);
_belt.Speed = rimSpeed / beltLength;
```

```csharp
public class ScrollingMeshRenderer : IRenderer
{
    public ScrollingMeshRenderer(ICoreClientAPI api, BlockPos pos, MeshData mesh, AssetLocation texture, ScrollAxis axis);

    public float Speed;            // texture lengths per second, either sign
    public bool Visible = true;
    public float Phase { get; }    // 0 inclusive to 1 exclusive

    public static float Advance(float phase, float speed, float deltaTime);
    public static void Offset(float[] baseUv, float[] uv, int vertexCount, ScrollAxis axis, float phase);

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage);
    public void Dispose();
}
```

The renderer draws a copy of the mesh and rewrites its UVs when the phase moves. Disposing it unregisters from
the Opaque stage, where the entity registers it.

## `ChainMesh` and `ChainRenderer` - a chain between two moving ends

A chain hung between two points that move, such as a lever's eye and the ring under it, is a straight line of
whole links: it goes where its ends go and is not stretched. Both types live in
`ExpandedLib.Industry.MechanicalPower`, so they need the [industry package](Installing).

`ChainMesh.Build` takes one pair of links you tesselate from your own shape (in blocks, the chain up the +y axis
through x = 0, z = 0, the foot at y = 0) and the length and pitch in voxels. It lays the whole number of pairs
nearest to the length and spreads them evenly over it, so the mean pitch gives, the two links of a pair keep their
drawn pitch and no link is scaled, and returns one mesh for each block of length. `ChainRenderer` uploads those, and each frame puts the foot at your foot point,
turns the line to your head point and draws each mesh in the light of the cell it hangs in, its faces shaded by the
normals in the mesh's vertex flags, which a tesselated shape carries. Either point being
`null` draws nothing. Register it for the Opaque stage and dispose it with the entity; a change of length takes a
new renderer. It casts no shadow.

```csharp
MeshData[] links = ChainMesh.Build(pairMesh, lengthVoxels, 1.55f);
_chain = new ChainRenderer(capi, links, capi.BlockTextureAtlas.AtlasTextures[0].TextureId, FootPoint, EyePoint);
capi.Event.RegisterRenderer(_chain, EnumRenderStage.Opaque);
```

```csharp
public static class ChainMesh
{
    public static MeshData[] Build(MeshData pair, float lengthVoxels, float pitchVoxels);
}

public class ChainRenderer : IRenderer
{
    public ChainRenderer(ICoreClientAPI api, IReadOnlyList<MeshData> meshes, int textureId, Func<Vec3d?> foot, Func<Vec3d?> head);

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage);
    public void Dispose();
}
```

## `MotionView` and `MotionLight` - seen, near and lit

A renderer of a moving thing asks three questions each frame: does it show, is it near enough to move, and what
light falls on it. `MotionView`, in `ExpandedLib.Motion`, answers the first two for one client and `MotionLight`
the third for one thing, by the rules the moving parts of machines are drawn by.

```csharp
public sealed class MotionView
{
    public static MotionView For(ICoreClientAPI capi);         // one a client

    public bool Sees(Cuboidd box, EnumRenderStage stage);      // frustum and range of the pass being drawn
    public bool Paused(Cuboidd box);                           // past the player's motionpause distance
}

public sealed class MotionLight
{
    public MotionLight(MotionView view, IReadOnlyList<BlockPos> footprint);

    public Vec4f At(Vec3d point);                              // block light in rgb, sun light in a
}
```

Both take world blocks, the height counted through the dimensions as `BlockPos.InternalY` does. Give `Sees` and
`Paused` the box of the whole path, not of the thing at rest: a beam whose rest place is out of view may swing
into it. `Sees` is asked during the pass, since the game sets the frustum anew before each; in a shadow pass it
looks from the sun, so a thing behind the player whose shadow falls into view is seen.

`Paused` measures from the camera to the nearest point of the box against the player's `motionpause`
[preference](Registries): never when it is 0, as it is at first. A paused thing keeps its last pose, and when it
is near again takes the pose of the present state.

`At` reads the light of the cell the point is in. When that cell is opaque, as inside a machine's own wall, it
reads the nearest cell of `footprint` that is not. It reads again when the point enters another cell or a chunk
it read from is redrawn, so ask every frame. Keep one `MotionLight` a thing, and do not change the vector it
returns.

```csharp
_view = MotionView.For(capi);
_light = new MotionLight(_view, footprintCells);

public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
{
    if (!_view.Sees(_path, stage))
        return;
    if (_pose == null || !_view.Paused(_path))
        _pose = PoseNow();
    Vec4f light = _light.At(MiddleOf(_pose));                  // your own two helpers: PoseNow, MiddleOf
    // draw
}
```

## `ClipActions` - animating a block from its declared actions

A block that opens, turns or lifts has a clip in its shape for the motion. `BEBehaviorClipActions`,
registered as `ClipActions`, draws the block on the client through the motion layer (see [Motion](Motion))
and moves the clip from a value in the block entity's synced tree, so the entity writes no animation code. It
is a `BEBehaviorAnimatable`, so code that looks that behaviour up finds it, but it has an animator only where
a `ConstructedAnimator` builds one.

Declare the actions in the blocktype's `attributes.clipActions`, an array, per variant through
`attributesByType`:

```json
"attributes": {
  "clipActions": [
    { "clip": "open", "state": "doorOpen", "seconds": 1.5 }
  ]
}
```

| Field | Meaning |
| --- | --- |
| `clip` | The shape animation's code. Required. |
| `pose` | `frame`, `play`, `run` or `lock`. Absent, a `Repeat` clip is `run` and any other `frame`. `lock` is refused, and so is any other value. |
| `state` | The synced tree key that sets the action: a bool, or a number mapped through `range`. |
| `range` | `[low, high]`, the state values for the clip's first and last frame; absent is `[0, 1]`. Any other shape, or two equal numbers, is refused. |
| `when` | For `play` and `run`, the state value whose clip it is; a `play` with none is the value 1, a `run` with none runs at a rate equal to its state. |
| `by` | The block-help action lang codes that work it: one toggles, two raise then lower. |
| `seconds` | Time from one end of a `frame` clip to the other, a `play` clip's whole length, or one cycle of a `run` clip at state 1; absent is the clip's frames minus one, over 30. |
| `parts` | The shape element names it moves; absent is every element the clip keys. |

An entry with neither `state` nor `by` is refused: nothing would work it. Direction and amount are never
declared, they are the clip's keyframes. In code, `ExBlockDef.ClipAction(new ClipAction("open") { State =
"doorOpen" })` appends an entry and `ExBlockDef.ClipActionByType("*-slow", action)` writes it for the
variants that wildcard matches; the game gives a variant the first wildcard it matches. `ClipActions.Of(block)`
reads a block's declaration and `Resolve(shape)` fills the defaults from its shape.

A `frame` clip moves from where it is to the target at the action's `seconds`; a block that is loaded shows
its target at once. A block entity that computes its own target calls `SetTarget(clip, fraction)` on the
behaviour, `fraction` running 0 to 1.

Actions that share a `state` key are a group. A `play` clip is the one a group's state value picks by its
`when`: it starts at its first frame and moves to its last in `seconds`, while the group's other clips
stop, so the end pose of one clip has to be the start pose of the next, as a door's `open` and `closed`
are. A block that is loaded shows the picked clip at its last frame. `Play(clip)` picks one from code. A
`run` clip repeats, one cycle in `seconds` at state 1; its state sets the rate, and a state of 0 holds the
clip where it is, without a jump. A `run` action with a `when` is picked like a `play` one and runs at
rate 1, which is how an idle clip and a working clip share a state. `Run(clip, rate)` does it from code.

The behaviour draws the shape with no animator of its own, and draws it again when the entity's block
changes, which is how a wrench rotation turns it. After that the clips stand as on a block that has just
loaded: a `run` clip held at state 0 shows the shape's rest pose until its state moves. A declaration that is
refused, or names a clip the shape lacks, logs an error and the block is still drawn.

A block entity whose drawn elements depend on its own state sets the behaviour's `Compose` in `Initialize`,
as `MotionSetup.Compose` reads, and calls its `Refresh` when what that answers changes.

A block entity that builds its own animator, as a constructable block does through `ConstructedAnimator`,
hands the build over: `ConstructedAnimator.Initialize` calls the behaviour's `Claim`, after which the
behaviour poses the animator it finds and draws nothing itself. That animator is rebuilt when the entity's
block changes, and the behaviour poses the new one the same way. `AnimatorKeys.Of(block)` is the key it is
cached under: the shape's asset path with its overlays', so two blocks on one shape share an animator.

`ClipLaws.Run` checks the declarations from a mod's test suite (see [Testing Harness](Testing-Harness)):
every clip of a block's shape needs an action, or a `static` row in the suite's
`tests/Invariants/clip-actions.json` with the reason the block's own code drives it. Declared `frame`, `play`
and `run` actions are played on a client twin, and the animator keys of the animated blocks are compared.

## `GameTime` and `FastForward` - the clock a machine reads

A machine that counts calendar time reads it through `GameTime.NowHours(world)`, never
`world.Calendar.TotalHours` directly. Outside a fast-forward replay the two are the same number; inside
a replay step `NowHours` is the step's time, `FastForward.CursorHours`, and `FastForward.Replaying` is
true. `MoltenMetal.GetTemperature` and `SetTemperature` follow the same rule, so a stack read in a step
has cooled only to that step's time, and pipe evaporation counts the cursor's days.

`GameTime.MachineSecondsPerHour` (120) is the rate every machine tick's `dt` stands for: 120 machine
seconds make one game hour at the default calendar speed, whatever the calendar's speed is set to.

A block entity that applies what happened while it was away (evaporation, a drip, cooling) keeps a
`GameClockCursor`, hands it `GameTime.NowHours(world)` each tick and applies the hours `Advance` returns.
The first call, a missing calendar (a negative hour) and a clock that went back all return 0, so nothing
is applied twice or backwards. `Save` and `Load` keep the last hour in the block entity's tree under a key
it names.

## `HearthPool` and `StackDraught` - a furnace's liquid and draught

Both are in `ExpandedLib.Industry.Heat` and read no config of their own.

`HearthPool(unitsPerBand, floorBand)` is one layered column of iron and slag over every pool cell, floor
first: `AddLiquid` fills it, `DrainIronFromBottom` and `DrainSlagAbove` tap it, `SetLayer` and `ThawLayer`
freeze and melt a layer, and `BandRuns` gives what a window draws. `ToTree` and `FromTree` save it.

`StackDraught` is Rankine's rule for a chimney: `HeadPa`, `FuelKgPerHour` and `AirFactor`. Each takes a
`StackDraughtRates`, which your mod fills from its own config.

```csharp
var rates = new StackDraughtRates(0.96f, 0.012f, 18.73f, 0.74738f);
float kgPerHour = StackDraught.FuelKgPerHour(11f, 600f, 20f, 0.372f, 15f, 12f, rates);
float airFactor = StackDraught.AirFactor(kgPerHour / needKgPerHour, rates);
```

Use `MixedGasC` when several flues join one chimney. A `StackRun` is one flue with its turn into the bore, a
`StackInlet` one way into it, listed run by run and in a run the farthest first. An inlet has a gas heat, a
heat in kW it gives to outside air, or a fixed flow. It returns the heat of the mixed gas and sets the flow of
each inlet; `GasKgPerSecond` turns fuel an hour into such a flow. Work it out when an inlet changes, not every tick.

```csharp
StackRun[] runs = [new(2, 1f)];
StackInlet[] inlets = [new(288f, 0.96f, 13f, 24f, 5f), new(20f, 1f, 3.6f, 1f, 2f, HeatKw: 40f)];
Span<float> flows = stackalloc float[2];
float gasC = StackDraught.MixedGasC(new StackBore(9.75f, 1f, 0.6875f), 20f, 0.012f, runs, inlets, flows);
float head = StackDraught.HeadPa(10f, gasC, 20f, rates);
```

## `BEBehaviorFuelBed` - a bed of fuel in a block

One cell's worth of a single fuel, drawn as stacked layers and burned down layer by layer. A blocktype names the behavior
`iiex.BEBehaviorFirebox`; every property is optional.

| Property | Meaning | Unstated |
|---|---|---|
| `layers` | Drawn layers in the cell. | 6 |
| `unitsPerLayer` | Fuel units one layer holds. | 2 |
| `capacity` | Units the whole bed holds, in place of layers times units. | - |
| `minBurnC` | Lowest burn temperature of a fuel it takes, deg C. | 1000 |
| `bedElement` | Shape element group the courses draw under. | `Coke` |
| `layerPrefix` | Name prefix of one course in that group. | `CokeL` |

`SetDefaults(layers, unitsPerLayer, minBurnC)` replaces the unstated 6, 2 and 1000 for every bed in the process, until a
server's next load start returns them; `iiex` sets them from its config. It is process-wide, so an add-on states the
properties it needs in its own blocktype. The bed saves `fireboxUnits`, `fireboxLit` and `fireboxFuel`; the host charges
it with `TryAdd` and burns it with `Consume`. `Lit` follows the `Fire` of the furnace.

A block entity with two beds declares `iiex.BEBehaviorFireplaceBed` (`BEBehaviorSecondFuelBed`) for the second. It takes
the same properties and saves `fireplaceUnits`, `fireplaceLit` and `fireplaceFuel`. It is a `BEBehaviorFuelBed`, so a
search for the first bed has to pass over it.

## `Fire` and `IFurnaceHeat` - what burns

`Fire`, in `ExpandedLib.Industry.Heat`, is the one lit flag of a machine. It lights from a source that has heat, and shows
every source whether it burns. A source is an `IFurnaceHeat`: `HasHeat`, `Give` and `SetLit`. `FuelBeds` is the beds of
one furnace as one source: the fullest bed burns first, an item at a time, and what the stack has drawn short of an item
is `OwedKg`.

`Give` takes a `HeatAsk`, the same want stated two ways: `FullFireHours`, hours at the furnace's rated fire, for a
burner, and `FuelKg`, the fuel the stack draws air for, for a bed. It returns the share it met, 0 to 1. `Fire.Burn` asks
the sources in turn, each for what the ones before it left.

An iiex firebox furnace (puddling, heating, crucible) asks its beds first, then every `IFurnaceHeat` that is the block
entity or a behaviour in one of its firebox cells, or on the principal of a filler standing there. The puddling
furnace's firebox cells take any filler, so another mod's megablock or a behaviour patched onto the firebox can stand
there; the heating furnace's cell takes only the firebox block, so there a patched behaviour is the way in. The share
met scales the air the natural draught draws: a fire half fed settles lower, and one fed nothing goes out. The hot
chamber does not light it again until a flame is held to it, a bed is charged, no source has heat for a tick or the
furnace is loaded again.

```csharp
var fire = new Fire();
var beds = new FuelBeds(code => 1.1f) { Beds = [bed] };
fire.Declare(state, "lit");
beds.Declare(state, "owedKg");

if (fire.TryLight([beds]))
  MarkDirty(true);
// Each tick:
fire.Show([beds]);
if (fire.Lit && !Fire.HasHeat([beds]))
  fire.GoOut([beds]);
else if (fire.Lit)
  share = Fire.Burn([beds], new HeatAsk(hours, kgPerHour * hours));
```

## `TapPort` - one tap-hole of a furnace

`TapPort`, in `ExpandedLib.Industry.Heat`, is the plug of a tap-hole, the pour and its stream. The block entity owns
one per hole, gives it the cell the hole pours into and what takes metal there, and forwards `Build`, `Refresh` and
`Dispose`. A sink is any `ILiquidMetalSink`; it gets nothing while its `CanReceive` answers false, and may also
refuse by leaving the amount as it was. `SkipsCanReceive` names a sink that is offered the metal unasked, so that it
can act on an offer it refuses.

A hole with `Spills` answering true and no sink under it hands the metal to `Floor`, which returns the units that left
the source; `MoltenSpill.Land` puddles them. `SinkLevel` lets the stream end on the metal in the sink. `Declare` saves
`plugged` and the stream's keys, each behind the prefix the host gives. Set `RedrawOnPlug` when the block's mesh shows
the plug.

A wooden floor burns under spilled metal, so a spill needs to know whose it is. Give `SetPlugged(false, uid)` the player
who opens the hole; `OpenedByUid` keeps him until the hole is plugged and is saved as `openedBy`. In `Floor`, pass it on as
the last argument of `MoltenSpill.Land`. `Pour` and `Ignite` take one too. With no uid the fire belongs to nobody and is
not set in a cell under a land claim. In every case a cell in a claim foreign to where the metal left its holder takes no
metal and no fire; `LandClaims.AnyForeign` asks that question for your own code.

```csharp
var tap = new TapPort(this, () => Pos.NorthCopy().Down(), cell => this.BlockEntityAt<MyMold>(cell));
tap.Declare(state, "slag");

tap.SetPlugged(false, byPlayer.PlayerUID);
// Each drain tick on the server:
int poured = tap.TryPour(stack, temperatureC);
```

## `SoakBed` - pieces soaking in a chamber

`SoakBed`, in `ExpandedLib.Industry.Heat`, keeps one heat per place of a bed. The host says what lies where, lays a
heat with `Lay`, drops an emptied place's with `Take` and saves them under its own keys with `Declare`. `Soak` moves
every occupied place toward the chamber's heat: both ways, or with `bothWays` false only up. A piece that keeps its
heat on its item stack needs no bed and takes the up-only law from `SoakBed.Toward`.

```csharp
var bed = new SoakBed(4, place => _laid[place], coldC: 20f);
bed.Declare(state, "heats", "heat0", "heat1", "heat2", "heat3");

bed.Lay(0, 20f);
// Each tick, hours in game hours:
bed.Soak(chamberC, ratePerHour: 2.4f, hours, bothWays: true);
```

## `FuelBedData` - what a fuel is in a bed

An item or block says which fuel it stands for in its `fuelbed` attribute, every field optional:

```json
"attributes": { "fuelbed": { "as": "charcoal", "kg": 0.7, "texture": "mymod:block/biochar" } }
```

`as` is `coke`, `charcoal`, `bituminous`, `anthracite` or `lignite`; `kg` is the mass of one item and
`texture` what a bed of it wears, each in place of what `as` gives. `FuelBedRegistry.For(code)` returns the
`FuelBedData` of a code, filled when a world loads, or null. An unknown `as`, a `kg` of 0 or less and, on a
client, a texture that does not exist are load problems. What each fuel gives, and what a furnace refuses,
is the mod's that reads it.

## `HeatBody` and `BankCurve` - a hot body

Both are in `ExpandedLib.Industry.Heat`, take their rates as arguments and save under the keys you give.

`HeatBody` holds one temperature and the `Ambient` around it. `ReadAmbient` takes the climate now, `Chase`
drives the body toward a target at one rate up and another down, `Cool` lets it fall toward ambient, `Set`
and `Raise` place it, and `Declare` saves it as one float. A body never heated stands at `Ambient` and saves
nothing; `Reset` makes a body one never heated.

`BankCurve` is the fall of a banked hearth by the calendar, so a chunk left unloaded lands on the same
temperature. `Read` gives the temperature now; put it on the body, else the next read starts a new curve.

```csharp
var body = new HeatBody();
var bank = new BankCurve();
body.Declare(state, "hearthTemp");
bank.Declare(state, "bank");

body.ReadAmbient(this, 20f);
body.Chase(1200f, 480f, 480f, hours);
// Cut the air, and each tick after:
body.Set(bank.Read(body, GameTime.NowHours(Api.World), hours, 100f, 18.3f, 500f));
```

## `ChargeColumn` - the charge in a shaft

`ChargeColumn`, in `ExpandedLib.Industry.Heat`, is one shaft column as a list of `ChargeSegment`, index 0
at the raceway end: item code, units, temperature, `BurdenMix` (ore, flux and fuel parts), charging round and
ore. `Push` lays charge on top, `Take` draws it from the bottom, `RiseGasThrough` warms it with the rising
gas and `BandsAt` gives the `ChargeBandRun` stripes one charge block draws. `ToTree` and `FromTree` save it.

```csharp
var column = new ChargeColumn();
column.Push("game:coke", 16, 20f, default);
column.Push("mymod:burden", 32, 20f, new BurdenMix(70f, 10f, 20f));
float topGas = column.RiseGasThrough(1600f, 8f, 0.1f, 16);
List<ChargeSegment> burnt = column.Take(8);
```

## `ChargeShaft` - the columns of a shaft

`ChargeShaft`, in the same namespace, is one `ChargeColumn` at each structure-local `(x, z)` with a
chargeable cell. You give it three functions: the cells, the units one cell holds and whether a code is a
fuel. `NextFor` gives the column with the lowest stock surface that takes a load, `RoundFor` counts the
charging rounds, and `Declare` saves both under your keys.

```csharp
var shaft = new ChargeShaft(
  () => [new Vec3i(0, 0, 0), new Vec3i(0, 1, 0)],
  () => 16,
  code => code == "game:coke"
);
shaft.Declare(state, "chargeCol", "chargeRound", "burdenSinceFuel", () => $"{Block?.Code} at {Pos}");

if (shaft.NextFor("game:coke", null, false, out int room) is { } column)
  column.Push("game:coke", Math.Min(16, room), 20f, default, shaft.RoundFor("game:coke"));
```

## `GlowRelight` and `GlowHold` - the light of hot metal

Both are in `ExpandedLib.Industry.Helpers`. The level comes from `HeatGlow.Light(temperature, lit)` of
`ExpandedLib.Rendering`: the block light of hot metal in six steps of 4, the first at 500 C and one more every
120 C. `GlowHold.Held` takes a rise at once and a fall only after it has lasted 0.1 game hours, so a light that
drops and comes back relights once; `GlowRelight` relights the cells.

The block's `GetLightHsv` reads the level the entity last published. The server publishes a new one, a client
follows the tree, and a removed entity takes its light with it:

```csharp
private readonly GlowHold _hold = new();
private byte _lit;

private void Relight() {
  byte before = _lit;
  _lit = _hold.Held(this, HeatGlow.Light(Temperature, before), before, Relight);
  if (GlowRelight.Apply(Api.World.BlockAccessor, before, _lit, Pos))
    MarkDirty();
}
```

Call `_hold.Resume(this, Relight)` in `Initialize`, `_hold.Save(tree, _lit)` and `_hold.Load(tree, out byte lit)`
with the tree, `GlowRelight.Follow(this, before, _lit, Pos)` after a load and
`GlowRelight.Clear(this, _hold, ref _lit, Pos)` in `OnBlockRemoved`.

## Related pages

- [Multiblock Structures](Multiblock-Structures) - `ExOrientation` drives `SetStructureAngle`.
- [Config System](Config-System) - back `ExContentGate` toggles with a live config value.

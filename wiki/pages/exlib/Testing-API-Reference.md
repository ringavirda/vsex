# Testing API Reference

The full public surface of `ExpandedLib.Testing`, the headless harness that runs a mod's server-side
code under `dotnet test` with no game running. **[Testing Harness](Testing-Harness)** teaches it
from the first line and carries the setup and the worked examples; this page is the one you read
once you know what you are looking for. Signatures are taken from `src/ExpandedLib.Testing/`, and a
test holds this page in step with the assembly, so a type named here exists.

The surface falls into six groups, and a first test needs only the first. `TestWorld` is the fake
world: place a block, tick it, read it back. `Scene` and `SceneDiagram` compose over it when a test
wants a layout rather than a handful of positions. The rigs stand up what is awkward to build by
hand - a multiblock footprint that must complete itself, a machine running over simulated minutes, a
Harmony patch, a law asserted over every subclass of a type. The doubles are stand-ins for the game
objects your code asks for: a player, an inventory, a mod loader, a config tree, a logger, a network
channel. The checks read a mod's shipped content off disk and report what is wrong with it, and the
repo helpers find the trees they read.

The harness's own API still moves between releases, so pin the version your test project builds
against.

## Where things are

| Folder | A test author finds... |
|---|---|
| `World/` | `TestWorld`, `GameWorlds`, `ClientTwin`, `EmptyTreeSweep`, `DrawnCell`, `PooledMesh`, `TestBlocks`, `TestFillings`, `TestLang`, `RealLang`, `VsAssemblyResolver` |
| `Scenes/` | `Scene`, `SceneDiagram`, `SceneGrid` |
| `Rigs/` | `StructureRig`, `StructureTestHooks`, `MachineRig`, `MachineTestHooks`, `RegistryLawScanner`, `ResourceInvariant<TState>`, `StaticStateCollection`, `HarmonyFixture` |
| `Doubles/` | stand-ins: `StubNetwork`, `TestNetworkBlock`, `NetworkNodeTestHooks`, `CapturingNode`, `SeverableNode`, `OrientableNode`, `RccFake`, `TestMemberBlockEntity`, `MechPower`; supported doubles: `TestPlayer`, `TestWindow`, `TestInventory`, `TestModLoader`, `WorldConfigBag`, `ModConfigFiles`, `RecordingLogger`, `TestChannels`; the log rule: `FailOnWarningsAttribute`, `FailOnWarningsException` |
| `Setups/` | `OffHandRule`, `SetupFile`, `SetupScene`, `ISetupPlacer`, `SetupPlacers`, `SetupCases`, `SetupCaseRow`, `SetupRunOptions`, `SetupStarts`, `SetupTheoryAttribute`, `SetupTheoryDiscoverer` |
| `Checks/` | the content validators: `AnimatorClips`, `AxisSigns`, `BlockSignalCensus`, `BreakSample`, `ChatText`, `CheckHelperAttribute`, `CodeLiterals`, `CodePrefixCollision`, `CommentStyle`, `CostSelectorOverlap`, `CraftWalk`, `DeadKeys`, `DefinitionAssets`, `DefinitionCatalogue`, `DefinitionCodes`, `DefinitionGoldens`, `DefinitionJson`, `DefinitionLocations`, `DefinitionParity`, `FindingLists`, `GiveUse`, `GridRecipes`, `GuardOfAttribute`, `HandbookFiles`, `HarnessUse`, `Holdable`, `LangCallSites`, `LangCoverage`, `LangKeys`, `LangParity`, `LayoutTable`, `LayoutWildcards`, `LoopingAnimations`, `MachiningChecks`, `MegablockFrames`, `MegablockReach`, `MultiblockCodes`, `NetworkNodeContract`, `OpenLayoutCells`, `PinnedNetworkNodes`, `PlantedDefectAttribute`, `PlantedDefects`, `Premise`, `PressureVesselGate`, `RawText`, `RecipeCodes`, `ReferencedCodes`, `SelectorCoverage`, `SelectiveElements`, `ShapeExtents`, `ShapeTextures`, `ShippedJson`, `SoundUse`, `SourceLaws`, `StageWildcards`, `StructureBreaks`, `TooltipWidth`, `TreeKeys`, `VanillaToolTiers`, `VariantLiterals`, `WikiParity` |
| `Laws/` | the block laws: `BlockLaws`, `PlacementLaw`, `BreakLaw`, `MultiblockLaw`, `MultiblockLayoutLaw`, `MegablockLaw`, `DrawLaw`, `SectionLaw`, `DriveLaw`, `FacingLaw`, `StageSoundLaw`, `ControlLaw`, `BoxPurposeLaw`, `EmptyCellLaw`, `InfoLaw`, `StatusLaw`, `ReloadLaw`, `NeighbourLaw`, `NetworkLaw`, `PortReloadLaw`, `InteractionLaw`, `HelpLaw`, `ContainerLaw`, `RefusedBreakLaw`, `ProtectionLaw`, `ClipLaws`, `MirrorLaw`, `NameLaw`, `OccupiedLaw`, `RawTextLaw`, `ReadingsLaw`, `WorldEditLaw`, `HeatLaw`; the item law `StorageLaw` |
| `Repo/` | `RepoPaths`, `RepoManifest`, `ReleasedHistory`, `ReleasedCodes`, `ReleasedVersions`, `ReleasedCodeDebt`, `BlockCodeEmitter`, `StorageEmitter`, `RepoCheckSource` |
| `Views/` | `ViewDump` |
| `Gui/` | `WindowRig`, `WindowFrame`, `WindowDraw`, `WindowLayout` |
| (root) | `ReflectionHelpers` |

## `TestWorld`

The fake world a test starts from: an in-memory store of blocks and block entities, a live
`BlockNetworkModSystem`, and the game's accessors and core APIs faked with NSubstitute behind them.
One per test. Disposing it deletes the temp config directory it wrote; everything else it holds is
in memory and goes with it.

```csharp
public sealed class TestWorld : IDisposable
{
    public TestWorld();

    // State:
    public Block Air { get; }
    public BlockNetworkModSystem Networks { get; }
    public IBlockAccessor Accessor { get; }
    public IServerWorldAccessor World { get; }   // Side answers Server
    public IGameCalendar Calendar { get; }
    public ICoreServerAPI Api { get; }
    public ICoreClientAPI ClientApi { get; }     // its World: Side answers Client, the same block store, client twins for block entities, and the same Log
    public List<ItemStack> Drops { get; }
    public RecordingLogger Log { get; }          // wired as Api.Logger and World.Logger
    public WorldConfigBag Config { get; }        // wired as World.Config
    public TestModLoader Mods { get; }           // wired as Api.ModLoader; "exlib" enabled by default
    public ModConfigFiles ConfigFiles { get; }   // backs Api.LoadModConfig/StoreModConfig; deleted on Dispose
    public bool BreakRunsBlockHooks { get; set; } // BreakBlock runs the block's OnBlockBroken; default true
    public bool RunsRemovalHooks { get; set; }   // SetBlock/RemoveBlockEntity run the removal hooks; default true
    public bool SpawnInitializesBeforeRegistering { get; set; } // a spawned block entity is initialised before its cell answers it; default false

    // Shared use:
    public void MarkSwept();                     // keeps the world as it is for Sweep; its Rand starts anew
    public string? Sweep();                      // back to the mark: null, or what cannot be put back and the world is spent

    // Setup:
    public TestWorld Attach(BlockEntity be);
    public TestWorld Initialize(BlockEntity be);
    public TestPlayer Player(string uid = "test", string name = "Tester");
    public void AddPlayer(string uid, IPlayer player);   // PlayerByUid(uid) answers it; an IClientPlayer to read a client's refusal
    public TestWorld RegisterNetwork(string networkType, Func<BlockNetworkModSystem, BlockNetwork> factory);
    public TestWorld Place(BlockPos pos, Block block, BlockEntity? be = null);   // a ForFluidsLayer block goes to the fluid layer
    public TestWorld PlaceNode(BlockPos pos, string networkType, string orientation, int id = 1);
    public TestWorld PlaceMemberBlock(BlockPos pos, string networkType, string connectors, int id = 899);
    public TestWorld PlaceFiller(BlockPos pos, FillerBehavior[]? hosted = null, BlockPos? principal = null);
    public TestWorld PlaceFillerNode(BlockPos pos, string networkType, string orientation, BlockPos? principal = null);
    public TestWorld RegisterBlockEntityFactory(string classname, Func<BlockEntity> factory);
    public TestWorld RegisterBlockEntityBehaviorFactory(string classname, Func<BlockEntity, BlockEntityBehavior> factory);   // beside a real registry too; wins over a class of that name
    public T StartModSystem<T>() where T : ModSystem;               // builds it, runs Start(Api), adds it to Mods
    public TestWorld Register(Block block);                        // a block without Sounds gets empty ones, as the engine gives
    public TestWorld RegisterClasses(params Assembly[] assemblies);   // every [*Register] block/BE/item/behaviour class, real registry
    public TestWorld RegisterClass(string key, Type type);           // one class, e.g. a vanilla "Animatable"
    public Block DefineBlock(ExBlockDef def, DefinitionCodes.Registered variant);
    public TestWorld LoadAssets(string modPath, string? gamePath = null);   // a mod's real assets through the game's loader
    public TestWorld LoadAssets(IReadOnlyList<string> modPaths, string? gamePath = null);   // several mods in load order, patches applied
    public TestWorld LoadAsGame(IReadOnlyList<string> modPaths, string? gamePath = null);   // LoadAssets plus every survival type, the mods' and survival's shapes and textures, OnLoaded of every block and item outside the game domain, and each system's AssetsFinalize
    public TestWorld LoadAsShipped(IReadOnlyList<string> modPaths, string? gamePath = null);   // LoadAsGame with the release override and EXLIB_RELEASE cleared, so each mod's ExShips declaration decides what registers
    public (int Loaded, int Failed) LoadRecipes();   // after LoadAssets or LoadAsGame: the game's recipe loader over the load's recipe files, then the recipe-cost pass
    public GridRecipe Received(GridRecipe recipe);   // the recipe as a client receives it: through the game's own packet, a tool as Consume false
    public void ReceiveRecipes();                    // World.GridRecipes replaced by what a client receives
    public IReadOnlyList<SmithingRecipe> SmithingRecipes { get; }     // what LoadRecipes kept; grid recipes land in World.GridRecipes
    public IReadOnlyList<ClayFormingRecipe> ClayFormingRecipes { get; }
    public Item RegisterItem(string code, float meltingPoint = 0f);
    public Item? GetItem(AssetLocation? code);
    public Item? GetItem(int id);
    public TestChannels Channels(string channelName);   // memoised; also what Api/ClientApi.Network.RegisterChannel hands out
    public TestWorld ClientAssets(string domain, string directory);   // a domain's shapes for the client twins, read from directory; before the domain's first read
    public bool ClientTesselates { get; set; }   // ClientApi.Tesselator is the game's own shape tesselator; false (the empty-mesh stub) by default

    // Store access (what was placed, loaded or not; the accessor reads through the chunk gate):
    public Block GetBlock(BlockPos pos);                     // the solid layer, else the fluid layer, else Air
    public Block GetBlock(BlockPos pos, int layer);          // one BlockLayersAccess read; MostSolid skips liquid water
    public BlockEntity? GetBlockEntity(BlockPos pos);

    // Chunk loading:
    public TestWorld UnloadChunkAt(BlockPos pos, bool unloadEntities = false); // hide that chunk from Accessor; true also saves, unloads and drops its block entities
    public TestWorld LoadChunkAt(BlockPos pos);              // bring it back, with new block entities read from the trees of the unloaded ones
    public bool IsChunkLoaded(BlockPos pos);

    // Fast-forward:
    public IReadOnlyList<BlockPos> FastForwardGroupOf(BlockPos pos);   // the member positions of the group holding pos; empty when it is in none
    public int ReplayedSteps(BlockPos pos);                  // the replay steps that group has run; 0 when it is in none

    // Graph:
    public void AddNode(BlockPos pos, string networkType);
    public void RemoveNode(BlockPos pos);
    public BlockNetwork? NetworkAt(BlockPos pos);

    // Time:
    public void Tick(int seconds = 1);                       // drives BlockNetworkModSystem.ListenerTick in five 200 ms fires per second
    public void FireBlockEntityTicks(float dt = 1f, int times = 1);   // fire RegisterGameTickListener callbacks, World's too, then advance sim time dt seconds per time and fire the delayed callbacks that come due; only RegisterCallback(Action<float>, int) is captured, the other overloads return 0 and never fire
    public void AdvanceDays(double days);
    public void AdvanceHours(double hours);                  // the calendar forward, no ticks
    public const double GameHoursPerSecond = 1.0 / 120.0;    // one real second at the default calendar

    // Lifecycle:
    public void Dispose();   // deletes ConfigFiles's temp directory; everything else is in-memory
}
```

`PlaceNode` and `PlaceMemberBlock` place a cell *and* register it, by running the real
`BlockEntity.Initialize` whose membership behaviour registers itself -  so neither needs, or tolerates,
a following `AddNode`. Both require a prior `RegisterNetwork` for the type. `PlaceNode` places a
`TestNetworkBlock`; `PlaceMemberBlock` places a plain `Block` whose membership states its own
connector faces, for the cell that is a node only because it carries one.

`PlaceFiller` places a mega-block footprint cell - the shared `BlockStructureFiller` over a
`BlockEntityStructureFiller` - hosting whatever behaviours it is given, built through the class
registry (`RegisterBlockEntityBehaviorFactory`) exactly as the game builds them from
`[BlockEntityBehaviorRegister]`. `PlaceFillerNode` is that cell declaring one network membership:
`orientation` is one side letter, or two naming an opposite pair for a cell a run passes through.

Each API answers its own side: `World.Side` is Server, and `ClientApi.World` is a client world whose
`Side` is Client, reading the same block store as `Accessor` with block entities answered by the client twins
stood through `ClientTwin.Stand` (null where none stands), and the same calendar, config, logger and block and
item lookups. Its `World.Blocks` and `World.Items` list the registered ones, its `ClassRegistry` is the one `Api`
answers, and `ClientApi.Input.HotKeys` holds `sneak` and `shift` on Shift and `ctrl` on Ctrl.
Code handed `Api` runs its server branch and code handed `ClientApi` its client branch, so a test
picks its side by the API it passes.

`Accessor` runs what the engine runs when a cell is broken or cleared. `BreakRunsBlockHooks` (on by
default) makes `BreakBlock` run the block's own `OnBlockBroken` with the breaking player and drop
multiplier; off, `BreakBlock` runs the block entity's `OnBlockBroken` and `OnBlockRemoved` and clears
the cell. `RunsRemovalHooks` (on by default) makes `SetBlock` over a different block first run the
replaced block's `OnBlockRemoved`, and `RemoveBlockEntity` run the entity's `OnBlockRemoved` and drop
it; off, a replaced cell's hooks never run and `RemoveBlockEntity` does nothing. `ExchangeBlock` puts
the new block in the cell, keeps the cell's block entity and then runs its `OnExchanged` with the new
block, as the engine's does. `SetBlock` with an `ItemStack` (what `TryPlaceBlock` and `DoPlaceBlock`
reach) writes the cell and runs the block's `OnBlockPlaced` with that stack, which spawns the block
entity once through `SpawnBlockEntity` and hands it the stack; a block in the fluid layer runs no
`OnBlockPlaced`. A spawned entity answers `GetBlockEntity` throughout its `Initialize`; with
`SpawnInitializesBeforeRegistering` on, as in the engine, the cell answers it only after `Initialize`
returns, and a setup scene runs that way. The block's own break
hooks reach its block entity only through `EntityClass` and spawn particles through the block's
`api`, so a hand-configured block that is broken needs both, as the engine's blocks have them.

`RegisterBlockEntityBehaviorFactory` builds the named block-entity behaviour for the entity it is
handed, through `Api.ClassRegistry` and `World.ClassRegistry`. It works beside a real class registry
(`RegisterClasses`/`RegisterClass`) as well, whether the factory is registered before or after the
registry exists: the factory wins over a registered class of the same name, and a later factory for
a name replaces the earlier. Once a real registry exists, `Api.ClassRegistry` is an object forwarding
to it rather than the `ClassRegistryAPI` instance itself.

`Accessor.GetBlockEntity<T>(pos)` answers as the untyped read does: the entity cast to `T`, and null
when the cell is empty, its chunk is away, or the entity is not a `T`.

In a world holding a class registry (`RegisterClasses`/`RegisterClass`), `Place` logs a Warning when
the block names an `EntityClass` and the placed entity's type is registered under another name.

`RegisterClasses` puts every block, block entity, item, block behaviour, block-entity behaviour and
collectible behaviour class an assembly registers into a real class registry under the key the game registers it by; classes of
other kinds are skipped. From then on `Api.ClassRegistry` and `World.ClassRegistry` answer from it,
and a block entity the accessor spawns without a `RegisterBlockEntityFactory` factory comes from it
with the behaviours its block declares. The accessor's `SpawnBlockEntity`, which a block's
`OnBlockPlaced` calls, runs the spawned entity's `OnBlockPlaced` with the placing stack, as the engine's
does. `DefineBlock` stands up one variant of a code-first definition
as the game registers it: `*ByType` keys and `{group}` placeholders resolved by vanilla's own
resolver, the block built through `BlockType.CreateBlock`, given a fresh id (from 40000) and this
world's api, registered, its `drops` resolved and its `OnLoaded` run. It throws
`InvalidOperationException` before `RegisterClasses` or `RegisterClass` has run.

`LoadAssets` loads a mod's folder through the game's own asset manager and object loader and
registers the blocks and items it resolves, reading the install's survival world properties, so a
variant group's `loadFromProperties` expands as in game; the vanilla mods' classes are registered first, so a
vanilla-only load logs no Warning or Error, and each load starts as a server's does, with exlib's
own `ExModuleModSystem.StartPre`, which empties `ExDefinitions` and every other per-world registry.
Every exlib mod system then runs its `Start`, so `exlib.*` classes resolve; every system the load
started, the mod's own included, is disposed when the load ends. Each block and item it registers gets
an id of its own, as the engine gives one, and the load's classes go into the world's own class
registry, so a loaded block set through `Accessor.SetBlock` spawns its block entity with its declared
behaviours; a block's api, resolved `drops` and `OnLoaded` are left to the caller. It
throws `InvalidOperationException` when no game install or `modinfo.json` resolves, or when a mod
that is not `"type": "content"` has no compiled dll under `bin/`. See
[Real assets](Testing-Harness#real-assets-testworldloadassets).

`LoadAssets(modPaths)` loads several mods as one game does, the list order being the load order,
and `LoadAssets(modPath)` is the list of one. Every listed mod's assets go into one asset manager and
every listed mod joins `Mods`, with its version and `modinfo.json` dependency ids, before anything
starts; each mod's systems start in list order after exlib's. Each listed mod is preceded by the mods its
`modinfo.json` `dependencies` name, other than `game`, `survival` and `creative`, whose folder `RepoPaths.Assets`
finds for the id and which are not listed already, so exlib's own assets load for a mod that depends on it,
from `exlib/` of the test output when the repository holds no exlib;
a dependency whose folder cannot be read is skipped. The game's own `ModJsonPatchLoader`
then applies every listed mod's patches, whichever mod is listed first, and the object loader runs
once. A patch's `dependsOn` is met by exlib and the listed mods (and any id `Mods` held before the
load), never by `game`, `creative` or `survival`; its `condition` reads `Config.Tree` as it stands
when the load starts; the loader's "JsonPatch Loader: ..." summary lands in `Log` as a Notification.
Each `game:` file a listed mod's patch names without a wildcard is read from the install's
`assets/survival` into the load, whatever the patch's conditions, and its types load and register
beside the mods'; no other survival type loads unless `SetupScene` names its code, and a wildcard `game:` target brings in no file.
A patch that appends a clip to the game's `seraph-faceless` shape and an entry to the player's animation list is applied to both, so the view gates pose and read the clip it adds.
A named file the install lacks is logged by the loader as "File ... not found", an Error, and the load
goes on. The ExpandedLib.Testing package depends on Newtonsoft.Json 13.0.4, which the game's patch
loader needs over the 13.0.1 a test host brings; a consumer's test project adds nothing. It also
throws `InvalidOperationException` when VSEssentials no longer holds the patch or object loader.

`LoadAsGame(modPaths)` loads as `LoadAssets(modPaths)` does and goes on as a running server does:
every survival blocktype and itemtype loads (the files it cannot read are left out), the listed mods'
and survival's shapes and textures go into the asset manager that `Api.Assets` then answers from, and
each started system's `AssetsFinalize` runs in `ExecuteOrder` order, ties in start order, so the
shared catalogues are loaded as they are in game. A shape or texture is read from its file when it is
first asked for. Like `LoadAssets` it empties every per-world registry for the whole test process, so a
test assembly that seeds one re-seeds it after the call, and the tests that call it run in one
non-parallel collection. A system whose `AssetsFinalize` throws ends the load with its exception.

`LoadAsShipped(modPaths)` loads as `LoadAsGame` does with the release override and the `EXLIB_RELEASE` value
cleared for the load, so each mod's `[assembly: ExShips]` declaration decides which definitions register, and
asset files marked with a withheld release (`[assembly: ExReleaseAssets]`) are dropped before the patch loader
runs. The harness otherwise ships every release (`ExReleases.Override = "*"`, set when the harness loads); both
are restored when the load ends, on a throw too, so `ExDefinitions.Blocks` read afterwards shows every def again and the world's own
registries hold the shipped set.

`LoadRecipes()` runs after `LoadAssets` or `LoadAsGame` (both leave `Api.Assets` answering from the load's
asset manager) and throws `InvalidOperationException` before either. It runs the game's own
`RecipeLoader.LoadRecipe` over `recipes/grid`, `recipes/smithing` and `recipes/clayforming`, so a wildcard
ingredient expands to one recipe per match and resolves against the registered items, the mods' code-first
recipes included; the game's grid recipes (`assets/survival/recipes/grid`) load beside them, and one whose
ingredients or output the load did not register fails quietly into the count, with no line in `Log`; the game's
smithing and clay forming recipes are not mirrored. The smithing and clay forming recipes it kept are
registered through `RegisterSmithingRecipe` and `RegisterClayFormingRecipe` of the `RecipeRegistrySystem` in
`Mods` (registered when the world has none), so `Api.GetSmithingRecipes()` and `Api.GetClayformingRecipes()`
answer them, and a second call takes its earlier ones out first. Grid recipes land in
`World.GridRecipes` on the server and client worlds, smithing and clay forming in `SmithingRecipes` and
`ClayFormingRecipes`, and both worlds answer `FastSearchRecipesByIngredient` with one dictionary, which a
resolved ingredient reads its stack through. It returns the recipes kept and the recipes that failed to
resolve, over the three kinds; a failure is a count, never a throw, and a mod's recipe the load dropped for lacking a stack is also a warning in `Log`. A second call empties
the lists first. The recipe-cost pass then runs at each registered profile's selected level. Before the recipes load,
every item and block not yet loaded gets `OnLoadedNative(Api)`, as the game gives each one, since a recipe's
`Matches` reads the collectible's api.

`UnloadChunkAt` models a chunk unload as the walk sees one: every cell in the chunk holding that
position reads back as air, its block entities as `null` and `GetChunkAtBlockPos` as `null`, while the
store keeps everything so `LoadChunkAt` restores the chunk exactly. Chunks are real
`GlobalConstants.ChunkSize` (32) cubes, so a fixture that wants a boundary between two adjacent cells
must straddle one.  Not to be confused with `Unload(pos)`, which is the *other* half - one block
entity running its own `OnBlockUnloaded` and being dropped, with the cell left readable.

With `unloadEntities: true` the unload is the game's: each block entity in the chunk is written to its
tree, sent `OnBlockUnloaded` and dropped. `LoadChunkAt` then brings each back as a new instance through
the path `Reload` uses (`FromTreeAttributes`, then `Initialize`), reading every one before it initializes any,
as the game does, so a test sees what a member does when its partner leaves and returns. Setting the cell to air before `LoadChunkAt` brings back nothing there.

`Tick` advances the network simulation through the manager's real `ListenerTick` in the server
listener's 200 ms fires, five per second, so each network steps at its type's interval
(`NetworkFamily.StepMs`, else `StepIntervalMs`) and any
connectivity review an unloaded chunk suspended resumes before `OnTick` is dispatched; `FireBlockEntityTicks`
fires the listeners block entities registered via `RegisterGameTickListener` (captured from the fake
event API).

## `GameWorlds`

The one world `TestWorld.LoadAsGame` built last, so the tests of a collection share a load. Not
thread-safe across worlds: the classes that use it run in one collection with
`DisableParallelization`. See [Testing-Harness](Testing-Harness).

```csharp
public static class GameWorlds
{
    // The held world for this mod list, gamePath and variant, else a new load; register runs before
    // the load and restore after it. The caller never disposes it.
    public static TestWorld Get(IReadOnlyList<string> modPaths, Action<TestWorld>? register = null,
        string? gamePath = null, Action<TestWorld>? restore = null, string variant = "");
    public static void Release();                // disposes the held world; the next Get loads anew
}
```

## `ClientTwin`

```csharp
public sealed class ClientTwin
{
    public static ClientTwin[] Stand(TestWorld world, params BlockEntity[] servers);
    public BlockEntity Server { get; }
    public BlockEntity Twin { get; }
    public AnimatorBase? Animator { get; }   // the twin's BEBehaviorAnimatable animator; null without one
    public BEBehaviorMotion DrawMotion();     // the chunk takes the still body, the motion parts reach the renderer
    public bool Sync();                       // applies the server's tree when the server marked it dirty
    public void Frames(float dt, int n);      // the world's client frame clock: ticks, then renderers by stage
}
```

`Stand` makes a client twin of each server entity, a new instance of its class read from the
server's tree, and initialises each against `ClientApi`, so the block's own client branch builds its
animator in the client's object cache. Main-thread tasks are recorded and never run; `Frames` fires
the renderers that are `AnimationUtil`s or come from an `ExpandedLib` namespace, and the tick listeners whose interval has come due.
A delayed callback a twin registers is not on the frame clock: it comes due with the world's
`AdvanceBlockEntityTime`, as a server entity's does.

The client has a mod loader of its own, built the first time a twin asks for it: it lists the mods
`Mods` lists then, and holds a `MechanicalPowerMod` started on `ClientApi`, a different instance from the
server's, so a networked mechanical-power twin never joins the server's network. A mod system registered
in `Mods` is not visible to a twin. While `ClientTesselates` is on, `ClientApi.BlockTextureAtlas` answers
every location with one stand-in rectangle; with it off the atlas is an empty substitute. The twin's tesselator
puts an item's own textures (`TesselateItem` without a texture source, `GetTextureSource(Item)`) on a stand-in item
atlas, and every other texture source on the block atlas.

## `DrawnCell`

```csharp
public sealed class DrawnCell
{
    public const double Tolerance = 1.0 / 16;
    public static DrawnCell Of(ClientTwin twin);
    public static DrawnCell Of(TestWorld world, BlockPos pos);     // stands a twin when none stands there, and runs it three 1/30 s frames
    public static DrawnCell WithParts(TestWorld world, BlockPos pos); // Of, with the BEBehaviorMotion parts at their pose; carried attachments left out
    public BlockPos Pos { get; }
    public Block Block { get; }
    public bool SkipsBlockMesh { get; }                  // OnTesselation returned true
    public Exception? Threw { get; }                     // thrown by OnTesselation
    public Exception? BlockMeshThrew { get; }            // thrown by the block's own mesh
    public IReadOnlyList<PooledMesh> Meshes { get; }     // kept meshes, cell-local blocks
    public int Vertices { get; }
    public int Indices { get; }
    public Cuboidd? Bounds { get; }                      // null when no vertex
    public IReadOnlyList<string> TextureKeys { get; }
    public bool AnimatorDraws { get; }                   // an animation runs or eases out
    public bool RedrawMarked { get; }                    // MarkBlockDirty since the last draw; reading takes the mark
    public IReadOnlyList<BlockPos> Footprint { get; }    // cells relative to Pos
    public int VerticesOutside { get; }
    public double Overshoot { get; }
    public bool DrawsNothing { get; }                    // no kept index and no animation
}

public readonly record struct PooledMesh(MeshData Mesh, int Lod, bool FromBlock);
```

What the game's chunk tesselator keeps for one cell, read with `TestWorld.ClientTesselates` on. For the draw
types `JSON`, `JSONAndWater` and `JSONAndSnowLayer` the entity's `OnTesselation` is called with a recording
mesh pool and the game's own `ShapeTesselator`: true keeps the pooled meshes only, false adds the block's own
mesh, a throw other than `RetryTesselationException` is kept in `Threw` and the block's own mesh is added after
the pooled ones. Any other draw type never calls the entity and draws the block's own mesh, empty for `Empty`
and for a block with no shape. Shapes are read from the client assets of the world; texture sources answer every
key with one rectangle and the keys asked are in `TextureKeys`, with the locations asked of the block atlas;
a key asked of a block or item that declares textures but neither that key, nor one of its own shape's, nor `all`
fails the draw with `InvalidOperationException`, as the game draws that face white. A pooled
mesh with a face whose texture is not on the block atlas (an item mesh from `TesselateItem`, not
`ExChunkMesh.OfItem`) throws `RetryTesselationException` as the game's pools do, and `Of` lets it pass: the chunk
would requeue. The footprint is the cell, the filler cells that
name it as principal, and the layout cells of a completed multiblock anchor; a vertex farther than `Tolerance`
(one voxel) from every footprint cube, or with a NaN coordinate, is outside. A block may declare how far its
drawing reaches beyond its cell in `attributes.drawReach`, an object of `up`, `down` and `sides` in blocks (each 0
when absent, `sides` on both horizontal axes), taken from its drawing; every footprint cube grows by it before
`Tolerance` applies, so a drawing beyond the declared reach is outside. `Of` throws
`InvalidOperationException` while `ClientTesselates` is off, and a shape in the obj or gltf format or a texture
voxelization is refused with `NotSupportedException` (in `BlockMeshThrew` for the block's own mesh). A large
machine's principal cell gives its body whole, since the game cuts it inside the tesselator, while each filler
cell gives the section it draws.

`Of(world, pos)` stands the twin when none stands at `pos` and runs three client frames of 1/30 s on that
twin alone, so a pose an entity starts from its first tick is running at the draw; the ticks and renderers
of other twins do not run, and the world's client clock advances. A twin already standing is drawn as it is,
without `Sync`. `Overshoot` is the farthest a vertex counted in `VerticesOutside` lies from the footprint, 0
when none is counted.

## `Scene`

A composition layer over `TestWorld`, for a test that needs a layout rather than a few
positions: queue blocks, nodes and machines, then advance them together and read state back. The
world underneath stays reachable as `World`.

```csharp
public sealed class Scene
{
    public TestWorld World { get; }

    public Scene Network(string type, Func<BlockNetworkModSystem, BlockNetwork> factory);
    public Scene Block(BlockPos pos, Block block);
    public Scene Node(BlockPos pos, Block block, BlockEntity be, string networkType);
    public Scene Machine(BlockPos pos, Block block, BlockEntity be);
    public Scene Fill(BlockPos a, BlockPos b, Block block);
    public Scene Build();                                    // add all queued nodes to the graph (call once)
    public int Second { get; }                               // seconds Step has run, from 0
    public Scene At(int second, Action action);              // once, before that second's ticks
    public Scene Every(int period, Action action, int first = 0); // at first, then every period seconds
    public void Step(int seconds = 1);                       // per second: due actions, BE ticks, network ticks
    public TNet? NetworkAt<TNet>(BlockPos pos) where TNet : BlockNetwork;
    public TBe? EntityAt<TBe>(BlockPos pos) where TBe : BlockEntity;
}
```

Flow: `Network(...)` -> `Block`/`Node`/`Machine`/`Fill(...)` -> `Build()` once -> `At`/`Every` ->
`Step(...)` -> query with `NetworkAt<T>` / `EntityAt<T>`.

`At` and `Every` schedule against `Second`: an action due at second `t` runs before the ticks that
take the clock from `t` to `t + 1`, and actions due at one second run in the order they were
scheduled. A second already passed throws `ArgumentOutOfRangeException`, as does a period below 1;
a null action throws `ArgumentNullException`.

## `SceneDiagram`

Turns an ASCII drawing into placements, so a fixture shows the shape it builds instead of listing
coordinates. A glyph registered with `On` runs its placement action for every cell that carries it.
Columns advance +X, rows advance +Z; each `Layer` sits at a fixed Y; `Stack` indexes layers
bottom-to-top.

```csharp
public sealed class SceneDiagram
{
    public SceneDiagram On(char glyph, Action<BlockPos> place);
    public SceneDiagram Layer(string ascii, int y = 0, int originX = 0, int originZ = 0);
    public SceneDiagram Stack(int baseY, int originX, int originZ, params string[] layers);
    public SceneDiagram Stack(int baseY, params string[] layers);
}
```

## `VsAssemblyResolver`

```csharp
public static class VsAssemblyResolver
{
    public static void Register();   // idempotent; hooks AppDomain.AssemblyResolve for the game DLLs
}
```

Resolves the install from `[AssemblyMetadata("GameInstallEnv")]` (env var such as `VINTAGE_STORY`,
`VINTAGE_STORY_121`) or by walking up to `.game/<slug>` (slug from `[AssemblyMetadata("GameSlug")]`,
e.g. `1.22`). Probes the install root, `Lib/` and `Mods/`. Call from a `[ModuleInitializer]` before
any test type loads. The harness itself also has an internal module initializer that calls it, but
your test project should call it (plus `TestLang.Init`) explicitly - that is the established pattern.

## `TestLang`

```csharp
public static class TestLang
{
    public static void Init();   // idempotent; registers an echo-the-key "en" translation service
}
```

Returns the key unchanged from `Lang.Get`, so assert on numeric payloads, not localized labels.

## `ReflectionHelpers`

```csharp
public static class ReflectionHelpers
{
    public static void SetProperty(object target, string propertyName, object? value);
    public static void SetField(object target, string fieldName, object? value);
    public static object? GetField(object target, string fieldName);
    public static object? Invoke(object target, string methodName, params object?[] args);
}
```

All four walk the base-class hierarchy and reach non-public members. Prefer a named seam where one
exists: the name in the string here is checked at run time, so a rename leaves a test that fails
somewhere far from the cause.

## `TestBlocks`

```csharp
public static class TestBlocks
{
    public static T Configure<T>(T block, string code, int id, params (string key, string value)[] variants) where T : Block;
}
```

Assigns `Code` and `BlockId`, populates `VariantStrict` from the pairs, and wraps it in a relaxed
dictionary (absent keys return `null` instead of throwing). Returns the block for chaining - this
is how you build blocks without the asset-load pipeline.

```csharp
var pipe = TestBlocks.Configure(new BlockPipe(), "iiex:pipe-cast-straight-ns", id: 1,
    ("material", "iron"), ("type", "straight"), ("orientation", "ns"));
```

## `TestFillings`

```csharp
public static JToken Declare(JToken mold);
```

Fillings a test types as boxes instead of drawing them. `Declare` takes `cavity` and `feeds` out of every station entry
of the object's `stations` array, changed in place, and stands them as the `Metal` of the entry's shape until the next world loads;
those of the entry's `right` go to its `-right` twin. A shape name the repository's assets already hold throws
`InvalidOperationException`.

## `EmptyTreeSweep`

```csharp
public static class EmptyTreeSweep
{
    public static IReadOnlyList<Type> BlockEntityTypes(params Assembly[] assemblies);
    public static IReadOnlyList<Block> BlocksOf(TestWorld loaded, Type type);
    public static IReadOnlyList<string> Run(Type type, Action<TestWorld, BlockEntity>? prepare = null, Block? block = null);
}
```

`BlockEntityTypes` lists the concrete `BlockEntity` classes carrying `[BlockEntityRegister]` in the
assemblies, the types `EntityRegistry.RegisterAll` registers, so a new type joins a sweep without a
hand list. `BlocksOf` lists the blocks of a loaded world (`TestWorld.LoadAsGame`) whose `EntityClass`
resolves to a type. `Run` creates one in a fresh `TestWorld` on the `block` it is given, or a plain one, loads it from an empty
`TreeAttribute` and initialises it on the server side, then loads and initialises a client twin of it
from an empty tree, as a save written before the type's members existed would load. Straight after each
load, before any initialiser runs, every `[Persist]` member must equal what a new instance holds. It
returns one line per failure, `<step>: <exception or member>` with the top three stack frames for an
exception, and an empty list when the type is clean. Each Warning, Error and Fatal the world logs is a
`log:` line, so a node that logs "names no network type" and joins no graph fails the sweep whether or
not the caller carries `FailOnWarnings`. `prepare` runs once the entity is placed and supplies what the
type cannot stand without, for example `world.RegisterNetwork` for a pipe. Given a block from
`BlocksOf`, the entity is built as the game builds it on that block, so the block's class, variants,
attributes, shape and declared behaviours run and the behaviours load from the same empty tree; a sweep
of a mod runs each type on every block `BlocksOf` lists, and on the plain block when it lists none.

```csharp
[Theory, MemberData(nameof(Types))]
public void Loads_from_an_empty_tree(Type type) =>
    Assert.Empty(EmptyTreeSweep.Run(type, (w, _) => w.RegisterNetwork("pipe", s => new PipeNetwork(s))));
```

## Test doubles (`Doubles/`)

Concrete stand-ins for the parts of a network graph, so a test about topology - what merges, what
splits, what a cut does - runs before your own node and network types exist, and without dragging
gameplay state into it.

### `StubNetwork : BlockNetwork`

Medium-less concrete network for exercising the graph engine (add/remove/merge/fracture/rebuild)
without gameplay state.

```csharp
public sealed class StubNetwork : BlockNetwork
{
    public StubNetwork(BlockNetworkModSystem system, string networkType = "test");
    public override string NetworkType { get; }
    public string? Tag { get; set; }   // arbitrary marker that survives merge/split/inherit - assert state propagation
    public override void OnMerge(BlockNetwork other, IBlockAccessor world);
    public override void OnSplitFragment(BlockNetwork original, IBlockAccessor world);
    public override void InheritStateFrom(BlockNetwork source);
    public override void OnTick(IBlockAccessor world, float dt, BlockNetworkModSystem manager);   // empty
}
```

### `TestNetworkBlock : BlockNetworkNode`

Minimal concrete node block with a configurable connector set; bypasses asset loading.

```csharp
public sealed class TestNetworkBlock : BlockNetworkNode
{
    public override string NetworkType { get; }
    public override Dictionary<string, string[]> AllowedOrientations { get; }
    public static TestNetworkBlock Create(string networkType, string orientation, int id, string? code = null);
}
```

The `orientation` string is the connector set (`"ns"`, `"we"`, `"nswe"`). Default code is
`test:{networkType}-{orientation}-{id}`.

### `NetworkNodeTestHooks`

```csharp
public static class NetworkNodeTestHooks
{
    public static void SetNetworkTypeForTest(this BlockNetworkNode node, string type);
    public static void ApplyOrientationForTest(this BlockNetworkNode node, string token);
}
```

Sets a real production node's shape-family and connector state directly, bypassing the asset-load
pipeline, for a fixture over a concrete node block (`TestNetworkBlock` already takes both through
its constructor and needs neither hook).

### `CapturingNode : BlockEntity, INetworkNode`

Records broadcasts and open-connector notifications so tests can assert propagation.

```csharp
public sealed class CapturingNode : BlockEntity, INetworkNode
{
    public object? LastState { get; }
    public int UpdateCount { get; }
    public BlockFacing[]? LastOpenFaces { get; }
    public string? Orientation { get; set; }
    public string[] PossibleOrientations { get; set; }
    public string NetworkType { get; set; }

    public bool HasConnectorAt(BlockFacing face);                 // true if Orientation contains the face code
    public void OnOpenConnectorsChanged(BlockFacing[] openFaces);
    public void OnNetworkUpdate(object? state);                  // captures state, increments UpdateCount
}
```

### `SeverableNode : BlockEntityNetworkNode`

A real node whose connectivity toggles at runtime, for testing dynamic fracture.

```csharp
public sealed class SeverableNode : BlockEntityNetworkNode
{
    public bool Broken { get; set; }
    public override string NetworkType { get; set; }
    public override bool IsConnectionBroken();   // returns Broken - graph severs here when true
}
```

## Supported doubles (`Doubles/`)

Stand-ins for the game objects a mod reaches for constantly. Each is a real object holding real
state, and each is already wired into every `TestWorld`, so a test asserts by reading state off one
rather than by interrogating a mock - see [Doubles](Testing-Harness#doubles) on the Testing Harness
page for worked examples.

```csharp
public sealed class TestPlayer
{
    public static TestPlayer Create(TestWorld world, string uid = "test", string name = "Tester");
    public IPlayer Player { get; }                // world.World.PlayerByUid(uid) answers it
    public IServerPlayer? ServerPlayer { get; }   // null only where this lane's game dll can't proxy it
    public ItemSlot ActiveSlot { get; }           // Hotbar[ActiveNumber]; also Entity.RightHandItemSlot and the manager's ActiveHotbarSlot
    public ItemStack? StackInSlot(int index);     // Hotbar[index].Itemstack, the index Select takes; null when empty
    public InventoryGeneric Hotbar { get; }       // 12 real slots, GetHotbarInventory(); InventoryManager.TryGiveItemstack fills it as the game does and returns false when nothing fits
    public InventoryGeneric Mouse { get; }        // the 1-slot cursor, "mouse-" + uid, MouseItemSlot
    public EntityPlayer Entity { get; }           // Player.WorldData.EntityControls is its Controls
    public bool Sneaking { get; set; }            // Entity.Controls.Sneak
    public bool CtrlHeld { get; set; }            // Entity.Controls.CtrlKey
    public EnumGameMode GameMode { get; set; }    // Player.WorldData.CurrentGameMode; Guest until set
    public void Hold(ItemStack? stack);
    public ItemSlot OffHandSlot { get; }          // Hotbar[11]; Entity.LeftHandItemSlot and InventoryManager.OffhandHotbarSlot answer it
    public void HoldOffHand(ItemStack? stack);    // puts a stack in OffHandSlot; InventoryManager.OffhandTool reads it; throws ArgumentException for a stack the game's off-hand slot refuses
    public const int HotbarSlots = 10;            // the slots Select chooses among
    public int ActiveNumber { get; }              // 0 until Select changes it; InventoryManager.ActiveHotbarSlotNumber answers it
    public void Select(int slot);                 // the number keys, changing only the number: BeforeActiveSlotChanged may veto, a too-hot stack is dropped, AfterActiveSlotChanged is raised
    public TestWindow Window(BlockEntity entity);
    public const float InteractStepSeconds = 0.1f;
    public bool Interact(BlockPos pos, ItemStack? held = null, bool sneak = false, bool ctrl = false,
        float seconds = 0f, BlockFacing? face = null);
    public EnumHandHandling UseHeld(BlockPos pos, ItemStack? held, Vec3d? hit, BlockFacing? face,
        bool sneak, bool ctrl, float seconds);  // the held item's OnHeldUseStart, OnHeldUseStep every InteractStepSeconds, OnHeldUseStop; hit is 0 to 1 per axis
    public bool UseControl(BlockPos pos, string control, ItemStack? held = null, bool sneak = false,
        bool ctrl = false, float seconds = 0f, BlockFacing? face = null);  // the selection carries the box's id
    public void LookAt(BlockPos pos, string control);                       // CurrentBlockSelection is the control's box
}

public sealed class TestWindow
{
    public const int OpenPacketId = 1000;
    public const int ClosePacketId = 1001;
    public TestPlayer Player { get; }
    public BlockEntity Entity { get; }
    public void Open();                           // the dialog's open packet
    public void Close();                          // the dialog's close packet
    public void Press(int packetId, byte[]? data = null); // a button's packet, id above 1001
    public int Put(int slotId);                   // the held stack, by a left click with it on the cursor
    public ItemStack? Take(int slotId);           // the slot's stack into the empty hand, by a left click
}

public static class TestInventory
{
    public static InventoryGeneric Of(TestWorld world, int slots, string id = "test");
}

public sealed class TestModLoader : IModLoader
{
    public TestModLoader Add(string modId, string version, bool enabled = true);
    public TestModLoader Without(params string[] modIds);   // absent to IsModEnabled, as "em", "industrialstory" are
    public TestModLoader Register(ModSystem system);
    public bool IsModLoaded(string modId);   // alias of IsModEnabled some mods probe by reflection
    public bool HasMod(string modId);        // as above
    public bool HasModId(string modId);      // as above
}

public sealed class WorldConfigBag
{
    public ITreeAttribute Tree { get; }
}

public sealed class ModConfigFiles : IDisposable
{
    public string Directory { get; }
    public IReadOnlyList<string> Files { get; }
    public void Write(string file, object value);
    public T? Read<T>(string file);
}

public sealed class RecordingLogger : LoggerBase
{
    public RecordingLogger();                     // registers itself for the FailOnWarnings check
    public IReadOnlyList<(EnumLogType Type, string Message)> Entries { get; }
    public IEnumerable<string> Errors { get; }
    public IEnumerable<string> Warnings { get; }
    public void Clear();                          // empties Entries; the check still sees them
    public void Expect(EnumLogType type, string fragment);
}

[AttributeUsage(AttributeTargets.Assembly)]
public sealed class FailOnWarningsAttribute : BeforeAfterTestAttribute
{
    public bool ReportOnly { get; set; }          // print to stderr instead of failing
    public override void After(MethodInfo methodUnderTest);
}

public sealed class FailOnWarningsException : Exception

public sealed class TestChannels
{
    public static TestChannels Create(TestWorld world, string channelName);
    public string ChannelName { get; }
    public IServerPlayer Sender { get; }              // a fresh TestPlayer's server player
    public IServerNetworkChannel Server { get; }
    public IClientNetworkChannel Client { get; }
    public IReadOnlyList<object> SentToServer { get; }    // deserialised, oldest first
    public IReadOnlyList<object> SentToClients { get; }   // deserialised, oldest first
}
```

`[assembly: FailOnWarnings]` fails every test that leaves an unexpected Warning, Error or Fatal entry
in any `RecordingLogger` created since the previous test's check, in the class constructor or the
body, including entries a `Clear` removed from `Entries`. `Expect(type, fragment)` declares entries
of that type whose message contains `fragment`: every entry it matches passes, and an expectation no
entry matched fails the test with a `FailOnWarningsException`. `ReportOnly = true` writes one
`[FailOnWarnings] <test>: <fault>` line per fault to standard error instead, shown by
`dotnet test --logger "console;verbosity=detailed"`. The check charges a fault to the test that just
ran, so the assembly runs its collections one at a time (`parallelizeTestCollections: false`). A
logger that receives an entry after its check, in a test's `Dispose` or through a static that still
holds it, is read again by the next check, which sees only the entries since the last one and none of
the earlier `Expect` declarations. An entry logged after the run's last check, in the last test's
`Dispose` or a class or collection fixture's, is never read. Every `ILogger` NSubstitute creates, by
`Substitute.For` in any form or as the made-up `Logger` of an API or world substitute, also logs into
a `RecordingLogger` the check reads; it still records its calls for `Received`, but no `Expect` can
reach its entries, so a test that logs on purpose hands the code a `RecordingLogger`.
`HarnessUse.SubstituteLoggers` names a hand-made substitute logger in a suite's tests.

`StartModSystem<T>()` builds a vanilla or mod `ModSystem`, runs its `Start(Api)` and registers it in
`Mods`, then returns it; the way to stand up a system a block or behaviour asks the loader for.
Its `StartServerSide`, `StartClientSide` and asset hooks are not run, and `GetModSystem` still
answers null for a system nobody registered.

`TestModLoader.GetMod`/`IsModEnabled`/`GetModSystem`/`GetModSystem<T>`/`IsModSystemEnabled` are the
`IModLoader` members proper; `TestWorld`'s constructor registers `"exlib"` enabled and its own
`Networks` as a resolvable system. `ModConfigFiles` backs `Api.LoadModConfig`/`StoreModConfig`
through a custom NSubstitute call handler rather than `Arg.Any<T>()`/`Returns` - those bind a
return-value specification to the one closed generic method they were written against, so they
cannot answer a call made with a different `T`.

`TestChannels` is what `Api.Network.RegisterChannel`/`ClientApi.Network.RegisterChannel` hand out
(memoised per name through `world.Channels`), so a `ModSystem` that registers a channel in
`StartServerSide`/`StartClientSide` needs no test-only wiring at all. Every send round-trips through
`SerializerUtil` into a fresh instance before it is recorded and dispatched, exactly as the real wire
would reconstruct it; sending a type neither `RegisterMessageType` call named throws
`InvalidOperationException` naming it.

`TestPlayer`'s inventory manager answers `Hotbar` and `Mouse` under the engine's ids (`hotbar-` and
`mouse-` with the uid), and `OpenInventory`/`CloseInventory` hold and drop an inventory there and run
its own `Open`/`Close`, so the engine's slot protocol finds the cursor and the opened inventories.
The player's entity carries `Api` as the world's, so `GridRecipe.Matches` reaches the event API, whose
`MatchesGridRecipe` and `MatchesRecipe` handlers `TriggerMatchesRecipe` runs: the last handler subscribed answers,
as in the game, and true when none is. The craft-sequence gate (`CraftSequenceGate`'s `MatchesGridRecipe`
handler) is asked first wherever it subscribes, as exlib starts before every consumer, so a handler a test
subscribes never overrides it.

`TestWindow` works a block entity's window as its dialog does, server half only: each verb hands
`BlockEntity.OnReceivedClientPacket` the dialog's packet, so the entity's own open/close handshake and
access check run, and `Put`/`Take` move stacks only through the engine's slot protocol (packet 7,
`InvNetworkUtil.HandleClientPacket`). `Put` moves the held stack onto the cursor, sends the left click
and returns how many items left the hand (0 when the entity or the slot refused them), whatever the
cursor holds after it going back to the hand; `Take` needs an empty hand and returns the stack now in
it, or null. Both throw `InvalidOperationException` for an entity that is not an
`IBlockEntityContainer` with an inventory, a hand that does not suit the verb, or a cursor that already
holds a stack; `Press` throws `ArgumentOutOfRangeException` for an id of 1001 or below. The engine's
slot protocol does not ask whether the inventory is open, so a put without `Open` lands unless the
entity refuses it. No dialog is drawn and no client inventory predicts the click.

`Interact` right-clicks a cell as the server handles a player's block use: a spectator, or a player
the world's claims refuse `Use` there, gets nothing; then `OnBlockInteractStart`, and when it takes the
click, `OnBlockInteractStep` every `InteractStepSeconds` (0.1 s) of `seconds` with the seconds held so
far, and `OnBlockInteractStop` once, when a step declines or at `seconds`. It returns what
`OnBlockInteractStart` answered and throws `ArgumentOutOfRangeException` for a negative or NaN
`seconds`. The keys are held for the call only; the hold runs inside the call, so world ticks do not
run between its steps. With `sneak` and a block in `held`, the block is placed first against the
clicked face, as the 1.22 client does, and `OnBlockInteractStart` is reached only when the placement
fails or the clicked block sets `PlacedPriorityInteract`; a click that placed returns false. The held
collectible's other interaction, the reach test and the server's use events are not run.

## `MachineRig`

The stepping loop a machine fixture writes by hand otherwise: run until a condition holds, run for a
fixed span, or run while holding a source fed. Subclass it, call one of the three.

```csharp
public abstract class MachineRig(TestWorld world)
{
    public TestWorld World { get; }
    public float RunUntil(Func<bool> until, float ceilingSeconds, float stepSeconds = 1f);
    public void RunLive(float seconds, Action<float>? observer = null, float stepSeconds = 1f);
    public void RunWhile(Action beforeEachStep, float seconds, float stepSeconds = 1f);
}
```

Each step fires block-entity ticks then the network tick (`World.FireBlockEntityTicks` then
`World.Tick`), the order `Scene.Step` uses. `RunUntil` throws `TimeoutException` if `until` never
holds within `ceilingSeconds`.

## `MachineTestHooks`

```csharp
public static class MachineTestHooks
{
    public static void DisablePickRangeCheck(this BlockEntityMachineStation station);
    public static void DriveProductionTick(this BEBehaviorProductionMachine behavior, float dt);
    public static void DriveProductionTick(this BlockEntityProductionMachine machine, float dt);
}
```

`DisablePickRangeCheck` turns off the engine's interaction-range test that gates a machine
station's access check, so a headless test's substitute player - never "in range" of anything -
can still exercise a packet route gated on it; the claim check is unaffected. Both
`DriveProductionTick` overloads run one production tick as the registered listener would,
including the game hours it covers (`TickGameHours`: `dt` over 120 on a Replay machine, the hours
since its last tick on an Off one), the stamp, the readiness gate and the catch-up `dt` clamp, for a fixture stepping a machine by hand instead of
through `MachineRig`. They never move the calendar - use `TestWorld.AdvanceHours`, with
`TestWorld.GameHoursPerSecond` (1/120, a real second at the default calendar) for a step - check no
hold and run no fast-forward replay.

## `RegistryLawScanner`

```csharp
public static class RegistryLawScanner
{
    public static IReadOnlyList<Type> ConcreteSubclasses<TBase>();
    public static void ForEach<TBase>(Action<Type> law);
}
```

`ConcreteSubclasses` walks the loaded assembly closure transitively (references load lazily) and
returns every non-abstract type assignable to `TBase`. `ForEach` runs `law` against each and throws
one `InvalidOperationException` naming every leaf that failed, rather than stopping at the first; it
also throws when `TBase` has no concrete subclass loaded, since a law over nothing proves nothing.

## `ResourceInvariant<TState>`

```csharp
public sealed class ResourceInvariant<TState>(
    Func<TState> fresh,
    IReadOnlyList<Action<TState>> moves,
    Action<TState> assert)
{
    public void Run(int sequences = 5, int movesPerSequence = 50, int seed = 1);
}
```

Applies random sequences of `moves` to a fresh `TState`, calling `assert` after every move.
`seed` makes a failure reproducible; the exception message names the sequence, the failing move
index, and every move index applied in that sequence so far.

## `StaticStateCollection`

```csharp
public static class StaticStateCollection
{
    public static void EveryCollectionNameHasADefinition(Assembly assembly);
}
```

Fails when a `[Collection("Name")]` in `assembly` has no matching `[CollectionDefinition("Name", ...)]`
in the same assembly - a collection with no definition still exists (xUnit synthesises one per unique
name), which is exactly the failure mode this catches.

## `HarmonyFixture`

```csharp
public sealed class HarmonyFixture : IDisposable
{
    public HarmonyFixture(string modId, Assembly patches, string? category = null);
    public Harmony Harmony { get; }
    public bool IsPatched(MethodBase original);
    public IReadOnlyList<MethodBase> PatchedMethods { get; }
    public void Dispose();
}
```

Built on `ExHarmony.PatchOnce`/`PatchCategoryWhenLoaded`/`UnpatchAll`, so the fixture and the library
agree on idempotence: a second fixture for the same `modId` does not double-patch, and the patches
stay until the last fixture holding them is disposed; disposing one fixture twice releases its hold
once. `category == null`
applies every uncategorised `[HarmonyPatch]` class in `patches`; a `category` applies only its
`[HarmonyPatchCategory(category)]` classes and takes no hold, so its `Dispose` reverts the id's
patches only when no `PatchOnce` hold is left on the id. `IsPatched`/`PatchedMethods` read through
`Harmony.GetPatchInfo`/`GetPatchedMethods`, scoped to this fixture's owner id. Join a collection with
`DisableParallelization = true` - Harmony patches are process-wide.

## `RepoPaths`

```csharp
public static class RepoPaths
{
    public static string Root { get; }
    public static string Mod(string id);           // a sample id resolves to its sample path
    public static string Assets(string domain);    // unknown domain falls back to mods/<domain>
    public static string Wiki(string modId);      // <Root>/wiki/pages/<modId>
    public static string Handbook(string modId);  // <Assets(modId)>/handbook/en
    public static string Src(string id);            // <mod path>/src, else the mod path itself
    public static IReadOnlyList<string> AllAssetTrees();
    public static void Register(string domain, string modFolder);
}
```

`Mod`, `Assets` and `AllAssetTrees` all resolve through `RepoManifest` (below), so a mod or sample the
manifest names is covered without editing this file; `Register` still covers a domain the manifest
does not know about.

## `RepoManifest`

```csharp
public static class RepoManifest
{
    public readonly record struct SampleEntry(string Path, string Tests);

    public static IReadOnlyDictionary<string, string> Mods { get; }
    public static IReadOnlyDictionary<string, SampleEntry> Samples { get; }
    public static IReadOnlyList<string> Tests { get; }
    public static IReadOnlyDictionary<string, string> Overlays { get; }
}
```

Reads the repo manifest, `exmod.json`, at the repo root: every mod's id and path, every sample's id,
path and test project, the test projects belonging to neither, and any overlay domain a mod's own
entry declares (`"overlays": { "game": "iiex" }`). Absent the file, the default layout applies: every
directory under `mods/` is a mod named after itself, no samples, no extra tests, and `game` overlaid
onto `iiex` only when `mods/iiex/assets/game` exists.

## `ReleasedHistory`

```csharp
public static class ReleasedHistory
{
    public static void Register(
        string mod,
        IReadOnlyList<ReleasedCodes.Shipped> shipped,
        IReadOnlyList<ReleasedCodes.ShippedEntityClass> entityClasses,
        IReadOnlyDictionary<string, string> versions,
        IReadOnlyList<string> debt);
    public static void Register(
        string mod, string version, IReadOnlyList<ReleasedCodes.Shipped> added);
    public static IReadOnlyList<Release> Releases(string mod);
    public static ReleasedModHistory? For(string mod);
    public static IEnumerable<ReleasedCodes.Shipped> AllShipped { get; }
    public static IEnumerable<ReleasedCodes.ShippedEntityClass> AllEntityClasses { get; }
    public static IReadOnlyDictionary<string, string> AllVersions { get; }
    public static IEnumerable<string> AllDebt { get; }
}
```

One mod, one full `Register` call, from that mod's own test `ModuleInit`, then one row per later
release: `Register(mod, version, added)` records a release published under the modid `mod` with the
blocktypes it shipped for the first time, an empty list when it added none. `For`, `AllShipped` and
`AllVersions` fold the rows in, and `Releases` lists them oldest first as `ReleasedHistory.Release`
records. `ReleasedCodes`, `ReleasedVersions` and `ReleasedCodeDebt` are forwarders onto this
registry.

## `SceneGrid`

```csharp
public sealed class SceneGrid
{
    public SceneGrid On(char glyph, Action<BlockPos> place);
    public void Layer(string ascii, int y = 0, int originX = 0, int originZ = 0);
    public void Stack(int baseY, int originX, int originZ, params string[] layers);
}
```

The `ExpandedLib.Structures.CellGrid` core `SceneDiagram` is a thin forwarder over: a legend maps
glyphs to placement actions, drawn as a horizontal plane per layer, `Stack` indexing layers
bottom-to-top in +Y.

## `StructureRig`

```csharp
public sealed class StructureRig
{
    public static StructureRig Around(TestWorld world, BlockEntityMultiblockStructure anchor, ExBlockDef def, int angle = 0);
    public static StructureRig Around(TestWorld world, BlockEntityMultiblockStructure anchor, int angle = 0);
    public BlockPos Cell(int x, int y, int z);
    public void Occupy(BlockPos pos, Block block, BlockEntity? be = null);
    public void Complete();                 // raises, finishes unfinished parts, waits for the monitor tick
    public void Raise();                    // fills the empty cells the anchor reports missing
    public bool AwaitCompletion(int maxMonitorTicks = 2);
    public int Missing { get; }             // the anchor's IncompleteBlockCount
    public string MissingReport { get; }    // the anchor's missing cells, one line each
}
```

`Around` throws `InvalidOperationException` when the anchor turns its layout to another angle than
the one given (0 and 360 agree). The overload without a definition reads the layout the anchor's
block already carries, as a block defined in JSON does.

Stands up a mega-block's multiblock footprint headlessly so its own monitor tick observes
`IncompleteBlockCount() == 0` and sets `StructureComplete` itself, rather than a test forcing the
flag - see [Standing up a mega-block](Testing-Harness#standing-up-a-mega-block-with-structurerig)
on the Testing Harness page.

## `StructureTestHooks`

```csharp
public static class StructureTestHooks
{
    public static void ApplyStructureRotation(this BlockEntityMultiblockStructure structure, string? orientationOrSide = null);
}
```

Recomputes a structure's rotation directly, the same path a load or monitor tick uses, for a
fixture that builds a structure by hand instead of through `StructureRig`. When
`orientationOrSide` is given, it is written to whichever orientation-bearing variant key ("side"
or "orientation") the block's variant map already carries before the recompute.

## Setups (`Setups/`)

```csharp
public sealed class SetupFile
{
    public string Name { get; }
    public string Setup { get; }
    public IReadOnlyList<string> Mods { get; }
    public string Game { get; }
    public static SetupFile Parse(string text, string name);
    public static SetupFile Load(string path);
}

public sealed class SetupScene : IDisposable
{
    public Scene Scene { get; }
    public TestWorld World { get; }
    public SetupFile File { get; }
    public IReadOnlyList<string> StandIns { get; }
    public static SetupScene Build(SetupFile file, IReadOnlyList<string> modPaths);
    public BlockPos PositionOf(string id);
    public IReadOnlyList<BlockPos> CellsOf(string id);
    public void Dispose();
}

public interface ISetupPlacer
{
    bool Takes(string code);
    string? StandIn(string code);
    void Place(SetupScene scene, Block block, BlockPos pos);
    bool Ignite(SetupScene scene, BlockPos pos) => false;
}

public static class SetupPlacers
{
    public static void Register(ISetupPlacer placer);
    public static void Clear();
    public static ISetupPlacer? For(string code);
}

public static class SetupCases
{
    public static IEnumerable<object[]> In(string folder);
    public static void Run(SetupCaseRow row, SetupRunOptions options);
}

public sealed class SetupCaseRow : IXunitSerializable
{
    public string File { get; }
    public string Setup { get; }
    public string? Variant { get; }
    public string? Order { get; }
    public string? Skip { get; }
}

public sealed class SetupRunOptions
{
    public required Func<string, string> ModFolder { get; init; }
    public required string Recordings { get; init; }
    public required string ExlibVersion { get; init; }
    public Action<TestWorld>? AfterLoad { get; init; }
    public Action<TestWorld>? BeforeLoad { get; init; }
    public string WriteVariable { get; init; }
    public string GateVariable { get; init; }
    public string ScenesVariable { get; init; }
    public string OpeningsCensusVariable { get; init; }
    public bool Status { get; init; }
    public Func<string, string?>? StageFile { get; init; }
    public IReadOnlySet<string>? DrawnControls { get; init; }
    public Action<string>? Output { get; init; }
}

public sealed class SetupStarts : IDisposable
{
    public static SetupStarts Load(string folder, SetupRunOptions options);
    public static IEnumerable<object[]> Rows(string folder);
    public IReadOnlyList<string> Faults(string path);
    public void Dispose();
}

public sealed class SetupTheoryAttribute : Xunit.TheoryAttribute { }

public sealed class SetupTheoryDiscoverer : Xunit.Sdk.TheoryDiscoverer { }

public sealed class MpTestSource : BlockEntityBehavior, IMpEnergyProducer
{
    public MpTestSource(BlockEntity blockentity);
    public float StallNm { get; set; }
    public float FreeRadS { get; set; }
    public float DriveTorque(float speed);
    public float DriveSlope(float speed);
}
```

`MpTestSource` is the drive a setup's `power` step stands on a cell of an `mpshaft` run: its torque falls
in a straight line from `StallNm` (N*m, at rest) to nothing at `FreeRadS` (rad/s), at every node of the
cell's block entity.

`SetupFile.Parse` and `Load` read and validate a setup file (`exlib/design/setups.md`, The file) and
throw `InvalidOperationException` naming the file, where and the key. `SetupScene.Build` builds the
file into a fresh `TestWorld`: the file's `mods` loaded through `TestWorld.LoadAssets` (`modPaths`
holds one folder per mod, in the file's order; an `ArgumentException` for any other count), each
loaded block of those mods readied, then the layout, then the `place`, `complete`, `fill`, `dig`, `run`, `insert`, `set`,
`call`, `interact`, `window`, `ignite`, `expect`, `wait` and `repeat` steps, then the mechanical lines; the
lines are joined before the first step that is not a placement, so the scene's lines, not the ones the
game's discovery made, are what the steps read. `interact` and `ignite` hold their seconds as ten steps per
second and tick the world once per held second (every listener once, then the network tick's five 200 ms fires, each
followed by ten 20 ms ticks of the scene's mechanical lines); `ignite` finds the block's `IIgnitable` as a torch does, and asks a registered
placer's `Ignite` first. `wait` takes `seconds`, or `until` with `max`, and `hold`; `repeat` runs its steps
`times` times, or until its `until` holds, at most `max` rounds (20 by default). `expect network: mechanical`
reads `Speed` without its sign, `TotalAvailableTorque` and `NetworkResistance`. A file's `ground` (1 to 16) lays that many blocks of `game:soil-medium-none` under the plot's footprint before the layout; `dig` sets a cell or an inclusive box of it to air, through the world and with no drop or pack change, and refuses a file without `ground`, a cell at or above `y` 0, below the depth or outside the footprint. A `fill` tells no neighbour of what it sets; with `"update": true` the neighbours of each cell it set are told once its box stands, as a laid block does, and a liquid filled so may run. A `place`, `fill`, run cell or `assemble` into ground nothing dug fails as on any cell that is not air; a file without `ground` has air under `y` 0. `expect` with a `code` and no `slot` passes when any hotbar slot holds that code, and with a `count` when the stacks of that code add up to it. A run cell takes the one block of its family whose connector faces are
the faces the drawing joins and opens; none or two fail the load. A drawn megablock or multiblock is
checked against the cells its structure occupies. `complete` raises a multiblock's cells through
`StructureRig` and completes a construction through `RccFake`; a block entity that is an `IStructureFittings` then
has `FitRemaining()` called, unless `to` stops short of its last stage. `refit` beside `complete` on a `place` or a drawn
block, or in a `complete` step, names a refit of the machine (`"refit": "mymod:hood"`): the machine is completed first, a click
with the refit's diagram marks it unless it is marked, then its stages are paid. In a `complete` step with `refit`, `to` counts
the refit's stages: 0 marks it alone, a number or a stage's name (`"to": "sheets"`) stops there, `"all"` or none pays every one. A
mark the machine refuses, as while the refit it needs is not complete, fails the step. A step the fake world cannot run
(`paste`, `power`, `source`, `break`, `reload`, `advance`), `expect drops`, `expect player`, a `climate`, a placement by a
player, a stage completion, and the keys `tree` and `materials` of a `place` or a drawn block, and `materials` of a `complete`, fail the load by name. `insert` fills
the named slot (else the one the inventory picks) and fails when the stack does not go in whole; `set`
writes the `tree` keys the entity already saves and the `member` fields and properties, private
ones included, and marks the entity dirty; `call` runs a public method of the entity or a named
behaviour with converted arguments (an enum by name, `"player"`, a `stack`) and compares `returns`; on a `BlockEntityAnvil`
the method `Smith` is the hand-smithing stand-in, taking the output code of one smithing recipe the anvil's work item matches:
it sets the anvil's voxels to the recipe's and runs `CheckIfFinished`, so the output spawns at the anvil.
A step at a cell with no block entity fails. A `game:` code the file names (layout, family, step) loads the install's survival blocktype and itemtype files that can
define it, a trailing or mid-code `*` included, beyond the patched files above; a code no file defines fails the load.
A code the load
did not register, a cell that is not air and a drawing that disagrees with its structure fail the
load too. `PositionOf` and `CellsOf` answer an entry, run or step `id`, a run in path order, and throw
`InvalidOperationException` for an id that placed nothing.

`SetupPlacers.Register` adds a placer for a block the composed kinds cannot place; the first
registered placer whose `Takes` answers true places the code alone, and a non-null `StandIn` is
listed once per code in `SetupScene.StandIns` as `stand-in <code>: <text>`. A placer whose `Ignite` answers
true has lit the block at once, and the `ignite` step does not hold or tick. The registry is
process-wide: a test class that registers a placer calls `Clear` when it ends, and setup cases run
in one xunit collection, one at a time.

A mod's setup test is one theory over a folder of setup files:
`[SetupTheory, MemberData(nameof(Rows))] public void Case(SetupCaseRow row) => SetupCases.Run(row, options);`
with `Rows => SetupCases.In(folder)`. `In` yields, per file in file name order, the main case, each
variant, and, for a file naming `tickOrders`, the main case and each variant that sets `tickOrders` in
every tick order (n! orders with the network tick last, then the network tick before each machine of
the given order and of its reverse); a file whose `game` is above the running game yields rows with
`Skip` set to the reason, which `SetupTheoryAttribute` reports as skipped. `Run` builds the row's case
with `SetupScene.Build`, runs the file's seconds and judges its checks; a failing check throws
`InvalidOperationException` starting with the row's name (an order row names its order); a tick-order
row judges only the checks with `orders: "all"` and records nothing; a case that records writes or
compares `Recordings/<major.minor>/<setup>.json`, which names the running game's series as its `game`, and the variable `SetupRunOptions.WriteVariable` (default `EX_WRITE_SETUPS`) names the setups to write. A recording that differs from the committed file is written beside it as `<setup>.received.json` and `<setup>.moved.txt` (one tab-separated line: the record, the count of moved samples, the first moved figure with its old and new value), the row passes on its checks, and `Output` receives `recording moved: ` and the line. The variable `SetupRunOptions.GateVariable` (default `EX_GATE_RECORDINGS`) set to `1` or to the setup ids makes the difference fail the row, naming each differing line; `WriteVariable` wins over it.
The variable `SetupRunOptions.ScenesVariable` (default `EX_SETUP_SCENES`) names the folder that each row not in a tick order writes its scene dump to (`setups.md`, Scene dumps).
`SetupStarts` checks the setup files of a folder without playing them (`exlib/design/setups.md`, The start check).
`Load` loads one world with every mod and `game:` code the files name; `Rows` gives one xunit row per file, its
name without the extension; `Faults` returns every name of one file, variants included, that the load no longer
has: codes, job ids, recipes, controls, stages, members, methods, lang keys, packet ids and pack shorts. A file the reader
refuses is one fault. `SetupRunOptions.DrawnControls` names the control ids block code draws, which no control
table lists. The world is shared by the rows of a test class through a class fixture and released by `Dispose`.

The variable `SetupRunOptions.OpeningsCensusVariable` (default `EXLIB_OPENINGS_CENSUS`) names a file that each row not in a tick order appends the openings census to, when the variable is set and not empty: one tab-separated line per unjoined, uncapped connector face of every node of the case's `pipe` and `pipeflow` networks, holding the setup, the case (the variant, or `main`), the position as `x,y,z`, the face code, the node's code, the neighbour's code and the neighbour's class (`vent`, `air`, `structure`, `solid` or `other`, from `PipeFaces.Classify`; a `pipe` node passes `PipeNetwork.VentFor`, a `pipeflow` node, and a node whose block is not a `BlockNetworkNode` (a filler port cell), no vent strategy). A case with no such face adds nothing, and the file is never truncated.
`SetupRunOptions.Status` (default false) judges `StatusLaw.Read` over every block entity in the case's world after each step and each second of the run, and fails the row with the findings, each naming the block's code and `in setup`, when there are any. `StatusLaw.Read(TestWorld, IPlayer)` reads each block entity's `GetPlacedBlockInfo` as the state a setup has brought it to and judges it as `StatusLaw.Run` does.
`SetupRunOptions.ModFolder` maps a mod id of the file's `mods` to the folder holding its `modinfo.json`, or holding a `src` folder that does.
A file with a `pack` starts from the stages its `after` names; `SetupRunOptions.StageFile` maps an `after` id (`<mod>/setups/<setup>`) to the path of that setup file, and without it the id's last segment names a `.json` file beside the running file. `Run` draws the pack's stacks, metal and, under `scope: "all"`, blocks as the steps bring them in, and fails the case when the run ends short of its `ends`, a variant with `fails` excepted (`setups.md`, The pack).

## `OffHandRule` (`Setups/`)

```csharp
public static class OffHandRule
{
    public static bool Takes(ItemStack stack);                                         // the game's slot test: storage flags include Offhand (256)
}
```

`TestPlayer.HoldOffHand` refuses a stack the game's off-hand slot would not take.

## Doubles internals (`Doubles/`)

Supporting types behind the doubles above, not usually constructed directly by a test:

| Type | What it's for |
|---|---|
| `MechPower` | Helpers for headless mechanical-power tests over `MechanicalNetwork` (settable `Speed`/`NetworkResistance`), a turning or stalled network without a real engine. |
| `OrientableNode` | The smallest concrete `BlockEntityNetworkNode`: one settable network type, nothing else layered on. |
| `RccFake` | Makes a machine entity that gates on `ExRightClickConstructable` (boiler, engine) read as fully constructed, by planting a completed `ExRightClickConstruction` in it, since `IsComplete` is not virtual and reads that state. An entity with no initialised construction gets one of the stages its block declares. `Plant(be, completed, stages)` puts a construction with that many paid stages on the entity, one that adds no block info, takes no click and drops nothing. `Stages(block, count)` gives that many stages with no bill, named as the block declares them, for a test that builds its own construction. |
| `TestMemberBlockEntity` | A bare block entity carrying a chosen set of network memberships, for testing the accessor and the graph walk without a concrete machine. |

`Doubles/ModConfigCallHandler` (internal, not part of the public surface) is what routes
`ICoreAPI.LoadModConfig`/`StoreModConfig` calls to `ModConfigFiles` - open generics can't be matched
with NSubstitute's `Arg.Any<T>()`, so it goes through a plain call handler instead.

## Block laws (`Laws/`)

Rules over every registered block of a domain, each applied to the blocks whose signals (the facts
`BlockSignalCensus` counts) call for it, in every variant. A finding is one line starting with the
variant code it is about, so a guard keys it with `BlockLaws.CodeOf` for `FindingLists.Assert`.

| Type | What it asserts |
|---|---|
| `BlockLaws` | `Run(domain, defs, assemblies, prepare)`, or with a last `groups` argument (one per processor and 3 GB of free memory to 4 by default), which sets the threads the `break` law breaks its variants on and the `interaction` law clicks its blocktypes on, each in a world of its own and in blocktype order whatever the count (the `break` law's result is the same whatever the count; the `interaction` law judges a click against the clicking world's own item by code, so a help stack another world cached in a static gives the findings of the one-world run), so `prepare` may run on several threads at once, stands every variant of the block definitions among `defs` up as `BlockSignalCensus.Run` does, a world per law, and runs the laws below over the blocks of `domain`; definitions of other domains stand beside them so a layout can name their blocks. The worlds of `interaction` and `container`, formed or not, and of `refused break` and `protection` also hold every variant of the item definitions among `defs`, a few vanilla block and item types loaded through the game's object loader (buckets, torches, tool molds, crucibles; chisels, wrenches, firestarters, water portions, clay, the crushed ores, lime, coke and metal bits the material roles name, the ungraded ores, which hold the mined coals a coke oven takes, and the cave art a coal paints as a pigment), a stand-in for each construction ingredient nothing else there answers to, and a started `ModSystemBlockReinforcement`. `Result` lists a `BlockLaws.Law` per law (`Name`, `Blocks` in the unit `Unit` names: blocktypes, a code less its variant parts told apart by its variant group names, or structures for the formed laws; `Cases` run, `Findings`, and for the formed laws `Structures`, one line per structure stood up formed), indexes one by name (`placement`, `break` from game 1.22 only, `multiblock`, `megablock`, `port ring`, `draw` (game 1.22 and later), `drive` (game 1.22 and later), `control` (game 1.22 and later), `box purpose` (game 1.22 and later), `empty cell` (game 1.22 and later), `info`, `reload`, `neighbour`, `network`, `network port`, `port reload`, `interaction`, `container`, `refused break`, `protection`, `formed interaction`, `formed container`) and prints each with its findings; `Law.Elapsed` is the wall time a law took, world stand-up included, and `Result.Timings()` gives one line per law with its seconds and cases. Each law's world also holds a started `MechanicalPowerMod` and vanilla `RoomRegistry`, and answers a climate of 20 C everywhere, so a vanilla container's info can read its room and perish rate. Throws `InvalidOperationException` when no game install resolves, a block's entity or behaviour throws while its signals are read, or an `interaction` blocktype's cases use more than 8192 sites. |
| `PlacementLaw` | `Run(world, domain)`: every block whose placement writes variant groups is placed through its own `TryPlaceBlock` by a survival player standing north, east, south, west, above and below it, against each of the six faces, one stack per variant that differs in a group placement does not write, the two hands of an `ExSideChoice` block counting as the drawn hand's one stack and only the drawn hand as its landing, since no placement there asks for the other. A refusal is no finding; a placement that throws, lands another blocktype or another state of a group placement does not write, or writes a token its blocktype does not declare is, and so is a stack that lands from nowhere, named with the failure codes its refusals gave, and, for a stack with no other finding, a token its variants declare that no placement lands. A network node, whose token its neighbours pick, is not held to the last. |
| `BreakLaw` | Game 1.22 and later. `Run(defs, assemblies, prepare, maxDegreeOfParallelism, sample)` (1 and `BreakSample.FromEnvironment()` by default: the reduced sample unless `EXLIB_BREAK_FULL=1`, limited by `EXLIB_BREAK_BLOCKS`) runs `StructureBreaks` over `defs` and adds to its failures a construction that, broken after a stage was paid, drops its own code beside the refund, and a break that drops a structure filler. |
| `RefusedBreakLaw` | `Run(world, domain)`: every variant in one facing is placed twice and filled alike: each item its help names is clicked in, one item or block of each kind where a line of the help names none, then solid metal in every empty `MoltenHold`, fuel in every `BEBehaviorFuelBed` and a cap on a hand-assembled part. The world's random rolls 0 throughout, so rolled drops come out alike. The first is struck at its principal and at one filler, with an empty hand and with a shovel, under a behaviour that answers `EnumHandling.PreventSubsequent` and then, where the game lets a player reinforce the block, under a reinforcement. A finding is a strike that throws, drops something, asks the behaviours other than once, or changes a block, an entity's tree or a network at the block or beside it, and drops of its real break that differ from those of the second, never struck. A block built in stages is judged as placed and with its last stage done. `Law.Structures` holds one line per case with what it dropped. A block whose placement throws or logs is passed over. |
| `StrangerLaw` | `Run(world, domain)`: every variant in one facing is placed finished and filled, and a stranger clicks, strikes and breaks its cells while it is claimed, claimed but for the filler he aims at, reinforced, and padlocked. A finding names the block, the protection, the act and what changed. `Unexplained(law, exceptions)` leaves out known findings and names an exception that covers none. |
| `ProtectionLaw` | `Run(world, domain)`: every variant in one facing is placed with its last construction stage done, and its principal and each of its fillers are right-clicked with a plumb and square and with a padlock in hand, with no key, with shift and with ctrl, in the order the game asks the block and the held item. A finding is a click that throws or never comes to the item. `Law.Structures` holds one line per variant with the number of cells clicked. A `ModSystemBlockReinforcement` is started in a world without one. |
| `MultiblockLaw` | `Run(world, domain)`: every block whose entity is a `BlockEntityMultiblockStructure` with a layout is placed in every variant, each cell its entity reports missing is filled with the first block of the world outside `game` that satisfies it, and left empty when none does, the `game:` cells with `StructureRig` stand-ins, and one monitor tick runs. The rig is raised at the angle the variant's `side` (else `orientation`) token gives through `ExOrientation.AngleFromSide`, plus the offset the blocktype's first variant turns by. A finding is a layout turned to another angle than that, a cell no registered block satisfies, a structure the monitor does not see complete, and a layout cell the entity reads as a peripheral (`GetGlobalPos`) elsewhere than its completion check reads it. |
| `MegablockLaw` | `Run(world, domain)`: every filler host with a footprint is placed in every variant and its `OnBlockPlaced` run; it must raise one filler on each declared cell, turned to the variant's `StructureAngle` for a `BlockFilledMegastructure` and to some facing for another host, and removing the principal through the accessor's `SetBlock`, the path that never runs `OnBlockBroken`, must clear them all. A variant whose `CanPlaceBlock` takes an empty cell must refuse it with `entityintersecting` while an entity stands in its filler cells. |
| `PortRingLaw` | `Run(world, domain)`: every `IMegablockFootprint` without a hand-assembly spec is placed in every variant at a fresh cell; the rings the placing preview draws (`CollectibleBehaviorMegablockPreview.Ports`, none when `PreviewsPlacedShape` is false) are set against the faces its principal and fillers couple out of the footprint once it stands, by a network connector (`NetworkMembership.CouplesAt`) or a mechanical-power axle port. A finding is a port with no ring, a ring with no port, and a placement that throws. The world needs the structure filler `BlockLaws.Run` stands. |
| `DrawLaw` | Game 1.22 and later. `Run(world, domain)` turns `ClientTesselates` and `SpawnInitializesBeforeRegistering` on and draws each distinct variant of each block of `domain` through `DrawnCell`, together with the moving parts of a `BEBehaviorMotion` at the pose they stand in (what it carries is left out): placed through the accessor's `SetBlock` with a stack of the block, then at each construction stage and each stage of each refit paid with sprint held in the first facing, then, for a multiblock anchor, formed in the first facing, every cell of the formed structure. Variants that share a block class, entity class and behaviours, draw type, shape (base, rotation, offset, scale, selected and ignored elements, overlays), refits and facing collapse to the first by code; a structure filler is no case, nor is one among the cells of a formed structure. A finding is a draw of a `JSON`, `JSONAndWater` or `JSONAndSnowLayer` block, or of an `Empty` one, that keeps no index and runs no animation; a draw with a vertex farther than `DrawnCell.Tolerance` from the footprint (grown by the block's `attributes.drawReach`) or with a NaN coordinate; an `OnTesselation` or block mesh that throws; an entity or behaviour that overrides `OnTesselation` on a draw type that never calls it; and a placement, payment or formation that throws or logs a warning or worse. A block of another draw type is judged for the override only. Throws `InvalidOperationException` when no game install resolves. `Blocks` counts blocktypes and `Cases` the cells drawn. |
| `SectionLaw` | `Run(world, domain)` places the first variant of each block class, entity class and first two code parts of `domain` that has fillers, pays its construction and draws every cell. A finding is a face drawn by a cell farther from it, by more than `DrawnCell.Tolerance`, than the cell the drawing code ranks first (nearest the face's bounding box, on a tie nearest its middle), a footprint whose cells draw another number of faces than the body has, and a placement or draw that throws. A machine whose footprint's longest side is under `Span` (3 cells), or whose principal adds no quads to the chunk, is not judged. `Blocks` counts the large machines and `Cases` those judged. |
| `HeatLaw` | Five rules on the heat glow layer, each a list of `subject; reason` lines keyed by `Key(finding)`. `SecondCurve(sourceFiles)`: outside `ExpandedLib/Rendering/Heat*`, a call of the game's incandescence colour, a glow uniform set to anything but 0, or glow bits written to a vertex or particle. `BrightShapes(domain, assetTree)`: a top-level shape group with a glowing, lava or ember face that no block drawing the shape declares. `UnfollowedGroups(domain, assetTree)`: a declared group the shape lacks, whose 20, 710, 900 and 1200 C draws do not take the band's glow, texture and own mesh key, or whose cold texture is lava. `DrawnCold(sourceFiles)`: a class that reads a temperature, overrides `OnTesselation` or is an `IRenderer`, and names nothing of the layer, the block light `HeatGlow.Light` not counted; a word search. `ColdAttachments(sourceFiles)`: a `new MotionAttachment(...)`, the name qualified or not, whose own initializer sets no `Glow` or sets `null`; a word search. |
| `DriveLaw` | Game 1.22 and later. `Run(world, domain, states)` walks each variant of each block of `domain` whose entity carries `BEBehaviorTurningParts`, each walk on a solid stand-in of its own, paid with sprint held to its last construction stage: as built, then once in each `FacingLaw.State` that `states` (null for none) gives the block, set on the built entity. `shafts` (null for none) names the shaft block for a port on each axis: it is placed in each empty cell beside each centre crossing of an `mpshaft` node of the block's cells that leads out of the block, and one network tick of 0.2 s names the runs; with no run named, each `mpshaft` node on its cells is named as a run anchored on itself at ratio 1. A shaft code that names no block, or a shaft that stands with no entity, is a finding. `Run(domain, defs, assemblies, prepare, states, shafts)` stands the world as `FacingLaw`'s overload does and sets `Elapsed`; `BlockLaws.Run`'s `drive` law runs without states or shafts. A client twin stood with the runs at 0.9 rad draws 34 frames of 1/60 s at rest, and a joint that moves then (a clip on its own time) is not judged. The twin then walks three legs of run speed and frame time: 3.1 rad/s at 1/60 s for 150 frames, -2.9 rad/s at 1/24 s for 30 and 0.6 rad/s at 1/90 s for 25, each frame firing the twin's own ticks and renderers and the run angles' advance in game order. At each leg's end each port's lip is judged against a twin of its shaft: a lip is the leaves under an element whose name ends in `LipN` or `LipS`, those whose centre lies within 6/16 of a block of the joint plane and 4/16 of the axis, and its direction is their volume-weighted centre about the axis; the shaft's lip is read as `BEBehaviorTurningParts` draws its parts at their angle now. A port lip more than 0.05 rad off the half opposite the shaft's is a finding, as are both halves drawn (their centre on the axis), no half drawn where the shape has one, and a shaft that draws no lip half at the joint; each port once. A port whose shape has no lip there is not lip-judged. A joint that moves on the walk is driven; at each leg's end a fresh twin stood at rest at that leg's angle draws 34 frames, and a driven joint whose drawn matrix differs from the walked one by more than 1e-3 in any entry is a finding, once per joint: a drawn angle summed from the turns a twin has seen, or read before the run's angle advances in the frame. A constant offset or a sense turned on one facing leaves the fresh twin alike and is found only at a lipped port. A placement, state or walk that throws or logs a warning or worse is a finding, and a state's findings name the state after the code. Turning parts have no joint and are not judged. A machine with no animator is judged from the parts of its `BEBehaviorMotion`: each part is a joint, posed as its pose stands at that frame, and the rest of the shape stands still. A walked twin that has neither an animator nor motion parts is a finding, unless its turning parts draw something. A walk with no driven joint is no case. A block whose entity carries no `BEBehaviorTurningParts` but is animated or has a `BEBehaviorMotion`, and whose structure holds a `BEBehaviorMPBase` on one of its cells, is walked on twins of the entity and of each such cell, every device bound to one network, twice: propagating along each device's axis and against it. The network turns at each leg's speed taken whole, its angle advancing by speed times frame time before each frame. At each leg's end, at each end of each device's cell, the shaft is the leaves within 6/16 of a block of the face plane and 4/16 of the axis whose joint carries the face's centre less than 1/32 of a block off the axis; their volume-weighted turn about the axis more than 0.05 rad off the device's `AngleRad`, the turn vanilla draws an axle at about its `AxisSign`, is a finding, once per end and direction, and a device cell with no shaft at either end over the whole walk is a finding. Such a walk is a case when a shaft is judged. Throws `InvalidOperationException` when no game install resolves. `Blocks` counts blocktypes with a case and `Cases` the walks with a driven joint or a judged shaft. |
| `FacingLaw` | Game 1.22 and later. A placed block entity's drawing turns with its facing. `Run(world, domain, states)` draws each variant (the moving parts of a `BEBehaviorMotion` included, what it carries left out) of each block of `domain` whose entity overrides `OnTesselation`, whose draw type calls it and whose facing group (the first orientation group, then `side`, `orientation`, `horizontalorientation`) names east, south or west by letter or name, beside its north variant, each placed on a solid stand-in at a cell of its own through a client twin with `TestWorld.ClientTesselates` on: placed, at each construction stage paid with sprint held, and in each `FacingLaw.State` that `states` gives for the block, set on the server entity once built to its last stage. In each state the vertex positions of every mesh the cell keeps, on a grid of 1/1024 block, must equal the north variant's turned about the cell's vertical centre line by `ExOrientation.AngleFromSide` of the facing (270 for east, 180 for south, 90 for west); texture coordinates are not compared. A step that throws or logs a warning or worse is a finding and leaves its state uncompared, as does a state the north variant draws nothing in. `Run(domain, defs, assemblies, prepare, states)` stands its own world with the definitions' blocks and items and the vanilla blocktypes and itemtypes the hand laws load, and sets `Elapsed`. It is not one of `BlockLaws.Run`'s laws, since its states come from the caller. Throws `InvalidOperationException` when no game install resolves. `Blocks` counts blocktypes with a state compared and `Cases` the states compared. |
| `StageSoundLaw` | Game 1.22 and later. Every paid construction stage plays a sound. `Run(world, domain)` starts a `MechanicalPowerMod` when the world holds none, then places each variant of each block of `domain` that declares the `ExRightClickConstructable` entity behaviour on a solid stand-in at a cell of its own and pays each stage as a survival player, and the stages of each refit on a finished block of its own: the click goes through the block's own `OnBlockInteractStart`, aimed at the top face of the principal cell, with the stage's materials on the hotbar and its tools in hand. A stage that click leaves unpaid is clicked again holding each stack the block's help names there, in order, then each of the stage's materials, until one pays it; a stage no such click pays is a finding and the later stages of that build or refit are not judged. The world's received calls are cleared before each click, so a paid stage is judged on the paying click alone: one that made no `PlaySoundAt` call is a finding. A placement or payment that throws or logs a warning or worse is a finding, and a variant whose entity has no stage past stage 0 and no refit is no case. The sounds a stage resolves come from the world's collectibles and `CraftSequenceRegistry.Shared`, so the caller passes a world loaded with `TestWorld.LoadAsGame`; a world of bare stand-ins hears only what the blocks play themselves. It is not one of `BlockLaws.Run`'s laws. `Blocks` counts blocktypes with a staged variant and `Cases` the stages paid. |
| `ControlLaw` | Game 1.22 and later. `Run(world, domain)`: every block that declares a `controls` table, a `principalCell` or a footprint cell row with selection, control or door keys has its rows read, one finding per check and variant: a control id or door control a cell names that the table lacks; a door on a control whose kind is not `door`; a table id no control box and no door carries; an `alsoIds` entry that is itself a table id; in one cell, a control box overlapping another control's box or a body box (the cell's selection boxes that are no control's, or its collision boxes when it declares no selection) by more than 1e-4 on every axis, where body boxes overlapping one another and a shut door leaf over a control box are left alone; top-level `collisionboxes` or `selectionboxes` beside `principalCell`, which are not seen when they equal the game's default cube, nor on a one-cell block whose row gives no body and which answers them once placed; a control or door leaf box that no ray from outside reaches first: in each of the states placed, all open and each door open alone, a ray along each face's outward normal from 3 blocks off the face centre is cast against every box of the composed structure, the first box entered decides, and the box is named when none of its six faces is met first; for each stage of a refit from which a box stands, the finished block with that refit built so far and its other refits left off is judged the same way, shut, all open and each door open alone, every box asked for anew and the finding naming the refit's place and stage; and, after the variant is placed (a filler host raising its fillers), a cell that holds a control whose composed selection lacks that control's id. A control whose table `stage` is above 0 is hidden at placement, left out of the last check and of the reach check's placed state, and composed in the built states; on a one-cell block (no `IFillerHost`) a `part` that the entity answers Hidden for once placed is one a player sets by hand, so it may overlap another part, is left out of the last check and is reached with the other such parts hidden; on a megablock that holds only for the finishes of one place, parts of no stage of which the entity shows one and hides the rest once placed, each hidden one's box over the shown one's, and a finish may carry its boxes as the leaves of a door row; a variant that fails to place is left to `PlacementLaw`, and the variants of a block are its facings. `Blocks` counts blocktypes and `Cases` variants read. |
| `BoxPurposeLaw` | Game 1.22 and later. `Run(world, domain, states)`: every block with controls or a footprint is built with every construction stage done and each cell's selection and collision boxes read, one finding per check: a control box whose block info equals a body box's and that no click answers (an empty hand, or each stack its right-click help shows, each on a fresh structure, as built and then in each state of `states`, null for none); a part with several selection boxes in a cell that are not each abutting a face of another id's box over their joint bounds, other cells' boxes reaching in included, unless they climb in even steps as a raking rail's do (one width and length, end to end, each top above the last); more than four selection boxes with no id in a cell, or in a door's cell more than its collision boxes; a collision box that no selection box, its own cell's or one reaching in, overlaps by more than 1e-4 on every axis. An id the `controls` table lacks or lists as a `part` is a part, an `instrument` needs no click, any other kind is a control. `Blocks` counts blocktypes and `Cases` cells read. |
| `EmptyCellLaw` | Game 1.22 and later. `Run(world, domain)`: every block with controls or a footprint is built and each cell read against its row, one finding per check: a row that declares no selection box, control or door that returns a selection box; a row that declares no collision box or door that returns a collision box; a structure filler cell whose `SideIsSolid` differs from `FillerFaces.Solid`, or that lets a block attach to a face its collision boxes do not cover; a cell whose particle collision boxes differ from its collision boxes unless the block declares `particleCollisionBoxes`; a structure filler cell with no plan row and no collision box. `Blocks` counts blocktypes and `Cases` cells read. |
| `InfoLaw` | `Run(world, domain)`: every block that names an entity class is set through the accessor's `SetBlock` in every variant and its `OnBlockPlaced` run, and its entity's `GetBlockInfo` is read for a test player fresh, after 5 s of block entity time for the tick listeners that case registered (no other block's), and after `TestWorld.Reload`. A finding is a placement, tick, reload or info read that throws or writes any log entry, and a placement that leaves no entity. A logged entry is declared expected to `TestWorld.Log`, so the finding, not the log rule, reports it. |
| `BoxPurposeLaw` | `Run(world, domain, states)`, or `Run(domain, defs, assemblies, prepare, states)`, which builds the world as `BlockLaws.Run` does: every built block offers boxes that are there for something. A finding is a control box that gives no info of its own and takes no click, as built or in any `FacingLaw.State` that `states` gives the block, a part split into more than one box in a cell with no other id's box cutting it, a cell with more than four boxes that carry no id, and a collision box that lies under no selection box. The returned law holds the blocktypes, the cells read and the findings, keyed by variant code. |
| `BlastGaugeLaw` | `Run(world, blowers)`, each a `Blower(Code, Caller, Main, Blow)`: the main is filled, then a stand-in consumer settles it once a second at a quarter of its gauge, with the blower ticking at six moments of the second. A finding is a gauge more than 0.01 kPa off the settled one, a main that holds no pressure or is offered no air, or a type of a judged caller's assembly that calls `BlastMain.Blow` and is not judged. `Callers(assembly)` lists those types. |
| `DeclaredLineLaw` | `Run(world, domain)`: a block whose entity, or one of its behaviours, writes block info declares the lines it may print as `InfoLines`. A finding is `{block code} writes block info and declares no infoLines`, one per blocktype, of the variant first by code among those that name an entity class. The returned law holds the blocktypes, the entities placed and the findings. |
| `DriveLaw` | `Run(world, domain, states, shafts)`, or `Run(domain, defs, assemblies, prepare, states, shafts)`, which builds the world as `BlockLaws.Run` does and sets `Elapsed`: every element a block's animator, or without one its `BEBehaviorMotion` parts, draws from the angle of its `mpshaft` run is drawn at the run's angle of the same frame, walked on a client twin through a run of changing speed and frame time; each port's lip lies opposite the lip of the shaft stood against that port; and each driven element stands as it does on a fresh twin stood at that angle with the run at rest. `states` and `shafts` replace the states walked and the shaft shape stood against a port. Throws `InvalidOperationException` when no game install resolves. |
| `EmptyCellLaw` | `Run(world, domain)`: a cell the plan leaves empty is empty. A finding is such a cell that selects, collides, shuts a face or gives its particles nothing to land on. The returned law holds the blocktypes, the cells read and the findings. |
| `FacingLaw` | `Run(world, domain, states)`, or `Run(domain, defs, assemblies, prepare, states)`, which builds the world as `BlockLaws.Run` does and sets `Elapsed`: a placed block entity's drawing turns with its facing. In every state the law sets, a variant facing east, south or west must draw what its north variant draws, turned about the cell's vertical centre line by `ExOrientation.AngleFromSide`. The drawings are compared as sets of vertex positions on a grid of 1/1024 block; texture coordinates are not compared. `states` replaces the states walked. Throws `InvalidOperationException` when no game install resolves, or a block's entity or behaviour throws while its signals are read. |
| `StageSoundLaw` | `Run(world, domain)`: every paid construction stage plays a sound. Each stage after stage 0 of a block whose entity carries `ExRightClickConstructable`, and each stage of its refits, paid by a survival player's click on the block, plays at least one sound through the world's `PlaySoundAt` during that click. The returned law holds the blocktypes, the stages paid and the findings. |
| `StatusLaw` | `Run(world, domain)`, and `MaxLines` (6), the most status lines one state prints: every block is placed in every variant as `InfoLaw` does and the text `Block.GetPlacedBlockInfo` gives a test player is read, fresh for every block, and after 5 s of block entity time and after `TestWorld.Reload` for one that names an entity class. A finding is a line that prints a coordinate triple (three signed integers joined by commas), a fresh text that contains the block's `blockdesc-` lang text when that text exists, or a state with more than `MaxLines` non-empty lines once the lines `ExRightClickConstructable` prints for its stages are removed. A placement, tick, reload or read that throws or logs is left to `InfoLaw`. |
| `ReloadLaw` | `Run(world, domain)`: every block that names an entity class is placed and ticked as `InfoLaw` does, then reloaded. A finding is each key of the ticked entity's tree that the reloaded entity's tree lacks, holds as another attribute type, or holds at the value an entity of the block spawned at a spare cell, with no placement or tick, writes although the ticked value differed; info text that differs over the reload; an entity of another class after it; and a tree write, spawn or reload that throws or logs. A placement, tick or info read that throws or logs is left to `InfoLaw`. |
| `NeighbourLaw` | `Run(world, domain)`: every block is set in every variant on a solid stand-in (`game:rock-granite`) as `InfoLaw` places it, the stand-in goes under each filler cell with air below, then on each free face of the block's cells the stand-in is set and cleared, each change followed by `TestWorld.NotifyNeighbours`. A finding is a set or clear that throws or logs, a cell holding another code after, an entity gone, a tree whose keys differ by `ExTree.Differences`, and the placement of a variant without an entity that throws or logs (one with an entity is `InfoLaw`'s); a variant is judged no further after its first finding. A block whose footprint holds the cell below its own stands on air. |
| `NetworkLaw` | `Run(world, domain)`: every block whose signals name a network is set in every variant (a filler host raising its fillers) and each connector its cells expose is found through `NetworkMembership.Resolve`; the first connector per network type, face and kind stands for the rest. Each connector of `domain` is stood face to face with every connector of the same type on the opposite face, members of other domains included, and `BlockNetworkModSystem.GetConnectedNeighbors` is walked from both. A finding is a pair joined from one side only, and a placement or walk that throws; a pair whose second structure would overlap the first is skipped. `Cases` counts the pairs joined from both sides, so a guard can floor them. `RunPorts(world, domain)`, run by `BlockLaws.Run` as `network port`, judges the ports of `domain`: a block that is an `INetworkConnector`, neither a `BlockNetworkNode` nor a structure filler, and answers for its own cell through `NetworkMembership.Resolve` (no membership of its entity does). Each variant is set as `Run` sets it and its faces read through `INetworkMember.HasConnectorAt` with the world and its cell; the first face per network type, face and kind stands for the rest. Each face is stood against every member connector `Run` finds on the opposite face, members of other domains included and ports' own connectors left out, and the pair couples when `BlockNetworkModSystem.GetConnectedNeighbors` walked from the member reaches the port. A finding is a placement or walk that throws, and a port face no member couples to; `Blocks` counts port blocktypes and `Cases` the pairs coupled, so a guard floors them apart from the member pairs. |
| `PortReloadLaw` | `Run(world, domain)`: every built variant of each block of `domain` with footprint cells has a member of the port's network type stood against each face on which a member hosted by a filler cell couples out of the structure. Both are unloaded and loaded back with the member first and with the port first, each with the graph kept and emptied, the network of whichever came first rebuilt from its root before the other initializes. A finding is a port the member never joins, a port a load leaves off the member's network, or a load that throws. A port of the vanilla mechanical-power network hosts no member and is not judged. The law empties the world's graph. |
| `InteractionLaw` | `Run(world, domain)`, or `Run(stand, domain, groups)`, which calls `stand` for a world per group on a thread each, stands every world before any click and judges every `groups`th blocktype in each, giving the findings of the one-world run in its order: every variant of every block (bar those carrying vanilla's `Unplaceable` behaviour) stands as `NeighbourLaw` stands it, and each cell's right-click interaction help (`GetPlacedBlockInteractionHelp`, read for a survival test player) gives the clicks: an empty hand on each cell, and each help line with its keys held (`sneak`/`shift`, `ctrl`/`sprint`), once per item it names, a fresh stack of that item in the first hotbar slot and one of each other line's item under the same action and keys beside it. Each click is made on a fresh placement: the block's `OnBlockInteractStart`, and when that declines, the held item's `OnHeldInteractStart`, then the step and stop (at 1 s) of whichever took it. A held flame (a firestarter, or a block that ignites) is instead held for 5 s in the client's click order, its box looked at and a firestarter's roll passing, here and in `HelpLaw`. A block with an entity is placed from a stack carrying, as `blockEntityAttributes`, the tree an entity of it writes, less `posx`, `posy` and `posz`. A finding is a placement or click that throws or logs (the engine's audit lines excepted), an entity whose `Pos` is not its cell after the placement, a click or the first case's `TestWorld.Reload`, and a click with a named item that both the block and the item refuse, or that changes nothing: not the hotbar, a cell's code or entity tree, the drops, nor anything said, given or played to the player. A variant is judged no further after its first finding. `RunFormed(world, domain)` stands each multiblock of the domain formed, one variant per combination of its variant groups other than `side` and `orientation`: the anchor placed, each cell it reports missing filled with the first block outside `game` that satisfies it and placed with its entity, the `game:` cells raised by `StructureRig` at the angle the anchor turns its layout to, and one monitor tick. A placement of the anchor or of a filled cell that throws or logs is a finding, keyed by the block placed; a structure whose placements are clean and that still does not complete is left to `MultiblockLaw`. `Blocks` counts the structures formed and `Structures` names each with its clicks. The anchor's cell and every layout cell holding a block outside `game` give the clicks, each made on a structure no earlier click changed (a fresh one is formed only after a click that changed, said or played something, or was a finding), and a finding names the block clicked; a cell is judged no further after its first finding. |
| `HelpLaw` | Game 1.22 and later. `Run(world, domain)`: every blocktype of `domain` that declares controls is stood up with every construction stage built, the help each selection box offers is read (a control's on its top and four side faces, a part's and that of a box with no id on its top), and each control's empty hand and each right-click line is clicked on a structure built afresh. A finding is a control that is no part whose empty-hand click is taken or changes something and that offers no right-click line on a face; a right-click line on a control, clicked as offered (its first item held, an empty hand for none), that changes no code, tree, drop or hand and gives the player nothing but an ingame error; and the same line on a part or a box with no id; and a line of either button whose hotkey is "sneak" or "sprint", the keys that move the body, where a click reads "shift" and "ctrl". A click that reaches a station's window toggle, or lands a block for a place line that lists no items, is a change. A refused empty-hand click that changes nothing exempts a control. Each line offered, of either button, is also read as text (HT1 to HT10) and as an icon (HI1 to HI3): at most 32 visible characters and 7 words, no comma, colon, "or", digit, bracket, key word, "when", "while", "if" or requirement word; no tool word on a line that shows no stacks, and no shown stack's name in the words. A line may end in one exempt parenthesis, "(hold)" or "(tool in off hand)", which of these rows only HI3 reads: the line's stacks must not show that tool. The rotate line of a network node is not judged. |
| `ContainerLaw` | `Run(world, domain)`: every variant with an entity stands as `InteractionLaw` stands it and is offered stacks until it accepts one: the clicks with a named item `InteractionLaw` makes, in order, on one placement (accepted when the hand gives up items and the entity's tree then holds more of the item, at any depth), then, for an `IBlockEntityContainer`, one of each of the world's items and then blocks put into the slot its inventory finds best suited. The entity is then reloaded through `TestWorld.Reload` and broken through the accessor's `BreakBlock`. A finding is another count of the item after the reload, a break whose drops hold fewer of it than the entity held, and a reload or break that throws or logs. `Blocks` counts the blocktypes with a variant that accepted a stack, `Cases` those variants. `RunFormed(world, domain)` forms each multiblock as `InteractionLaw.RunFormed` does and offers each family cell's entity stacks, reloads it and breaks its cell, on a fresh structure after each cell that took a stack or changed; a placement that throws or logs as the structure first forms is a finding. `Blocks` counts the structures a cell of which accepted a stack, `Cases` those cells, and `Structures` names each structure formed with the block and cell of each that accepted one. |
| `WorldEditLaw` | `Run(world, cases)`: a structure copied by WorldEdit saves what the original saves. Each case is built at two places, a copy of the first is pasted at a third as `BlockSchematic` places block entities, unturned and beside the standing original, and after three seconds the trees are compared key by key but for `posx`, `posy` and `posz`. A finding is a value that differs in the copy (`changed in a copy`), a production tick the copy does not run (`production stopped in a copy`), a cell whose network holds fewer nodes than the original's (`network smaller in a copy`), one that differs in the second build (`depends on its place`, an absolute coordinate), a case that stands no block entity, and a case of `Alone`'s whose placement or reload threw or logged; `Key` keys a difference by entity class, tree path and fault. `Alone(world, domain)` gives a case for each blocktype with a block entity, `Linked(name, steps)` one built by a setup file's steps, their cells offsets from the case. |
| `StorageLaw` | `Run(items, domain)`: every variant of each itemtype definition in `items` (the definition goldens, or `ExItemDef.ToJson`), its `*ByType` keys resolved against its code as the game's loader does and `skipVariants` and `allowedVariants` honoured, lists the vanilla `GroundStorable` behaviour or carries the `ExStorage.ExemptKey` attribute with a reason. A finding is a variant with neither, a blank reason, and an itemtype whose variant groups name no states (loaded from world properties), which the law cannot expand. Returns a `BlockLaws.Law` named `storage` counting itemtypes and variants. |
| `ClipLaws` | `Mirrored(shape, clip, opposite, tolerance)` compares two clips of one shape that key a swing in opposite orders, at every frame and half way between, and returns one finding for a clip the shape lacks or one for each element standing more than `tolerance` voxel (0.02) off. `Run(domain, defs, assemblies, exceptionsFile, prepare, assetRoot)` traces the `frame`, `play` and `run` clip actions every loaded variant of `domain` declares in `attributes.clipActions` (`ExBlockDef.ClipAction`), on a `ClientTwin` of its server entity, and returns the laws `clip action`, `clip time`, `animator key`, `clip driver`, `clip rest` and `clip exceptions`. An action is worked as a player works it: its `by` help lines are clicked on the server entity through `InteractionLaw`'s click path, two lines raising then lowering, each clicked until the entity's tree stops changing (at most 64), and one line toggling, clicked once each way; an action with only a `state` has the key written into the server's tree. The tree reaches the twin through `FromTreeAttributes` only when the server marked the entity dirty, and the client clock steps 1/60 s a frame. Expected poses come from a client animator built from the block's own shape file outside every cache, at full blend weight. `clip action`: the forward action makes the clip active and every part the clip moves reaches its end pose and the reverse its start, no tick moves a part more than three even steps (the part's whole move times the tick over `seconds`), a twin stood with the state at the far end shows the end pose on its first frame, a tree change the server never marked dirty is a finding, and so are an action naming a part the shape lacks or a clip that moves no part. A `play` action is entered from the first other `play` action sharing its `state` (the block is first put in that one's state), walks to the clip's end pose with no reverse, and a block loaded in its state shows the end pose at once; with no such action it enters from its own first frame. A `run` action is run for 0.4 of its `seconds` and then stopped, ten ticks being sampled after the stop: it is a `clip action` finding when it plays no clip, when stopping moves a part more than three even steps in one tick (a stop that snaps the clip to frame 0), or when a twin loaded running is not running on its first frame, and a `clip time` finding when its measured cycle misses `seconds`; a `run` action with a `when` is entered like a `play` one and not stopped. `clip time`: each way settles (every part within 0.5 degrees and 0.05 voxel for 5 ticks) within the larger of 10 % of `seconds` scaled by the share of the clip the way travels (from the frame it starts on to the frame it ends on, a whole clip being all of it) and 2 ticks; an action that plays no clip is `clip action`'s finding alone. `animator key`: every animated variant is built on one shared client cache, in code order, and a cache key serving two resolved shapes is a finding. A variant is traced when its entity has `BEBehaviorAnimatable` or its block declares actions; a twin that throws standing, or has no animator after its first frame, is a `<shape base> twin` finding. A finding is `<key> | <what> | <variant codes>`, the key `<shape base> <clip>`, or for `animator key` the two shape bases sharing a cache key sorted and joined by ` + `. `assetRoot` maps a domain to the directory holding its `shapes/`, null reading `RepoPaths.Assets`. The exceptions file is `tests/Invariants/clip-actions.json`, `{"static": {"<shape base> <clip>": reason}, "known": {"<law>": {"<key>": reason}}}`: a known row accepts its law's findings under its key, names the task that clears it in its reason, and is itself a finding when it accepts none; a known row under a law name that did not run is a `clip exceptions` finding. `clip driver`: every clip of a loaded variant's shape, animated or not, is named by one of its declared actions or has a `static` row with a reason; an undriven clip, or an action naming a clip the shape lacks, is a finding keyed `<shape base> <clip>`, and a `static` row that excuses no undriven clip (the clip has an action, or no shape carries it) is itself a finding. Items' shapes are outside it. `clip rest`: each `frame` action's clip held at its first frame is posed in a client animator and compared with the same animator given no clip, per part the action moves, at the tolerance of `clip action`; a part whose first frame is not the drawn pose is a finding keyed `<shape base> <clip>`, as a framed clip stopped at its first frame shows the drawn pose. Throws `InvalidOperationException` when a declaration is malformed (no clip, neither `state` nor `by`, an unknown pose, `lock`, or a `range` that is not two distinct numbers), or a declaring block's shape is missing. |
| `MirrorLaw` | Compares the mirrored hand of a two-handed block with the drawn hand reflected in the principal cell's x = 8 (`X`) or z = 8 (`Z`). `Shape(drawn, mirror, axis)` compares every element's corners and every face's texels at rest and at each keyframe, elements and clips paired by their order; `Boxes(drawn, mirror, axis)` the corners alone, at rest and in any order; `Layout(drawn, mirror, axis)` the cells and boxes of a layout, and names a cell with a reach, which it doesn't reflect. `UnlikePoses(poses, reflected, at)` compares the keys of one keyframe's poses. Each returns one line for each fault and none for a true reflection; `Boxes` returns at most one line. |
| `NameLaw` | `Run(world, domain)`: every variant of each block is placed at a fresh cell and the title of the cell and of each filler raised for it is read. A finding is a title that does not start with the held name of a stack of the block (a structure filler block is judged only as a filler), a filler whose title differs from its principal's, and a title read that throws. |
| `OccupiedLaw` | `Run(world, domain)`: every blocktype that declares a footprint is placed as a survival player would, its fillers' cells are read and cleared, and it is placed again once per cell with a solid block standing there. A finding is a block that lands from no stand, a placement that throws, one that lands over the taken cell, one that replaces the solid block, and a refusal that leaves a block in the cell aimed at or in another cell of the footprint. |
| `ReadingsLaw` | `Run(world, domain)`: every blocktype with a block entity and a footprint or controls is stood up with every construction stage built, and the block info of each selection box of each cell is read with that box as the player's selection. A finding is a box whose info lacks a line of the principal's readings, or whose read throws. |
| `StatusLaw` | `Run(world, domain)`: every variant is placed and its placed block info read. A finding is a coordinate triple, the block's `blockdesc-` text, more than `MaxLines` lines (construction stage lines not counted), a line over `MaxWidth` visible characters, or a line that states what the block takes or reads as an instruction. |

## Checks (`Checks/`)

Content validators, most wrapping [`ExpandedLib.Checks`](Checks) - the same rule the game runs at
load and `/exmod verify` runs on demand. A mod's own suite calls these against its own assembly and
asset tree; `RepoCheckSource` (below) hands one a corpus over your repository's own source tree, and
the internal (not public) `Checks/AssemblyCheckSource` does the same directly from `(domain, Assembly)`
pairs. Both resolve a block `class` key or a behaviour key by reflection over the domains'
assemblies, and a key none of them registers through the classes the install's vanilla mod systems
register, so `BlockStairs` or `MPAxle` resolves as it does in game.

| Type | What it checks |
|---|---|
| `AnimatorClips` | `Check(assetTree)` reads every shape under one asset tree's `shapes/` and returns `AnimatorClips.Result`: the shapes and clips read, and one finding per clip whose `onAnimationEnd` is neither `Repeat` (the default when absent) nor `Hold`, as `{shape}: clip '{code}' ends {mode}`. Such a clip leaves the animator with nothing active after one play, and a block drawn only through its animator vanishes. `onActivityStopped` is not read. `Key(finding)` keys a finding by shape and clip for `FindingLists.Assert`. Throws `JsonException` on a shape that is not valid JSON. |
| `AxisSigns` | `Check(assembly, placements)` places every concrete `BEBehaviorMPBase` type of `assembly`, through the placement given for it, in the four horizontal facings, runs `SetOrientations`, and returns `AxisSigns.Result`: one line per placement with its discovery face and `AxisSign`, and the findings. A finding is a type with no placement, a placement with no discovery face (a filler port's coupling face stands for it), an `AxisSign` that is not a unit on its discovery face's axis, or two placements on one axis whose signs differ: spin sense belongs to the axle's axis, and a signed normal runs half the orientations backwards. `MechanicalTypes(assembly)` lists the types a guard must place. |
| `BlockSignalCensus` | `Run(world, domain)` counts, per signal, the blocktypes and variants of `domain` among a world's registered blocks that carry it: block class, entity class, behaviours, placed groups, footprint, layout, nosnow cells, stages, network, mpenergy, mp connector, inventory, controls. `Run(domain, defs, assemblies, prepare)` first stands every variant of `defs` up in one world with the classes vanilla's mod systems register, the classes of `assemblies`, a started `MechanicalPowerMod` and exlib's structure filler; it throws `InvalidOperationException` when no game install resolves. The `Result` lists every signal in a fixed order, indexes a `Count` by signal name, and prints one line per signal. Both throw `InvalidOperationException` naming the block when a block's entity or behaviour throws while constructed. |
| `ChatSource` | `Check(srcDir)` reads the source under `srcDir` as text and reports each call of `SendMessage`, `SendLocalisedMessage` or `ShowChatMessage` outside a command handler: a method that returns `TextCommandResult` or takes `TextCommandCallingArgs`, or a lambda handed to `HandleWith`. Returns one finding per file, method and call name, as `{file}: {method} calls {call}`. Throws `DirectoryNotFoundException` when `srcDir` does not exist and `IOException` when a file cannot be read. |
| `CollectibleMappings` | reads C# source for schematic pastes: names each block entity or behaviour that saves an `ItemStack` and does not override both `OnStoreCollectibleMappings` and `OnLoadCollectibleMappings`, and each stack mapped with `FixMapping` that is not handed to its collectible's `OnLoadCollectibleMappings` |
| `ChatText` | `Check(domain, srcDir, langDir)` reads the lang keys named in the arguments of a chat call (`SendLocalisedMessage`, `SendMessage`, `ShowChatMessage`, `TextCommandResult.Success` and `.Error`), as literals or as string constants assigned a literal key, and reports a value in any locale that holds a raw `<`, a raw `>` or a `<hk>` tag: chat output is VTML, so `<` swallows the rest of the message and a bare `>` (as in `->`) blanks a command result or notification line. A key built by concatenation or passed through a variable is not read, and a key a locale lacks is left to `LangCallSites`. Returns the keys read and one finding per locale, key and defect, as `{locale}: {key} ({file}): {defect}`. |
| `CheckHelperAttribute` | `[CheckHelper("reason")]` marks a public static member of a check type that returns data rather than findings (a reader, a path, a collector); `PlantedDefects.Survey` counts it exempt. |
| `CodeLiterals` | A domain-qualified block-code string literal in source that can never resolve because it names a variant-grouped block by its bare base code. |
| `CodePrefixCollision` | No block's base code is a proper prefix of another's at a `-` boundary - a wildcard built from a base code must not also match an unrelated block. |
| `CommentStyle` | The mechanically unambiguous comment rules over a set of C# sources (`Sources` reads them from folders under a root and throws `DirectoryNotFoundException` naming a missing one): `EmDashes`, `HtmlEmphases` (`b`, `i`, `em`, `strong`), `MarkerGlyphs`, `NonAscii` and `FillerOpeners` name each comment line that breaks them; `LongDocBlocks` names a run of `///` lines over 16, `StackedParagraphs` one holding more than 3 `<para>`, `LongRemarks` a run of `//` lines over 2 and `LongSummaries` a `<summary>` over 5 lines, the last two skipping files under `Migrations/` or named `Released*`. Each returns `path:line` findings, empty when clean; `Report` formats them for an assertion. |
| `CollectibleMappings` | `Sources(modFolders)` reads each mod folder's C# sources, and `UnmappedStacks(files)` names each file that saves an `ItemStack` without overriding both `OnStoreCollectibleMappings` and `OnLoadCollectibleMappings`, or maps a stack with `FixMapping` without handing it to its collectible's `OnLoadCollectibleMappings`: a pasted schematic would keep the other world's ids. |
| `CostSelectorOverlap` | No two recipe-cost selectors in a catalogue can match the same block (`ExRecipeCosts` applies every entry in sequence, not first-match). |
| `CraftWalk` | `Run(world, domain, kitFile, exceptionsFile)`, or with a last `owns` predicate on product codes that limits the crafting to the recipes it accepts (`CraftWalk.Shard(shard, shards)` is one of a split that owns every product once; reading, reaching and every other check run whole in each, and a known row of a product another shard crafts is not judged stale), walks `domain`'s craft chain over the grid, smithing and clay forming recipes `world` loaded (`LoadAssets` then `LoadRecipes`), the jobs (each waits on the first of its machine's `blocks`), the route stopping points of the blocks `ExlibChecks.Runs` names, the `ExlibChecks.Produces` declarations with a block and inputs, the `Dry` transitions into `domain`, and the constructions (each waits on its `core:` code and its stages' required stacks), and returns `CraftWalk.Result(Summary, Findings, Crafted)`, whose `Steps` list the seconds of `read edges`, `reach`, `execute` and `check` and `Timings()` prints them one per line; `Crafted` lists each grid recipe crafted without a refusal as a `CraftWalk.CraftedEdge(Output, Recipe, Station)`, the station being the placed block's code or `CraftWalk.HandGridName`. It starts from `GatheredSources`, the `ExlibChecks.Gathered` declarations and the kit, fires every edge whose needs are reached, round by round, and fails with one line per root cause: a creative-tab kind nothing reaches, a `game:` ingredient in none of those lists, a kit row matching nothing loaded. A construction whose block nothing reaches is named by what the block's recipes wait on, or as `no recipe makes the block <construction> is built on`. Each grid recipe is classed when read: the hand grid, or a grid station when wider or taller than 3 x 3 or when it has a craft sequence. Each fired grid recipe is then crafted once, laying the first variant of every wildcard that was reached before the recipe fired: a recipe that fits 3 x 3 and has no sequence in the hand grid, a wider or taller one (a set member) or a sequenced one at the first placed `ICraftStation` whose orders hold it. The stations are one of each block of `domain` with a block entity and each `ICraftStation` block of another domain the walk reached (a kit row brings in a station of a mod depended on), placed as a setup's `place` does and, when the entity carries an `ExRightClickConstructable`, completed as a setup's `complete` does, so a construction-gated station crafts instead of refusing. A craft the matcher refuses (`does not match`), a press that yields nothing or another stack (`station refuses`) and a set member or sequenced recipe the hand grid takes (`hand grid takes`), a sequence step naming a tool nothing reached (`which nothing reached`) and a wider or taller recipe no placed station holds (`no placed station holds`) are findings; a job of the shared job format is crafted at the placed station whose order names it (`no placed station holds` otherwise), except one of a `strokes` machine, which the machine works itself; those, smithing, clay forming, routes, machine products, drying and constructions are followed, not crafted. `kitFile` is `{ "game:code": { "route": "how vanilla makes it" } }` (a bare string is the route; `*` stands for any states); `exceptionsFile` is `{ "<finding key>": { "why": "...", "task": "..." } }` (a bare string is the reason), and a row matching no finding is a finding. Missing files are empty. Summary: `craft walk <domain>: K kinds, R recipes fired (E executed, G followed), U undeclared, T on trust, F failures`. Throws `InvalidOperationException` for a file that is not an object or a row without its route or reason. |
| `DefinitionAssets` | The asset paths a mod's code-first definitions name (shapes, textures) exist on disk - different from the goldens, which only pin what a def emits. |
| `DefinitionCatalogue` | Whether a code names something a mod registers, over blocks and items together (most callers hold a `JsonItemStack` whose `type` decides the registry). |
| `DefinitionCodes` | Expands code-first block definitions into the concrete block codes they register, leaving out the codes the definition's `skipVariants` wildcards match, so a test can stand up a world holding the blocks the mods ship. |
| `DefinitionGoldens` | Golden-file oracle for code-first definition parity - collects a mod's defs (`Collect`, shared and read-only; `CollectOwned`, built per call for a caller that changes them) and, when the assembly carries `ExDomain`, one undecorated def for each blocktype, itemtype and recipe file of the domain (a file at a code-first def's location that states what the def builds adds nothing; `InvalidOperationException` when it differs), compares each against `goldens/{domain}/{Location.Path}` (`CheckGolden`), checks the golden set exactly covers the defs (`CheckCompleteness`), and rewrites the goldens `EXLIB_WRITE_GOLDENS` names (`WriteAll`). `WriteAll` throws `InvalidOperationException` naming the value when a fragment matches no golden and does not start with another domain and a game asset category (`AssetCategory.categories`). |
| `DefinitionJson` | Shared lenient JSON reader for def-emitted JSON (comments + trailing commas), plus field accessors the mega-block guards pin against. |
| `DefinitionLocations` | `Check(defs)` groups the definitions by `Location`, ignoring case, and reports each location more than one of them holds: the registry keys on the location and a second definition replaces the first without an error, so a variant group does not separate two families. Returns `DefinitionLocations.Result`: the definitions read and one finding per shared location, as `{golden path}: {n} definitions share this location`. |
| `DefinitionParity` | Semantic comparison of an authored `ExBlockDef`'s emitted JSON against the hand-written blocktype JSON it replaces. |
| `DescriptionText` | `Check(langDir, stations)` reads `en.json` and holds every `itemdesc-` and `blockdesc-` value to at most `MaxSentences` (2) sentences of at most `MaxLength` (200) visible characters in all, no `you`, and none of the words the generated item lines own, a station named in `stations` included. `Rows(value, stations)` returns the rows one value breaks. `Check` returns one finding per key and row, as `en: {key}: {row}`. Throws `FileNotFoundException` when `en.json` is missing, `IOException` when it cannot be read and `JsonException` when it is not JSON. |
| `FindingLists` | `Assert(findings, allowed, known, keyOf)` holds a guard's findings against its two lists: `allowed`, permanent exceptions, and `known`, defects awaiting a fix, each keyed to its reason. A finding neither list keys fails, and so does a known key that keys no finding; `keyOf` picks the key (the file before the colon, say), the whole finding by default. Throws `InvalidOperationException` naming each, or `ArgumentException` for a key on both lists or an entry with a blank reason. |
| `GridRecipes` | `Check(domain, family)` runs `GridRecipeShapeCheck`, `GridRecipeCollisionCheck` and `GridOutputVariantCheck` over `domain`'s grid recipes, with the recipes and block definitions of every `(domain, assembly)` pair in `family` as those they are held against. `Check(domain, grids, family)` holds them to `grids`, a list of `(Size, Station)` pairs, for this run only, in place of the grids declared with `ExlibChecks.CraftingGrid`; the hand grid is always held, a size of 3 or less adds nothing, and null keeps the declared grids. Both return `GridRecipes.Result`: the grid recipes read and one finding per violation, prefixed with the check's name. Throws `ArgumentException` when `family` does not hold `domain`. |
| `GuardOfAttribute` | `[GuardOf(typeof(X), nameof(X.M))]` on a guard class of a suite names each check it calls; the guard is proven by those checks' planted-defect tests. `HarnessUse.UncalledGuards` fails a file that never calls a member it names. |
| `HandbookFiles` | The handbook page files a repository ships: `Domains()`, `Texts(domain, language)` as the page shows them, and `Problems(domain)`, which lists a page missing in a language, a page file no descriptor names, a `text` key beside page files and a `handbook://` link to a missing page. |
| `HandbookText` | `Lines(capi, stack)` reads the sections exlib generates for a block's handbook page (the Guide line, Operating, Drives or Driven by, Part of, Built in place, Refits, and Refit bill on a diagram) as plain text: each heading as its translated line, each line with a stack as the text that names it and a page link as `text -> page code`; empty for an item or a block with no generated section. `PickPage(capi, pos)` returns the page code Shift+H opens for the block at `pos` (its `OnPickBlock` stack, then the collectible's `IHandBookPageCodeProvider`, then the stack's own page code), null when the block picks nothing; `HasPage(capi, pageCode)` tells whether a handbook stack has that page. |
| `Holdable` | `Run(world, domain, kitFile)` lists which codes of `domain` a survival player can hold as a stack: `world` is loaded as for `CraftWalk`, and a code is held when something yields it (a recipe output, a craft sequence or machining byproduct, a smelted, crushed, ground, fired, harvested, squeezed or juiced stack, a transition product, a gathered declaration, a produced declaration of an item, the kit, or a block drop, read through `GetDrops` where the block's class or behaviours override it). A block made in place (a produced declaration or a machine product) is held only when its own drops include its own code: one whose drops yield other codes is `No`, naming them, and one whose drops cannot be read is `Unsure`. It returns a `Holdable.Census`, whose `Drops` lists the codes each block drops and whose `Entries` are of `Holdable.Entry(Code, Type, State, Why, Creative)`, `State` being `Yes`, `No` or `Unsure` (a probe that threw or returned null, a code a recipe asks for that nothing yields, a code only its own drop yields), and `Census.SkipOf(code)` answers `not holdable` or `creative only` for a `No` and null otherwise, so a view gate skips what a player cannot hold and keeps judging the unsure. `Write(census, variable)` writes the tab-separated census, then `#` count lines, to the file the environment variable (`EX_HOLDABLE` by default) names, and returns the path, or null when it is unset. Throws `InvalidOperationException` for a kit file that is not an object or a row without its route. |
| `HarnessUse` | Rules over a suite's own test sources: `CompletionWrites` names every statement that writes `StructureComplete` by reflection, directly or through a `PropertyInfo` or `FieldInfo` local bound to it by name, or through its setter from a test subclass, instead of standing or breaking the structure; `HalfBehaviours` names every `BlockBehaviors` assignment whose receiver is never given `CollectibleBehaviors` in the same file, which `GetBehavior` reads; `GameConstrainedGenerics` names every `where` clause in a file declaring a `[Fact]` or `[Theory]` whose constraint is a game type, or derives from or implements one, and every static field in any file whose type is a tuple, `(A, B)` or `ValueTuple<A, B>`, naming such a type, resolved against the test assembly and its references. `UncalledGuards` names every `[GuardOf]` whose file never writes `Type.Member` for the check it names outside the mark, comments, string literals and `nameof`. `UncalledPlants` names every `[PlantedDefect]` whose test never reaches the member it names: neither its body nor a method of the same file it names, followed through further such methods, names the member outside comments and string literals. `Unpremised` names every guard file that never calls `Premise`; it reads presence in the file, so one call passes every guard the file holds. `SubstituteLoggers` names every `Substitute.For<ILogger>`, the type bare or namespace-qualified, whose entries no `RecordingLogger.Expect` can declare. Each returns `file:line: reason` lines, empty when clean; the guard in each suite holds its allowed files. |
| `InfoReach` | `Check(goldensDir, declared)` holds that every info line a blocktype declares is shown by some setup: the setups write the keys each block code printed to golden files (`SetupRunOptions.InfoKeys`), and a declared key that no golden of that block code holds is a line no state of the block reaches. `declared` maps a block code to its declared keys. Returns one finding per declared code and key, as `{code} declares {key}: no setup shows it`. Throws `DirectoryNotFoundException` when `goldensDir` does not exist, `IOException` when a golden cannot be read and `JsonException` when a golden is not a JSON object of arrays. |
| `LangCallSites` | Every lang key a mod's own source hands to `Lang.Get` (and its `IfExists`, `Matching` and per-language `L` forms)/`SendLocalisedMessage`/`ActionLangCode`/`SendIngameError` exists in every locale it ships. |
| `LangCoverage` | Every block code a mod registers resolves to a name in every locale it ships (an unresolved key silently renders as the raw key). |
| `LangKeys` | Every literal `Lang.Get("domain:key")` under a mod's source roots resolves in one lang tree's `en.json`. |
| `LangParity` | Every locale in one lang tree carries exactly the English key set, with matching `{0}`-style placeholders. |
| `LayoutTable` | Reads a code-first multiblock layout's emitted table back into a per-cell block code, so a test can pin against the drawing rather than the JSON. |
| `LayoutWildcards` | `Check(defs)` reads the block codes of every `multiblockStructure` layout among `defs` and reports a `*` not preceded by `.` inside an `@(...)` alternation: the game reads `*` outside the group as a glob but the body as a regex, so `@(air|hearthmetal-*)` refuses `hearthmetal-pigiron`; the regex form is `.*`, and a `*` after the `]` closing a character class passes. Returns `LayoutWildcards.Result`: the layouts read, the alternations among them and one finding per offending code, as `{golden path}: {code} has * not preceded by . inside @(...)`. |
| `LoopingAnimations` | No looping clip under one asset tree's `shapes/` unwinds a whole turn across its wrap, or poses an element at only one end. |
| `MachiningChecks` | Four checks over the jobs of the machine tools, the `config/jobmachines` machines of the `machining` schema, each returning a list of findings, empty when clean; call them after `LoadAsGame`, with no registry argument, to read `JobRegistry.Shared`. `Riding(world, jobs, shapeFile)`: every seat a job uses that names a `parent` names an element of the shape of a block in `world` working the machine, one that a clip's keyframe moves itself or through an ancestor, so a piece held there follows it; a machine with such a seat taken that no loaded block with a shape works is a finding, as is a missing shape file. `Offered(jobs)`: one finding per job the machine leaves out, one that works the same piece by the same step and diagram as an earlier job or poses an item otherwise than one does. `Envelopes(world, jobs, shapeFile)`: the input's drawn extents (`ShapeExtents.Of`, longest first) fit the step's `envelope` (longest within `length`, second longest within `across`); the input is found in `world` as an item or block and its shape file by `shapeFile(shapeBase)`, by default `game:` shapes from the install's `assets/survival/shapes`, then `assets/game/shapes`, and other domains from `RepoPaths.Assets`. An input with no shape, no loaded item or no shape file is a finding; a step with no envelope takes any piece. `CuttingsMass(world, jobs)`: the byproducts' `materialUnits` summed over their counts are at most the input's units less the output's times the job's count; a job whose input or output has no units, or whose byproduct is not loaded, is passed over. |
| `MegablockFrames` | Relates a mega-block's drawn mesh to the cells it declares, cell by cell. `Misfit(shapePath, spinDegrees, principal, structureAngle, overhang, reaches)` samples the surface of every leaf element at rest on a half-voxel grid, assigns each sample to a cell (a sample on a boundary counts on its element's side), and takes its reach as the largest per-axis distance in voxels to the nearest declared box: the principal's cell, and each declared cell as its `collisionBox`/`collisionBoxes`, or whole when it has none or only a refit's, with the shut leaves of its doors. A reach past `overhang` (0.25 block, 4 voxels) is reported with its element path, size and cell, per cell and leaf element; the first line ends with the spin and footprint angle that must agree. `reaches` is a list of `MegablockReach(Element, Cell, Max, Reason)`: the reach of the named element and every element under it into that cell passes up to `Max` voxels, the nearest nesting entry holds, `Cell` is in the north frame and turns with the structure angle; an entry with an empty `Element` and no `Cell` covers the whole shape in every cell, for a body drawn leaning out; an entry naming no element or reached by none is reported too. `Run(domain, defs, assemblies, reachesFile, prepare, shapeFile, drawn)` measures every loaded variant of every `IFillerHost` block of `domain` with its resolved shape base and `rotateY` and the block's own `IFillerHost.StructureAngle`, and returns the law `megablock frames` with findings keyed by variant code (entry findings by shape base). `ReadReaches(path)` reads the reaches file: a JSON object keyed by shape base (`iiex:boiler/cornish`) holding `{ "element", "cell": [x, y, z], "max", "reason" }` entries, `element` and `cell` left out together for the whole shape. `drawn` names the top elements a variant draws, the others are not measured; null measures all. Clips are not measured. |
| `MultiblockCodes` | Every block code a `multiblockStructure` layout asks for is a block some mod defines (a dangling cell code throws nothing and passes the goldens). |
| `NameForm` | `Check(langDir, properNouns)` reads `en.json` and holds every item and block name to the form of a name in English: sentence case with proper nouns from `properNouns`, the material word first or in a bracketed family, no ` - <Metal>` suffix, no digit outside a size or bundle form and no bare kind word. `Materials` and `Kinds` list the words `Rows(name, properNouns, materials)` reads by default, and `Rows` returns the rows one name breaks. `Check` returns one finding per key and row, as `en: {key}: {row}`. Throws `FileNotFoundException` when `en.json` is missing, `IOException` when it cannot be read and `JsonException` when it is not JSON. |
| `NetworkNodeContract` | The two structural rules a definition must obey to end up on a network graph: a `BlockNetworkNode` def declares a `type` variant state, and its orientation states resolve. |
| `OpenLayoutCells` | `Check(defs)` walks each column of every `multiblockStructure` layout among `defs` down from its top cell. In a column topped by an open cell (one the layout completes with air: the first alternative of its code is `air`), the first solid cell below the open run and the open cell directly above it must carry `CellRoles.NoSnow`: snow lies on the one and settles in the other. A column topped by a solid cell, or holding no solid cell, requires nothing, and an extra mark is never a finding. Returns `OpenLayoutCells.Result`: the layouts read, the cells required and one finding per unmarked required cell, as `{golden path}: ({x},{y},{z}) {what} carries no nosnow`. |
| `PinnedNetworkNodes` | No shipped layout pins the orientation of a network node - a node picks its own orientation from its neighbours. |
| `PlantedDefectAttribute` | `[PlantedDefect(typeof(X), nameof(X.M))]` on a `[Fact]` or `[Theory]` that feeds rule `M` a planted defect and asserts the finding; the test proves every overload of `M`. |
| `PlantedDefects` | `Survey(sourceDirectory, checks, tests, filePattern, member)` sorts the public static members (methods, properties, fields) of the check types into a `PlantedDefects.Census`: `Proven` by a `[PlantedDefect]` test in `tests`, `Helpers` marked `[CheckHelper]`, and `Unplanted`, the rest in file order plus every mark naming no member, sitting on a method that is not a test or on a skipped one (a set `Skip` proves nothing), or a helper without a reason. A check type is a public top-level type of `checks` that a file in `sourceDirectory` is named after or declares, so a second type in one file is surveyed too; a file named after no top-level type of `checks` adds a `File: the file names no type` line to `Unplanted`. `member` narrows the survey to one name (`"Run"`). Throws `InvalidOperationException` when no file names or declares a type. exlib's own meta-test runs it over `Checks/`, `Laws/` and every `*Check.Run` and fails, through `FindingLists.Assert`, on any unplanted member; before game 1.22 it allows the `StructureBreaks` and `BreakLaw` files, which compile on 1.22 and later only. `Unproven(suite, invariantsDirectory)` names every guard class in the folder it is given (the type each `*.cs` file is named after) that carries no `[GuardOf]` and declares no public static member a `[PlantedDefect]` test names, every `[GuardOf]` naming no member or a `[CheckHelper]` member, which proves nothing, and every file naming no type; the `UnprovenGuardTests` of exlib, iiex and siex each fail on any of them. |
| `Premise` | What a guard assumes about its corpus, asserted before its rule runs. `NotEmpty(corpus, what)` returns the corpus as a list and throws `InvalidOperationException` when it is empty; `Covers(read, census, what)` throws naming each census entry not read, or when the census is empty; `Covers(goldenPaths, domain)` takes the census from the domain's golden blocktypes, keyed as `DefinitionGoldens.RelativePath`. Every guard file in a suite's `Invariants` folder calls one, or is allowed by that suite's `HarnessUseGuards`. |
| `ProcessTextExport` | `Build(text, words, domain)` is the process text generator's lists for the collectibles of one domain: for each, the routes that make it and the routes it goes into, each with its detail lines; the two hands of a machine are one item, under the drawn hand's code. `PathOf(modId)` is the file the wiki reads, `wiki/_generated/process-text.json`; `Check(path, built)` writes it when `EXLIB_EXPORT_PROCESS_TEXT=1` is set and otherwise compares, returning null or the problem; `Compare(path, built)` only compares. |
| `WikiRoutesExport` | `Build(world, domain, skip, heatOf, nameOf)` is the bill sources' ways of one domain as the wiki's `routes.json`: a step for each edge `Bill.Edges` reads that makes a code of the domain or takes one, and for each smithing recipe of a game code those steps take, with the code, count and `kept` of what it takes, its byproducts, its station block, `hand` or `machine`, its work and its heat, and the lang name `nameOf` gives each exact code. Every way is a step, the ones `Bill.Routes` ranks behind another too; codes that differ only by turn are one; a declared product of a code another edge works is left out, and so is a refit, which makes no code. `PathOf(modId, file)` is the file under `wiki/_generated`; `Check(path, built)` writes it when `EXLIB_EXPORT_WIKI_ROUTES=1` is set and otherwise compares, returning null or the problem. Game 1.22 and later. |
| `PressureVesselGate` | The one place a fastener choice is a hard gate rather than a substitution: a pressure vessel must be riveted. |
| `RecipeCodes` | Every grid recipe's block output names a block the mod registers (an output is exact, never a wildcard selector). `SmithingCodes` names every smithing recipe with no code and every code two recipes share. |
| `ReferencedCodes` | Every code a mod's recipes, construction stages and definition bodies point at (as opposed to register) that names nothing. |
| `SelectorCoverage` | Every block code a golden blocktype's `variantgroups` produce matches a `shapeByType` pattern, and every handbook `groupBy` selector it declares matches a shipped code somewhere in its domain's golden corpus. |
| `RefusalText` | `Check(langDir)` holds the value of every `ingameerror-*` and `placefailure-*` lang key in `Locales` (en, ru, uk) to one reason in one sentence of at most `MaxLength` (80) visible characters, a placeholder counting `PlaceholderWidth` (8), with no terminal period, at most one colon, no hyphen chain, no person word, no key word outside `<hk>` and no exclamation mark. `Rows(locale, value)` returns the rows one value breaks. `Check` returns one finding per locale, key and row, as `{locale}: {key}: {row}`. Throws `IOException` when a lang file cannot be read and `JsonException` when it is not JSON. |
| `DefinitionLayouts` | `Resolved(def)` gives the definition's JSON with its layout file read into it: `fillerOffsets`, `principalCell`, `controls`, `moving` and the stages' elements in place of `layout`, for a guard that reads them off the JSON. |
| `SelectiveElements` | `Check(defs, domain, shapesDirectory)` reads every `selectiveElements` array in `defs` (the `shape` and each `shapebytype` entry) against the `base` shape of the object that carries it, and reports a path that names no element of the shape, a path ending in an exact name whose element has children, and an array beside no `base` or beside a shape file that does not exist. The game matches one path segment at a time and an exact name draws the element and drops its children, so `Base` draws an empty picture where the block's own mesh is used; the subtree form is `Base/*`, and a prefix wildcard such as `Axle*` also passes. A leaf named exactly passes. A `base` of another domain is not read; on a definition with `shapebytype`, an array beside no `base` is the copy `ToJson` spreads into the entries, which are read instead. Returns the arrays and paths read and one finding per path, as `{golden path}: {path}: {reason}`. `Composed(paths, shapeFile)` judges the list a block entity composes at run time, in the order the game reads it, by the game's own matching: a path that names no element, or whose element has a descendant the game does not draw, is a finding `{path}: {reason}`; a bare group name before its `/*` draws the group without its children, so the list `Vessel/Shell`, `Vessel/Shell/*` is judged as the game takes it. Throws `IOException` when the shape file cannot be read. |
| `ShapeExtents` | The bounding box (in voxels) of everything a shape file draws; `Measure` gives the sorted extents and the fill of the elements `selectiveElements` keeps. |
| `ShapeTextures` | No shipped shape's `textures` map holds a path on the author's disk (a leading slash, a drive letter or `wsl.localhost`), which the game would read as an asset location and draw as the missing-texture placeholder: `IsEditorPath` tests one value, `EditorPaths` names every such value under a shapes folder. `Missing` names every texture of a shipped shape or a loaded collectible that has no png. |
| `GiveUse` | `DirectGives` names every line of a set of source files that calls `TryGiveItemstack` outside `ExDrops`, since the game answers true when only a part of the stack fits. |
| `SoundUse` | `ShortRepeats` names every `ExSounds.PlayThrottled`/`PlayLoop` call in a set of source files whose sound is not a catalogue constant or whose interval is shorter than the clip; `UndisposedLoops` names every type in an assembly that holds an `ILoadedSound` itself, or an `ExSoundLoop` its own `OnBlockRemoved()` or `OnBlockUnloaded()` never calls `Dispose` on, directly or through a method of the same type; `DirectSounds` names every `PlaySound*` or `LoadSound` call in a set of source files outside `ExSounds` itself, since such a sound skips `ExSounds.MachineVolume`. |
| `SourceLaws` | Twelve laws over C# source text with comments and strings blanked, each returning `file:line: subject; reason` lines that `Key(finding)` keys by file and subject; `Key` throws `ArgumentException` on a line of another shape. `StaleOnExchange`: a block entity type that builds an animator (`InitializeAnimator`, `ToggleAnimator`, `ConstructedAnimator`), registers a renderer, takes an `ExMeshCache` mesh outside `OnTesselation`, or writes a `MeshData` field or auto-property it declares (`=`, `??=`, `out`), with no `OnExchanged` override of its own; an override that never calls `base.OnExchanged`; and, as `Type.field`, each such field an override neither assigns nor clears (`??=` is no clear). `UndrivenRotor`: a type whose file names the mechanical-power world (`BEBehaviorMP*`, `BEBehaviorMp*`, `IMechanicalPowerDevice`, `MechanicalNetwork`, `IMpEnergy*`, `MpEnergyNetwork*`, `MpShaft*` or either mechanical-power namespace) and that sets a non-literal `AnimationSpeed` without naming `MPAnim.FrameFromAngle`, `LockFrameToAngle`, `AdvanceFrame` or `DrivenAngleRad`. `LetterFacing`: a `BlockFacing.FromCode` call with no `?? BlockFacing.FromFirstLetter` fallback. `UnguardedSearch`: an element read off a `SearchBlocks` result, directly or through its local, before the enclosing block checks its length. `CachedTunables(files, configAssemblies)`: a member of a type that holds a copy of a value of a config store registered with `Manageable = true` in the given assemblies, taken in a field or property initialiser, a constructor, `Initialize` or `OnLoaded`, a `ModSystem`'s `StartPre`, `Start`, `StartServerSide`, `StartClientSide`, `AssetsLoaded` or `AssetsFinalize`, or a method of the same type one of those calls by name; a read behind `=>`, in a lambda or into a local is live. `DisplayOnlyTunables(files, configAssemblies)`: a value of such a store every read of which sits inside a `Lang.Get*` argument list; a read is `Accessor.Value` or an unassigned `.Value` on a config instance, a property whose whole expression body is the read stands for the value, and an `override` one counts as read by its base. `UnreadTunables(files, configAssemblies)`: a value of such a store with no read at all, named at its declaration in the config type the files must declare. `ContainerDialogPackets`: a type over `BlockEntityContainer` that constructs a `GuiDialogBlockEntity` subclass while neither it nor a base overrides `OnReceivedClientPacket`, bases followed through the files and then looked up in the game's and exlib's assemblies, or whose base is found in neither; a constructed type named `*Dialog*` (not `Dialogue`) whose bases end in neither is named as a dialog that cannot be read. `InlineParticles`: a `new SimpleParticleProperties` outside `ExpandedLib.Industry/Helpers/ExParticles.cs`. `SharedPathEdits`: a `WithPathPrefix` or `WithPathAppendix` call, or its `Once` form, on a location not visibly fresh. `AbsolutePositions`: a coordinate put into a tree inside a `ToTreeAttributes`, a `DeclareState` or a method named `Save*` or `Write*`, outside `ExpandedLib/Blocks/SavedOffset.cs`; the difference of one axis of two positions passes. `UnaskedBreaks`: a block's `OnBlockBroken` override that calls `SpawnItemEntity`, `SetBlock`, `ExchangeBlock`, `RemoveBlockEntity`, `RemoveNode`, `RemoveFillers`, `Clear`, `TakeAll` or `MoltenSpill.Land` ahead of both `base.OnBlockBroken` and `BlockBreak.Refused`, or after the base call with no `BlockBreak.Stands` between, or that calls neither; a call behind another method is not seen, and an override of a block behaviour or a block entity is not judged. The three tunable laws throw `ArgumentException` when the assemblies hold no manageable config type, and `UnreadTunables` when the files do not declare one. |
| `ShippedJson` | Every JSON asset under one shipped tree parses, carries no control character, and (under `patches/`) declares the side each entry runs on. |
| `StageWildcards` | `Check(domain, family)` runs `StageWildcardsCheck` over the construction stage tables `domain`'s definitions declare, with the block definitions of every `(domain, assembly)` pair in `family` as the catalogue its family wildcards are decided against, and returns `StageWildcards.Result`: the blocks and stages read and one finding per broken rule, prefixed (a) to (g). Throws `ArgumentException` when `family` does not hold `domain`. |
| `StructureBreaks` | Every definition with filler offsets or construction stages, in every variant, stood up in a fresh `TestWorld`, whose break and removal hooks are on, and broken by a survival player from the principal and every filler cell, at each construction stage and then at each stage of each refit, on a finished structure holding the refits that one needs. Each stage past 0 is paid through the block's own interaction, exlib's `ExRightClickConstruction`, in each `StructureBreaks.Payment`: `Survival`, `CreativeWithCtrl` (construction charges nothing and records `wood` oak, `metal` iron and any other key as its ingredient's first `allowedVariants`) and `Creative`, which pays from the hotbar. A wildcard ingredient is paid in its next allowed variant, one wildcard stage after another, or in the variant an earlier stage stored under its key, and a stage that stores a key is first offered that key in two variants and must refuse it. A break fails when it throws, leaves a cell of the structure standing, or drops other than the definition's resolved `drops` plus stage 0's materials and what every paid stage took, at the salvage ratio; a stage that cannot be paid, or takes a mixed payment, fails as not stood up. `Run` takes code-first definitions, each break in a fresh world, or a world `LoadAssets` filled, every break in that world, with an optional block filter. It returns the blocks, variants and breaks covered, one line per failure, and in `Spawned` every break with the stacks it spawned, its `Stage`, the `Refit` that stage is one of (null for the base) and its `Paid` payment; see [Breaking every structure](Testing-Harness#breaking-every-structure-structurebreaks). |
| `TooltipWidth` | `Rows(text, width)` breaks a tooltip's text into the rows the game's item info box wraps it to, from Arial's advance widths and kerning at 16 px (Latin and Cyrillic); `Column(guiScale)` is the width the box wraps at (288 GUI units at scale 1, 250 at 1.5, 211 at 2); `Advance(text)` is one line's width. Markup tags have no width. |
| `TreeKeys` | Golden-file oracle for a block entity's save shape - the keys `ToTreeAttributes` writes, pinned against a committed golden the same way `DefinitionGoldens` pins a def's JSON; see [Pinning a block entity's save shape](Testing-Harness#pinning-a-block-entitys-save-shape). |
| `DeadKeys` | The keys only one side of a block entity's save knows: `OfDeclared` loads each entity `TreeKeys.OfDeclared` probes from a filled tree that records its reads, then from it without each key in turn, and lists the keys written and never read and those read and never written. A key written only in a state the filled tree does not reach is listed as never written. |
| `VanillaToolTiers` | Vanilla pickaxe tool tier constants (`Bronze`/`Iron`/`Steel`), for pinning a block's `requiredMiningTier`. |
| `VariantLiterals` | `Check(defs, srcDir)` reads every `.cs` file under `srcDir` for a string literal compared with a variant value (`Variant["key"] == "x"` or `!=`, either way round, an `is` pattern, each arm of a `switch`) and reports a key no definition in `defs` declares and a literal that is no state of its group. A group sourced from a worldproperty accepts any state; a lookup through a variable or `TryGetValue` is not read, and a line that is only a `//` comment is skipped. A variant a vanilla block declares is the guard's to allow. Returns the comparisons read and one finding per file, key and literal, as `{file}: Variant["{key}"] against "{literal}": {reason}`. |
| `WikiParity` | Reflects the API the wiki teaches against the API the assembly actually has. A page from which no symbol resolves is a finding too, unless `Check`'s `symbolFree` names it (a navigation page such as `Home.md`). |
| `RenderFrameTime` | `Unguarded(sourceFiles)` returns one `file:line: reason` per read of a render-frame handler's `deltaTime` that is not the second argument of `ClientFrame.Dt`, so nothing the handler advances moves while the game is paused; empty when clean. |
| `RepoCheckSource` (`Repo/`) | An `ICheckSource` over your repository's own source tree, for the same checks run against real committed assets rather than a stub. |

## `ViewDump`

```csharp
public static class ViewDump
{
    public const string DefaultVariable = "EX_ITEM_VIEWS";

    public static string? Write(TestWorld world, string directory, string view,
        CollectibleObject collectible, ItemViewSet views, string variable = DefaultVariable);

    public static string? Write(TestWorld world, string directory, string view,
        CompositeShape shape, IReadOnlyDictionary<string, AssetLocation> textures,
        ItemViewSet views, string variable = DefaultVariable);
}
```

Writes one `<domain>-<code>.views.json` (format `item-views/1`) that `exmod item-views` renders: the shape and
textures, the three transforms, the clips, the slot footprint in pixels at GUI scale 1, the grip point in
voxels, and every view gate's and rule's (G4, G9, G11, G14, G15, G16, G17 among them) value, limits and verdict. The gates measure `views`, not the collectible's
resolved transforms, so views from `ItemViews.Compute` are dumped for an item whose own fields are still the game
defaults. `world` comes from `TestWorld.LoadAsGame`. The collectible overload takes a collectible with a kind and
a drawn box and throws `ArgumentException` for any other; a target whose transform differs from the
collectible's resolved one is listed under `computed`. The shape overload writes a route stage, `view` being
`<domain>:<code>@<family>/<element>` and its file `<domain>-<code>@<family>-<element>.views.json`; it throws
`ArgumentException` for a shape that does not load.

Nothing is written, and `null` returned, unless the environment variable `variable` is set; its value is the
folder, and `directory` a subfolder of it (empty for none). Otherwise the path written is returned.

## `WindowRig`

```csharp
public sealed class WindowRig : IDisposable
{
    public WindowRig(float guiScale = 1f, int screenWidth = 1920, int screenHeight = 1080);
    public ICoreClientAPI Api { get; }
    public WindowFrame Render(GuiComposer composer, int margin = 0);
    public WindowFrame Render(GuiDialog dialog, int margin = 0);
    public void LoadLang(string domain, string path);
}

public sealed class WindowFrame : IDisposable
{
    public int Width { get; }
    public int Height { get; }
    public double OriginX { get; }
    public double OriginY { get; }
    public IReadOnlyList<WindowDraw> Draws { get; }
    public int InkIn(double x, double y, double width, double height);
    public void Save(string path);
}

public sealed record WindowDraw(string Kind, double X, double Y, double Width, double Height, string Label);

public static class WindowLayout
{
    public static IReadOnlyList<string> Check(GuiComposer composer);
}
```

Renders a dialog's `GuiComposer` to a PNG with no client and no GL. A dialog builds its composer on `Api`
(`Api.Gui.CreateCompo` makes a real composer parented to a window of `screenWidth` x `screenHeight`), and
`Render` composes it and draws one frame through the engine's own element code, so layout, Cairo drawing and
text measure are the game's. The game's fonts come from the provisioned install's `assets/game/fonts`, loaded
through fontconfig (`FONTCONFIG_FILE` is set before the first surface to a file listing that folder and the
system's Arial or Liberation Sans folders, with `sans-serif`, the standard font, aliased to Arial then Liberation
Sans, as the Windows client resolves it), and the game's Cairo binding is pointed at the system Cairo. Throws
`InvalidOperationException` when there is no provisioned install or it has no fonts folder, or on Linux when no
Arial or Liberation Sans folder exists, naming the folders looked in and what to install.

What is faked: `Gui.LoadCairoTexture` and `LoadOrUpdateCairoTexture` keep each surface's pixels under an id,
and the `Render.Render2DTexture*` calls paint that surface into the frame at the rectangle given. An item
stack is a plain square with its code's path, and its count where the draw call passes a stack-size flag (a
slot grid draws its own count as a texture). `PushScissor` and `PopScissor` clip the frame to the bounds given,
so a scrolled list or `BeginClip` area paints only inside its pane. Shaders, item meshes, sounds, input and the
cursor are not simulated, and `Api` has no world, player or assets. A texture the engine reads from assets (a dialog
background's soil pattern) is a flat tile, as the rig has no image decoder.

`Render(GuiDialog)` draws a frame of the dialog's `SingleComposer` through the dialog's own `OnRenderGUI`, so
the textures an override draws beyond the composer (shadows, labels drawn as textures) are in the frame;
`Render(GuiComposer)` draws the composer alone. `Lang.Get` echoes its key under the test language service, so
a window built from translated labels renders and measures its keys: `LoadLang(domain, path)` reads a mod's
flat `en.json` into `Lang` as `domain:key` entries until `Dispose`, which puts the previous "en" service and
current locale back. A key with no exact entry takes the longest wildcard entry (`block-x-*`) it starts with, as a
block's or item's name does in game.

`guiScale` sets the process-wide `RuntimeEnv.GUIScale` until `Dispose`, which puts the old value back, so tests
that use a rig share one collection. `Render` returns the dialog's rectangle plus `margin` pixels on each side
(0 for the dialog's own size), transparent where nothing was drawn; `Save` writes it over a dark backdrop, and
`InkIn` counts the pixels of a rectangle in frame coordinates that are not fully transparent.

`WindowLayout.Check` returns one line per finding, each starting with its rule and naming the element by key
(and its text): `height`, a text element whose wrapped text is taller than its inner box; `width`, a word as wide
as the box or wider (the engine breaks such a word inside itself); `overlap`, two elements with the same
parent bounds that share more than half a pixel in both axes, every kind but dialog backgrounds, title bars, insets, clip
markers and hover texts; `outside`, an element
whose rectangle leaves the dialog's. Each line carries the sizes in GUI-scaled pixels. Hover texts are skipped by the
first three rules, and buttons size themselves to their text and are not measured for fit.

## `BlockCodeEmitter`

```csharp
public static class BlockCodeEmitter
{
    public static string Emit(string modId, Assembly asm);   // the {Mod}Blocks.g.cs source text
    public static bool CheckOrWrite(string modId, Assembly asm, string filePath);
}
```

Emits a mod's `{Mod}Blocks` table from its code-first definitions, so a layout author can name a
block code with a chosen variant instead of hand-writing the string. There is no console entry
point - `CheckOrWrite` is what the mod's own `*BlocksCodeTests` fixture calls: read-only by
default, it fails and names `exmod codes <mod>` when the table has drifted; with
`EXLIB_WRITE_BLOCKCODES=1` set, which is what that command does, it writes the table instead.

## `StorageEmitter`

```csharp
public static class StorageEmitter
{
    public static string Emit(string domain, IEnumerable<JObject> items, string className,
        string namespaceName, Func<string, string>? shapeFile = null);
    public static (bool ok, string message) CheckOrWrite(string domain, IEnumerable<JObject> items,
        string className, string namespaceName, string repoRelativePath, Func<string, string>? shapeFile = null);
}
```

Emits a mod's `{Mod}Storage` table: a `Variants` dictionary keyed by qualified variant code whose rows are
`StorageMeasure` values (posed extents, fill at a quarter voxel, first texture) measured with `ShapeExtents.Measure`
from the shape each variant resolves to, `selectiveElements` applied. A variant with no `shape.base` has no row.
`CheckOrWrite` is read-only by default and names the first differing row when the table has drifted; with
`EXLIB_WRITE_STORAGE=1` set it writes the table. `shapeFile` resolves a shape base to its file, by default the game's
and the mods' asset folders.

## `ReleasedCodes` / `ReleasedVersions` / `ReleasedCodeDebt`

```csharp
public static class ReleasedCodes { /* forwards onto ReleasedHistory.AllShipped/.AllEntityClasses */ }
public static class ReleasedVersions
{
    public static IReadOnlyDictionary<string, string> HighestPublished { get; }
    public static int Compare(string a, string b);
}
public static class ReleasedCodeDebt { public static IEnumerable<string> KnownUnmigrated { get; } }

public sealed record ReleasedModHistory(
    IReadOnlyList<ReleasedCodes.Shipped> Shipped,
    IReadOnlyList<ReleasedCodes.ShippedEntityClass> EntityClasses,
    IReadOnlyDictionary<string, string> Versions,
    IReadOnlyList<string> Debt);
```

Unchanged call sites onto `ReleasedHistory`, which now holds the data: `ReleasedCodes` is every
block code that has ever shipped (the migration contract - a released code must resolve forever, or
carry a documented `IBlockCodeMigration`); `ReleasedVersions.HighestPublished` is the newest version
registered per modid, release rows included, and `ReleasedVersions.Compare` orders two versions
numerically, a `-suffix` pre-release before its release, and two suffixes by their dot-separated identifiers, the numeric ones as numbers; `ReleasedCodeDebt.KnownUnmigrated` is the recorded, dated exception list so the
coverage guard still fails on anything new.

A release check over a committed history reads `ReleasedCodes.Missing(released, current, covered,
withheld, harvested)`, which returns one line for each released code or save key the tree no longer
holds and nothing covers. A lost tree key is covered by a row of
[`ISavedKeyMoves`](Migrations-and-Healing) in `covered.Moves` whose new key is null or one the class
writes; a row is reported as stale when its owner still writes the old key, or when neither
`released` nor `harvested` (optional: class key to the tree keys found in saved worlds) holds it.

## Project configuration recap

`ExpandedLib.Testing.csproj`: `net10.0`, C# 14, nullable enabled. References `NSubstitute` 5.3.0, `xunit.extensibility.core`
2.9.2 (`StaticStateCollection` reads `[Collection]`/`[CollectionDefinition]`, so this is not a new
runtime dependency for any consumer - every one is already an xUnit project), `Newtonsoft.Json`
13.0.4 (it flows into every consumer's test bin over the test host's 13.0.1, which the game's patch
loader cannot run on) and the game DLLs (`VintagestoryAPI`, `VSSurvivalMod`, `VSEssentials`,
`VintagestoryLib`, `protobuf-net`, `0Harmony`, all `Private=false`), and project-references
`ExpandedLib` and `ExpandedLib.Industry`. A **consuming** test project additionally
needs `Microsoft.NET.Test.Sdk` 17.12.0, `xunit` 2.9.2, `xunit.runner.visualstudio` 2.8.2, plus a
reference to the mod under test.

## Related pages

- [Testing Harness](Testing-Harness) - setup, module initializer, worked examples.
- [Block Networks](Block-Networks) - the real types these doubles stand in for.

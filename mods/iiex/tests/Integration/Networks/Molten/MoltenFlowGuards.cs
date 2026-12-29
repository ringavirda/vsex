using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What a client is shown of running metal: each source of the alpha, worked by its own ticks, draws its stream
/// and its surface while metal runs through it and neither a second after the last of it.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class MoltenFlowGuards {
  private const string Iron = "game:ingot-iron";

  private const int FeedMs = 6000;

  private const int RunMs = 40000;

  /// <summary>One thing a client sees of <paramref name="Of"/>.</summary>
  /// <param name="Lit">Whether the twin draws it.</param>
  /// <param name="Held">Whether the source still holds metal of its own: it is drawn after the run, and may run dry a
  /// second before the last of it lands. Null for a sight that shows running metal only.</param>
  private sealed record Sight(
    string Name,
    BlockEntity Of,
    System.Func<BlockEntity, bool> Lit,
    System.Func<bool>? Held = null
  );

  /// <summary>A source stood ready to run.</summary>
  /// <param name="Feed">Puts in one second's metal; runs each second of the first <see cref="FeedMs"/>.</param>
  /// <param name="Moved">Units that have left the source, read after each slice.</param>
  /// <param name="Network">Whether the molten network ticks.</param>
  private sealed record Scene(
    TestWorld World,
    Action Feed,
    System.Func<int> Moved,
    Sight[] Sights,
    bool Network = true
  );

  #region Sights

  private static bool StreamLit(object stream) =>
    (
      (MoltenStreamRenderer)ReflectionHelpers.GetField(stream, "_renderer")!
    ).Visible;

  private static bool TroughLit(object stream) =>
    ((MoltenRenderer)ReflectionHelpers.GetField(stream, "_surface")!).FillRatio
    > 0f;

  /// <summary>The stream of the <c>TapPort</c> that <paramref name="owner"/> holds in <paramref name="port"/>.</summary>
  internal static object PortStream(object owner, string port) =>
    ReflectionHelpers.GetField(
      ReflectionHelpers.GetField(owner, port)!,
      "_stream"
    )!;

  private static Sight Stream(BlockEntity of, string field = "_stream") =>
    new(
      "stream",
      of,
      twin => StreamLit(ReflectionHelpers.GetField(twin, field)!)
    );

  private static Sight Cell(string name, BlockEntityMoltenCanal of) =>
    new(
      name,
      of,
      twin =>
        (
          (MoltenRenderer)ReflectionHelpers.GetField(twin, "_renderer")!
        ).FillRatio > 0f,
      () => of.CellAmount > 0
    );

  // The last field of each kept tuple is its renderer.
  private static IEnumerable<MoltenSurfaceRenderer> Feeds(
    BlockEntity station
  ) =>
    new[] { "_feedRenderers", "_cutRenderers" }
      .SelectMany(f =>
        (
          (System.Collections.IEnumerable)
            ReflectionHelpers.GetField(station, f)!
        ).Cast<System.Runtime.CompilerServices.ITuple>()
      )
      .Select(t => (MoltenSurfaceRenderer)t[t.Length - 1]!);

  private static Sight[] Hole(
    BlockEntity of,
    System.Func<BlockEntity, FurnaceTapHole> hole
  ) =>
    [
      new("stream", of, twin => StreamLit(PortStream(hole(twin), "_port"))),
      new("trough", of, twin => TroughLit(PortStream(hole(twin), "_port"))),
    ];

  #endregion

  #region Scenes

  // Counts what is taken from a receiver that is emptied as it fills.
  private static System.Func<int> Emptied(IMoltenCell receiver) {
    int taken = 0;
    return () => taken += receiver.DrainMetal(1000);
  }

  private static (
    TestWorld World,
    BlockEntityMoltenCanalStart Start,
    BlockEntityMoltenCanal Cell
  ) Run(BlockEntityMoltenCanal end, IEnumerable<ExBlockDef> defs) {
    TestWorld world = MoltenCanalRunTests.Stand();
    foreach (ExBlockDef def in defs)
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (variant.Code.Contains("-red-", StringComparison.Ordinal))
          world.DefineBlock(def, variant);
    const int z = 70;
    BlockPos at = MoltenCanalRunTests.At(z);
    Block block = world
      .World.Blocks.OfType<BlockMoltenCanal>()
      .First(b =>
        b.Code.Path.Contains("-red-")
        && b.Variant["type"] == "tap"
        && b.HasConnectorAt(world.Accessor, at, BlockFacing.SOUTH)
      );
    world.Place(at, block, end);
    MoltenCanalRunTests.PlaceLevel(world, z + 1);
    BlockEntityMoltenCanalStart start = MoltenCanalRunTests.PlaceStart(
      world,
      z + 2,
      at.Y
    );
    var cell = (BlockEntityMoltenCanal)
      world.GetBlockEntity(MoltenCanalRunTests.At(z + 1))!;
    foreach (BlockEntityMoltenCanal be in new[] { start, cell, end }) {
      world.Initialize(be);
      world.AddNode(be.Pos, "molten");
    }
    return (world, start, cell);
  }

  private static ItemStack Mold(TestWorld world) {
    Block block = TestBlocks.Configure(
      new BlockToolMold {
        Attributes = new JsonObject(new JObject { ["requiredUnits"] = 400 }),
      },
      "game:toolmold-anvil",
      9060,
      ("tooltype", "anvil")
    );
    world.Register(block);
    return new ItemStack(block);
  }

  private static Scene Tap() {
    var tap = new BlockEntityMoltenCanalTap();
    var (world, start, cell) = Run(
      tap,
      BlockMoltenCanalTap.Definitions("iiex")
    );
    tap.AddMold(Mold(world));
    return new(
      world,
      () => start.PushMetalRaw(15, Iron, 1600f, world.World),
      () => tap.MoldCurrentUnits,
      [Stream(tap), Cell("tap", tap), Cell("canal", cell), Cell("start", start)]
    );
  }

  private static Scene SlopeRunner() {
    TestWorld world = SlopeRunnerTests.Stand();
    BlockEntityMoltenCanalSlopeRunner runner = SlopeRunnerTests.PlaceRunner(
      world,
      out BlockEntityMoltenCanal level,
      out BlockEntityMoltenCanalStart start
    );
    return new(
      world,
      () => level.PushMetalRaw(60, Iron, 1600f, world.World),
      Emptied(start),
      [Stream(runner)]
    );
  }

  private static Scene Flask(CastingCellScenes rig, ExBlockDef def) {
    var json = (JObject)def.ToJson()["attributes"]!;
    var attributes = (JObject)rig.Cell.Block.Attributes!.Token;
    attributes[MoltenSpout.AttributeKey] =
      json[MoltenSpout.AttributeKey]
      ?? json[MoltenSpout.AttributeKey + "ByType"]!
        .Children<JProperty>()
        .First()
        .Value;
    BlockEntityMoltenCanalStart start = rig.JoinMoltenRun();
    BlockEntityMoltenCanal feed = rig.CanalAt(FeedSide.Left);
    rig.World.Initialize(feed);
    rig.World.Initialize(rig.Cell);
    Type type = rig.Cell.GetType();
    rig.Cell.Block.EntityClass = "test:flask";
    rig.World.RegisterBlockEntityFactory(
      "test:flask",
      () => {
        var twin = (BlockEntity)Activator.CreateInstance(type)!;
        twin.Behaviors.Add(new BEBehaviorMoltenCell(twin));
        return twin;
      }
    );
    BEBehaviorMoltenCell held = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!;
    Assert.True(held.MaxUnitCapacity > 0);
    return new(
      rig.World,
      () =>
        start.PushMetalRaw(60, CastingCellScenes.Metal, 1600f, rig.World.World),
      () => held.CellAmount,
      [
        Stream(rig.Cell),
        new(
          "feed",
          rig.Cell,
          twin => Feeds(twin).Any(f => f.FillRatio > 0f),
          () => held.CellAmount > 0
        ),
        Cell("canal", feed),
      ]
    );
  }

  private static Scene SmallFlask() {
    CastingCellScenes rig = CastingCellScenes.RammedFull();
    Assert.True(rig.Interact(rig.ShippedPatternStack("castingotmold")));
    return Flask(rig, BlockSandCastingSmallFlask.Definitions("iiex").First());
  }

  private static Scene FloorFlask() {
    CastingCellScenes rig = CastingCellScenes.RammedFullFloorFlask();
    Assert.True(
      rig.InteractFiller(rig.ShippedPatternStack("castflywheelspoke"))
    );
    return Flask(rig, BlockSandCastingFloorFlask.Definitions("iiex").First());
  }

  private static Scene PitFlask() {
    CastingCellScenes rig = CastingCellScenes.RammedFullPitFlask();
    Assert.True(rig.InteractFiller(rig.ShippedPatternStack("castshaft")));
    return Flask(rig, BlockSandCastingFloorFlask.Definitions("iiex").First());
  }

  private static Scene LongFlask() {
    CastingCellScenes rig = CastingCellScenes.RammedFullLongFlask();
    Assert.True(rig.Interact(rig.ShippedPatternStack("castrollingmillbed")));
    return Flask(rig, BlockSandCastingLongFlask.Definitions("iiex").First());
  }

  private static Scene SandBed() {
    SandBedControlTests.Rig rig = SandBedControlTests.Stand();
    rig.World.RegisterNetwork("molten", s => new MoltenNetwork(s));
    Assert.True(rig.Bed.OnControlInteract("basin", rig.Player.Player));
    Assert.True(rig.Bed.OnControlInteract("row1", rig.Player.Player));
    Block block = TestBlocks.Configure(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      "iiex:molten-canal-straight-ns",
      9142,
      ("type", "straight"),
      ("orientation", "ns")
    );
    var cell = new BlockEntityMoltenCanal();
    rig.World.Place(rig.Bed.Pos.SouthCopy(), block, cell);
    rig.World.Initialize(cell);
    int fed = 0;
    return new(
      rig.World,
      () =>
        fed += cell.PushMetalRaw(
          60,
          BlockEntitySandCastingBed.PigIronCode,
          1600f,
          rig.World.World
        ),
      () => fed - cell.CellAmount,
      [Cell("canal", cell)],
      Network: false
    );
  }

  private static Scene Puddling() {
    PuddlingTapTests.Rig rig = PuddlingTapTests.Stood();
    rig.Furnace.Block.Attributes = new JsonObject(
      BlockPuddlingHearth.Definitions("iiex").Single().ToJson()["attributes"]!
    );
    PuddlingTapTests.StandLadle(rig);
    PuddlingTapTests.WorkedOut(rig.Bed);
    int whole = rig.Bed.CinderUnits;
    Assert.True(whole > 0);
    rig.Furnace.SetPlugged(false);
    return new(
      rig.World,
      () => { },
      () => whole - rig.Bed.CinderUnits,
      [
        new("stream", rig.Furnace, twin => StreamLit(PortStream(twin, "_tap"))),
        new("trough", rig.Furnace, twin => TroughLit(PortStream(twin, "_tap"))),
      ],
      Network: false
    );
  }

  private static Scene Nozzle() {
    TestWorld world = LadleSupportTests.Stand();
    LadleSupportTests.PlaceStartBelow(world, BlockFacing.EAST);
    LadleSupportTests.Fill(world, 1600f, 200);
    LadleSupportTests.OpenStopper(world);
    BlockEntityLadle ladle = LadleSupportTests.Ladle(world);
    var start = (BlockEntityMoltenCanalStart)
      world.GetBlockEntity(LadleSupportTests.LadlePos.DownCopy())!;
    return new(
      world,
      () => { },
      Emptied(start),
      [
        Stream(ladle, "_nozzle"),
        new(
          "bath",
          ladle,
          twin =>
          {
            var bath = (LadleSurfaceRenderer)
              ReflectionHelpers.GetField(twin, "_surface")!;
            return bath.Level > 0f && bath.Stack != null;
          },
          () => ladle.Held > 0
        ),
      ],
      Network: false
    );
  }

  private static Scene Launder() {
    TestWorld world = LadleSupportTests.Stand();
    LadleSupportTests.Define(
      world,
      BlockMoltenCanal.Definitions("iiex").First()
    );
    LadleSupportTests.Attach(world, BlockFacing.WEST);
    BlockPos end = LadleSupportTests.Column(BlockFacing.WEST).WestCopy();
    BlockEntityMoltenCanal cell = LadleSupportTests.CanalCell(
      world,
      end,
      "straight"
    );
    BlockEntityMoltenCanal start = LadleSupportTests.CanalCell(
      world,
      end.WestCopy(),
      "start"
    );
    BlockEntityLadleSupport support = LadleSupportTests.Support(
      world,
      BlockFacing.WEST
    );
    return new(
      world,
      () => start.PushMetalRaw(60, Iron, 1600f, world.World),
      () => LadleSupportTests.Ladle(world).Units,
      [
        Stream(support),
        new(
          "launder",
          support,
          twin =>
            (
              (MoltenRenderer)ReflectionHelpers.GetField(twin, "_renderer")!
            ).FillRatio > 0f
        ),
        Cell("canal", cell),
      ]
    );
  }

  private static Scene BlastIron() {
    var rig = new ColdBlastFurnaceRig(charge: -1);
    rig.Core.Pool.AddLiquid(PoolMaterial.Iron, 550, 1600f);
    Assert.True(rig.OpenIronTap());
    return new(
      rig.World,
      () => { },
      Emptied(rig.IronCanal),
      Hole(rig.Core, t => ((BlockEntityBlastFurnaceCold)t).IronHole),
      Network: false
    );
  }

  private static Scene BlastSlag() {
    var rig = new ColdBlastFurnaceRig(charge: -1);
    FillToNotch(rig.Core);
    Assert.True(rig.OpenSlagTap());
    return new(
      rig.World,
      () => { },
      Emptied(rig.SlagCanal),
      Hole(rig.Core, t => ((BlockEntityBlastFurnaceCold)t).SlagHole),
      Network: false
    );
  }

  private static void FillToNotch(BlockEntityShaftFurnace furnace) {
    int cells = furnace.PoolCells.Count;
    while (
      furnace.Pool.LiquidSlagAbove(IiexValues.HearthSlagSpoutBand, cells) < 550
    )
      furnace.Pool.AddLiquid(PoolMaterial.Slag, 50, 1600f);
  }

  private static Scene CupolaIron() {
    CupolaRig rig = new CupolaRig(charge: -1).WithCastIronTapAndCanal();
    rig.Furnace.Pool.AddLiquid(PoolMaterial.Iron, 550, 1600f);
    return new(
      rig.World,
      () => { },
      Emptied(rig.CastIronCanal!),
      Hole(rig.Furnace, t => ((BlockEntityCupolaFurnace)t).IronHole),
      Network: false
    );
  }

  private static Scene CupolaSlag() {
    CupolaRig rig = new CupolaRig(charge: -1).WithCastIronTapAndCanal();
    rig.Furnace.Pool.AddLiquid(PoolMaterial.Slag, 550, 1600f);
    return new(
      rig.World,
      () => { },
      Emptied(rig.CastIronCanal!),
      Hole(rig.Furnace, t => ((BlockEntityCupolaFurnace)t).IronHole),
      Network: false
    );
  }

  private static readonly Dictionary<
    string,
    (System.Func<Scene> Stand, Type[] Sources)
  > Scenes = new() {
    ["canal tap"] = (
      Tap,
      [
        typeof(BlockEntityMoltenCanalTap),
        typeof(BlockEntityMoltenCanal),
        typeof(BlockEntityMoltenCanalStart),
      ]
    ),
    ["slope runner"] = (
      SlopeRunner,
      [typeof(BlockEntityMoltenCanalSlopeRunner)]
    ),
    ["small flask"] = (SmallFlask, [typeof(BlockEntitySandCastingCell)]),
    ["floor flask"] = (FloorFlask, [typeof(BlockEntitySandCastingFloorFlask)]),
    ["pit flask"] = (PitFlask, [typeof(BlockEntitySandCastingFloorFlask)]),
    ["long flask"] = (LongFlask, [typeof(BlockEntitySandCastingLongFlask)]),
    ["sand bed"] = (SandBed, []),
    ["puddling tap"] = (Puddling, [typeof(BlockEntityPuddlingFurnace)]),
    ["ladle nozzle"] = (Nozzle, [typeof(BlockEntityLadle)]),
    ["ladle launder"] = (Launder, [typeof(BlockEntityLadleSupport)]),
    ["blast iron tap"] = (BlastIron, [typeof(BlockEntityBlastFurnaceCold)]),
    ["blast slag tap"] = (BlastSlag, [typeof(BlockEntityBlastFurnaceCold)]),
    ["cupola iron tap"] = (CupolaIron, [typeof(BlockEntityCupolaFurnace)]),
    ["cupola slag tap"] = (CupolaSlag, [typeof(BlockEntityCupolaFurnace)]),
  };

  #endregion

  public static IEnumerable<object[]> Cases() =>
    Scenes.Keys.SelectMany(name =>
      new[] { 0, 300 }.Select(offset => new object[] { name, offset })
    );

  // Fails when a source draws no stream or no surface while metal runs through it, or still draws one a second after the
  // last of it.
  [Theory]
  [MemberData(nameof(Cases))]
  public void Running_metal_is_drawn_while_it_runs_and_not_after(
    string name,
    int offsetMs
  ) {
    Scene scene = Scenes[name].Stand();
    TestWorld world = scene.World;
    long now = 10000;
    world.World.ElapsedMilliseconds.Returns(_ => now);
    world
      .ClientApi.Render.UploadMesh(Arg.Any<MeshData>())
      .Returns(_ => Substitute.For<MeshRef>());
    BlockEntity[] sources = [.. scene.Sights.Select(s => s.Of).Distinct()];
    ClientTwin[] twins = ClientTwin.Stand(world, sources);
    var none = new HashSet<long>();
    void Network() {
      if (scene.Network)
        world.Networks.ListenerTick(
          world.Accessor,
          BlockNetworkModSystem.ListenerIntervalMs / 1000f
        );
    }

    var slices = new List<(int Ms, (bool Lit, bool Held)[] Seen)>();
    int moved = scene.Moved();
    int first = -1;
    int last = -1;
    for (int ms = 0; ms < RunMs; ms += TestWorld.SliceMs) {
      if (ms < FeedMs && ms % 1000 == offsetMs)
        scene.Feed();
      now += TestWorld.SliceMs;
      world.RunSlice(TestWorld.SliceMs, none, Network, null);
      foreach (ClientTwin twin in twins)
        twin.Sync();
      if (scene.Moved() is int units && units != moved) {
        moved = units;
        last = ms;
        if (first < 0)
          first = ms;
      }
      slices.Add(
        (
          ms,
          [
            .. scene.Sights.Select(s =>
              (
                s.Lit(twins[Array.IndexOf(sources, s.Of)].Twin),
                s.Held?.Invoke() == true
              )
            ),
          ]
        )
      );
    }

    Assert.True(last - first >= 3000, $"metal ran from {first} to {last} ms");
    Assert.True(last < RunMs - 5000, $"metal still ran at {last} ms");
    var faults = new List<string>();
    for (int i = 0; i < scene.Sights.Length; i++) {
      int[] dark =
      [
        .. slices
          .Where(s =>
            s.Ms >= first + 1000
            && s.Ms < last - (scene.Sights[i].Held == null ? 0 : 1000)
            && !s.Seen[i].Lit
          )
          .Select(s => s.Ms),
      ];
      int[] late =
      [
        .. slices
          .Where(s => s.Ms > last + 1000 && s.Seen[i] is (true, false))
          .Select(s => s.Ms),
      ];
      if (dark.Length > 0)
        faults.Add(
          $"{scene.Sights[i].Name} dark at {string.Join(" ", dark)} ms, metal ran {first} to {last}"
        );
      if (late.Length > 0)
        faults.Add(
          $"{scene.Sights[i].Name} still drawn {late[^1] - last} ms after the last metal"
        );
    }
    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  // Fails when a block entity that streams or holds a canal cell is added and no scene runs it.
  [Fact]
  public void Every_stream_source_and_canal_cell_has_a_scene() {
    const BindingFlags own =
      BindingFlags.Instance
      | BindingFlags.NonPublic
      | BindingFlags.DeclaredOnly;
    static bool Streams(Type? type) =>
      type != null
      && (
        type.GetFields(own)
          .Any(f =>
            f.FieldType == typeof(MoltenStream)
            || f.FieldType == typeof(FurnaceTapHole)
          ) || Streams(type.BaseType)
      );
    Type[] sources =
    [
      .. typeof(IiexConfig)
        .Assembly.GetTypes()
        .Where(t =>
          !t.IsAbstract
          && typeof(BlockEntity).IsAssignableFrom(t)
          && (Streams(t) || typeof(IMoltenCell).IsAssignableFrom(t))
        ),
    ];
    Assert.NotEmpty(sources);
    var run = Scenes.Values.SelectMany(s => s.Sources).ToHashSet();

    Assert.Equal([], sources.Where(s => !run.Contains(s)).Select(s => s.Name));
  }
}

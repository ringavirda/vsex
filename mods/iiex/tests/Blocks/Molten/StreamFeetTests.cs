using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where each pour's foot stands: on the metal of its receiver at the receiver's level, on the receiver's
/// floor while it holds none, never above the lip; and where each lip stands: outside the solids of its own block.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class StreamFeetTests {
  private const string Iron = "game:ingot-iron";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem(SlagItemDefinitions.MoltenCode, 1200f);
    return world;
  }

  [AttributeUsage(AttributeTargets.Method)]
  private sealed class FootSceneAttribute : Attribute;

  [ThreadStatic]
  private static HashSet<Type>? _read;

  private static float? Foot(IMoltenStreamSource source) {
    _read?.Add(source.GetType());
    return source.StreamFoot;
  }

  private static ItemStack Metal(TestWorld world) =>
    MoltenMetal.CreateStack(world.World, Iron, 1400f)!;

  private static BlockEntityMoltenCanalStart StartAt(
    TestWorld world,
    BlockPos pos
  ) {
    var start = new BlockEntityMoltenCanalStart {
      Block = TestBlocks.Configure(
        CanalShapes.Shaped(new BlockMoltenCanal()),
        "smex:moltencanalstart-ns",
        2,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Place(pos, start.Block, start);
    world.Attach(start);
    return start;
  }

  private static BlockEntityShankLadle LadleAt(TestWorld world, BlockPos pos) {
    var ladle = new BlockEntityShankLadle { Pos = pos.Copy() };
    ladle.Block = TestBlocks.Configure(
      new Block(),
      "iiex:molten-shankladle-riveted-dried-n",
      902,
      ("construction", "riveted"),
      ("daub", "dried"),
      ("side", "n")
    );
    world.Place(ladle.Pos, ladle.Block, ladle);
    world.Attach(ladle);
    return ladle;
  }

  private static float LevelOf(BlockEntityShankLadle ladle, int units) =>
    ShankLadleSurface.Level(units, ladle.MaxUnitAmount, "riveted");

  #region Receivers

  // Fails when the tap's foot stays on its declared landing: a full ladle's metal stands above it.
  [Fact]
  [FootScene]
  public void Tap_FootRisesWithTheParkedLadle() {
    var world = NewWorld();
    var tap = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 10, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanaltap-ns",
        3,
        ("type", "tap"),
        ("orientation", "ns")
      ),
    };
    world.Attach(tap);
    tap.IsLadle = true;

    float empty = Foot(tap)!.Value;
    Vessels.Fill(tap, "_ladle", null, 300);
    float half = Foot(tap)!.Value;
    Vessels.Fill(tap, "_ladle", null, tap.LadleMaxUnits);
    float full = Foot(tap)!.Value;

    Assert.Equal(
      ShankLadleSurface.Level(0, tap.LadleMaxUnits, "riveted"),
      empty
    );
    Assert.Equal(
      ShankLadleSurface.Level(300, tap.LadleMaxUnits, "riveted"),
      half
    );
    Assert.True(empty < half && half < full);
  }

  // Fails when the foot of a tap with nothing parked is left at the declared landing: the floor is cells below.
  [Fact]
  [FootScene]
  public void Tap_FootOfAnEmptyTapIsTheFloorItsStreamFallsTo() {
    var world = NewWorld();
    var tap = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 10, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanaltap-ns",
        3,
        ("type", "tap"),
        ("orientation", "ns")
      ),
    };
    world.Attach(tap);
    world.Place(
      new BlockPos(0, 7, 0),
      TestBlocks.Configure(new Block(), "game:stone", 77)
    );

    Assert.Equal(-32f, Foot(tap));
  }

  // Fails when the tap keeps its declared landing: the mold's metal rises over its fill start.
  [Fact]
  [FootScene]
  public void Tap_FootRisesWithTheMold() {
    var world = NewWorld();
    var tap = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 10, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-canal-tap-ns",
        3,
        ("type", "tap"),
        ("orientation", "ns")
      ),
    };
    world.Attach(tap);
    var mold = TestBlocks.Configure(new Block(), "game:toolmold-anvil", 60);
    mold.Attributes = new JsonObject(
      JToken.Parse("{ \"fillStart\": 2, \"fillHeight\": 6 }")
    );
    world.Register(mold);
    tap.AddMold(new ItemStack(mold));

    float empty = Foot(tap)!.Value;
    Vessels.Fill(tap, "_mold", null, tap.MoldMaxUnits);
    float full = Foot(tap)!.Value;

    Assert.Equal(MoltenFeet.Surface(2f, 6f, 0f), empty);
    Assert.Equal(MoltenFeet.Surface(2f, 6f, 1f), full);
    Assert.True(empty < full);
  }

  // Fails when the runner's foot is not the canal start's metal surface a cell below the drop.
  [Fact]
  [FootScene]
  public void SlopeRunner_FootFollowsTheStartBelow() {
    TestWorld world = SlopeRunnerTests.Stand();
    BlockEntityMoltenCanalSlopeRunner runner = SlopeRunnerTests.PlaceRunner(
      world,
      out _,
      out BlockEntityMoltenCanalStart start
    );

    float empty = Foot(runner)!.Value;
    start.PushMetal(start.MaxUnitCapacity, Metal(world), world.World);
    float full = Foot(runner)!.Value;

    Assert.Equal(start.MetalSurfaceVoxels - 16f, full);
    Assert.True(empty < full);
  }

  private static void CavityMetalRaisesTheFoot(CastingCellScenes rig) {
    Assert.Null(Foot(rig.Cell));
    int max = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.MaxUnitCapacity;

    rig.Pour(max / 3, 1300f);
    float part = Foot(rig.Cell)!.Value;
    rig.Pour(max - max / 3, 1300f);
    float full = Foot(rig.Cell)!.Value;

    var cavity = rig.Cell.Spec!.Cavity[0];
    Assert.True(cavity.Y1 < part && part < full);
    Assert.Equal(cavity.Y2, full, 1);
  }

  // Fails when the sand cell keeps the sand floor once metal stands in the cavity.
  [Fact]
  [FootScene]
  public void SandCell_FootRisesWithTheCavityMetal() {
    CastingCellScenes rig = CastingCellScenes.RammedFull();
    rig.Interact(rig.PatternStack("plate", capacity: 600));
    CavityMetalRaisesTheFoot(rig);
  }

  // Fails when the floor flask keeps the sand floor once metal stands in the cavity.
  [Fact]
  [FootScene]
  public void FloorFlask_FootRisesWithTheCavityMetal() {
    CastingCellScenes rig = CastingCellScenes.RammedFullFloorFlask();
    rig.InteractFiller(
      rig.PatternStack(
        "castchequerplates",
        size: "floorflask",
        capacity: 3 * StructuralCastItemDefinitions.ChequerPlateUnits,
        outputQuantity: 3,
        outputCode: "iiex:castplate-chequer"
      )
    );
    CavityMetalRaisesTheFoot(rig);
  }

  // Fails when the long flask keeps the sand floor once metal stands in the cavity.
  [Fact]
  [FootScene]
  public void LongFlask_FootRisesWithTheCavityMetal() {
    CastingCellScenes rig = CastingCellScenes.RammedFullLongFlask();
    for (int i = 0; i < 4; i++)
      rig.Interact(
        rig.PatternStack(
          "castbillets",
          size: "longflask",
          capacity: 1200,
          outputQuantity: 12,
          fill: "rows"
        )
      );
    CavityMetalRaisesTheFoot(rig);
  }

  private static (PuddlingTapTests.Rig Rig, BlockEntityShankLadle Ladle) Stood(
    string side = "north"
  ) {
    PuddlingTapTests.Rig rig = PuddlingTapTests.Stood(side);
    return (rig, LadleAt(rig.World, rig.Furnace.ReceiverPos));
  }

  // Fails when the cinder tap draws no stream: Pouring stays false through the run.
  [Fact]
  [FootScene]
  public void Cinder_TapShowsAStreamWhileItRuns() {
    (PuddlingTapTests.Rig rig, BlockEntityShankLadle ladle) = Stood();
    PuddlingTapTests.WorkedOut(rig.Bed);
    Assert.False(rig.Furnace.Pouring);
    rig.Furnace.SetPlugged(false);

    int run = rig.Furnace.RunTap(1f);

    Assert.True(run > 0);
    Assert.True(rig.Furnace.Pouring);
    Assert.Equal(LevelOf(ladle, ladle.CurrentUnitAmount), Foot(rig.Furnace));

    while (rig.Bed.CinderUnits > 0)
      rig.Furnace.RunTap(1f);
    rig.Furnace.RunTap(1f);
    Assert.False(rig.Furnace.Pouring);
  }

  // Fails when the cinder's foot is not the floor in front of the tap with no ladle there.
  [Fact]
  [FootScene]
  public void Cinder_FootWithNoLadleIsTheFloorInFront() {
    PuddlingTapTests.Rig rig = PuddlingTapTests.Stood();
    BlockPos floor = rig.Furnace.ReceiverPos.DownCopy();
    rig.World.Place(floor, TestBlocks.Configure(new Block(), "game:stone", 77));

    Assert.Equal(0f, Foot(rig.Furnace));
  }

  // Fails when a hearth hole keeps its declared landing: the start's metal stands over it.
  [Fact]
  public void HearthHole_FootFollowsTheStartUnderTheSpout() {
    var world = NewWorld();
    var host = new HoleHost {
      Pos = new BlockPos(0, 12, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:furnace-coldblasthearth-n",
        1,
        ("side", "north")
      ),
    };
    world.Place(host.Pos, host.Block, host);
    world.Attach(host);
    var hole = new IronIndustryExpanded.BlockStructures.Furnaces.FurnaceTapHole(
      host,
      () => BlockFacing.NORTH,
      () => null
    );
    BlockEntityMoltenCanalStart start = StartAt(world, hole.SpoutPos()!);
    float empty = hole.StreamFoot!.Value;
    start.PushMetal(start.MaxUnitCapacity, Metal(world), world.World);

    Assert.Equal(start.MetalSurfaceVoxels - 16f, hole.StreamFoot);
    Assert.True(empty < hole.StreamFoot);
  }

  private sealed class HoleHost : BlockEntity;

  #endregion

  #region Lips

  private static readonly Assembly Iiex = typeof(IiexConfig).Assembly;

  // Hearth blocks whose lips the tap redraw moves; their lips are judged after it.
  private static readonly string[] HearthTapRedraw =
  [
    "furnace/coldblasthearth",
    "furnace/cupolahearth",
  ];

  private sealed record Placement(float[] From, float[] Origin, float[] Rot);

  private sealed record Solid(List<Placement> Chain, float[] Size);

  private static float[] Point(JToken? point) =>
    point == null
      ? [0f, 0f, 0f]
      : [(float)point[0]!, (float)point[1]!, (float)point[2]!];

  // Children stand in their parent's frame, which is the parent's box origin carried by the parent's rotation.
  private static void Collect(
    JToken? elements,
    List<Placement> parents,
    List<Solid> into
  ) {
    foreach (JToken el in elements ?? new JArray()) {
      float[] from = Point(el["from"]);
      float[] to = Point(el["to"]);
      var chain = new List<Placement>(parents)
      {
        new(
          from,
          Point(el["rotationOrigin"]),
          [
            (float?)el["rotationX"] ?? 0f,
            (float?)el["rotationY"] ?? 0f,
            (float?)el["rotationZ"] ?? 0f,
          ]
        ),
      };
      float[] size = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
      if (size.All(s => s > 0f))
        into.Add(new Solid(chain, size));
      Collect(el["children"], chain, into);
    }
  }

  // The loader places an element as translate(origin) * rotX * rotY * rotZ * translate(from - origin).
  private static double[] Unplace(Placement step, double[] p) {
    double[] q =
    [
      p[0] - step.Origin[0],
      p[1] - step.Origin[1],
      p[2] - step.Origin[2],
    ];
    double rx = -step.Rot[0] * Math.PI / 180,
      ry = -step.Rot[1] * Math.PI / 180,
      rz = -step.Rot[2] * Math.PI / 180;
    (q[1], q[2]) = (
      q[1] * Math.Cos(rx) - q[2] * Math.Sin(rx),
      q[1] * Math.Sin(rx) + q[2] * Math.Cos(rx)
    );
    (q[0], q[2]) = (
      q[0] * Math.Cos(ry) + q[2] * Math.Sin(ry),
      -q[0] * Math.Sin(ry) + q[2] * Math.Cos(ry)
    );
    (q[0], q[1]) = (
      q[0] * Math.Cos(rz) - q[1] * Math.Sin(rz),
      q[0] * Math.Sin(rz) + q[1] * Math.Cos(rz)
    );
    return
    [
      q[0] - (step.From[0] - step.Origin[0]),
      q[1] - (step.From[1] - step.Origin[1]),
      q[2] - (step.From[2] - step.Origin[2]),
    ];
  }

  private static bool Inside(Solid solid, float x, float y, float z) {
    double[] p = [x, y, z];
    foreach (Placement step in solid.Chain)
      p = Unplace(step, p);
    const double eps = 1e-4;
    for (int i = 0; i < 3; i++)
      if (p[i] <= eps || p[i] >= solid.Size[i] - eps)
        return false;
    return true;
  }

  private static JToken? ShapeOf(JObject def) =>
    def["shape"]?["base"]
    ?? def["shapebytype"]
      ?.Children<JProperty>()
      .Select(p => p.Value)
      .OrderBy(v => Math.Abs((float?)v["rotateY"] ?? 0f))
      .FirstOrDefault()
      ?["base"];

  // Fails when a lip is moved into the block's own solids, or a source's block names no shape to check it on.
  [Fact]
  public void Lips_EveryDeclaredLipStandsOutsideItsOwnBlocksSolids() {
    var sources = ReflectionScan
      .GetCandidateTypes(Iiex)
      .Where(t =>
        typeof(IMoltenStreamSource).IsAssignableFrom(t) && !t.IsAbstract
      )
      .Select(t => EntityRegistry.KeyFor("iiex", t))
      .ToHashSet(StringComparer.Ordinal);
    var bad = new List<string>();
    int seen = 0;
    foreach (var def in DefinitionGoldens.Collect("iiex", Iiex)) {
      if (def.ToJson() is not JObject json)
        continue;
      string? entity = json["entityClass"]?.Value<string>();
      if (entity == null || !sources.Contains(entity))
        continue;
      string code = def.Location.ToString();
      if (HearthTapRedraw.Any(h => code.Contains(h, StringComparison.Ordinal)))
        continue;
      JToken? spoutNode =
        json["attributes"]?[MoltenSpout.AttributeKey]
        ?? json["attributes"]
          ?[MoltenSpout.AttributeKey + "ByType"]?.Children<JProperty>()
          .FirstOrDefault()
          ?.Value;
      if (spoutNode?["lip"] is not JArray lip)
        continue;
      seen++;
      if (ShapeOf(json) is not { } shapeRef) {
        bad.Add($"{code}: no shape to check the lip on");
        continue;
      }
      string file = ExpandedLib.Testing.MegablockFrames.ShapeFile(
        (string)shapeRef!
      );
      var solids = new List<Solid>();
      Collect(JObject.Parse(File.ReadAllText(file))["elements"], [], solids);
      float x = (float)lip[0],
        y = (float)lip[1],
        z = (float)lip[2];
      float w = (float?)spoutNode["width"] ?? 1.5f,
        d = (float?)spoutNode["depth"] ?? 1f;
      foreach (Solid solid in solids)
        if (
          Inside(solid, x, y, z)
          || Inside(solid, x - w / 2f + 0.01f, y - 0.01f, z)
          || Inside(solid, x + w / 2f - 0.01f, y - 0.01f, z)
          || Inside(solid, x, y - 0.01f, z - d / 2f + 0.01f)
          || Inside(solid, x, y - 0.01f, z + d / 2f - 0.01f)
        )
          bad.Add($"{code}: lip ({x}, {y}, {z}) is inside a solid of {file}");
    }
    Assert.True(seen >= 6, $"only {seen} lips found");
    Assert.True(bad.Count == 0, string.Join("\n  ", bad));
  }

  private static JToken? Find(JToken? elements, string[] path) {
    foreach (JToken el in elements ?? new JArray())
      if ((string?)el["name"] == path[0])
        return path.Length == 1 ? el : Find(el["children"], path[1..]);
    return null;
  }

  // Fails when a cold blast spout's opening stands wider than the drawn lip or trough floor it leaves, or the lip stands
  // more than a quarter voxel wider than the opening (mutant: the slag lip drawn 4 wide, the slag spout 3 wide).
  [Theory]
  [InlineData(false, "Stage7/IronTrough/Floor")]
  [InlineData(true, "Stage5/SlagDamPlate/Lip")]
  public void Lips_ColdBlastSpoutsHugTheirDrawnLips(bool slag, string element) {
    MoltenSpout spout = slag
      ? BlockEntityBlastFurnaceCold.SlagSpout
      : BlockEntityBlastFurnaceCold.IronSpout;
    JToken lip = Find(
      JObject.Parse(
        File.ReadAllText(
          ExpandedLib.Testing.MegablockFrames.ShapeFile(
            "iiex:furnace/coldblasthearth"
          )
        )
      )["elements"],
      element.Split('/')
    )!;
    float from = (float)lip["from"]![0]!,
      to = (float)lip["to"]![0]!;

    Assert.True(from <= spout.Lip.X - spout.Width / 2f);
    Assert.True(to >= spout.Lip.X + spout.Width / 2f);
    Assert.True(
      to - from <= spout.Width + 0.5f,
      $"{element} is {to - from} wide"
    );
  }

  #endregion

  #region Guard

  // Fails when a stream source type is added that no foot scene reads the foot of.
  [Fact]
  public void Guard_EverySourceTypeHasAFootScene() {
    var sources = ReflectionScan
      .GetCandidateTypes(Iiex)
      .Where(t =>
        typeof(IMoltenStreamSource).IsAssignableFrom(t) && !t.IsAbstract
      )
      .ToArray();
    var scenes = typeof(StreamFeetTests)
      .GetMethods(BindingFlags.Public | BindingFlags.Instance)
      .Where(m => m.GetCustomAttribute<FootSceneAttribute>() != null)
      .ToArray();
    Assert.NotEmpty(scenes);

    _read = [];
    try {
      var host = new StreamFeetTests();
      foreach (MethodInfo scene in scenes)
        scene.Invoke(host, null);
      var missing = sources
        .Where(s => !_read.Any(r => s.IsAssignableFrom(r)))
        .Select(s => s.Name)
        .Order()
        .ToArray();
      Assert.True(
        missing.Length == 0,
        "no foot scene reads: " + string.Join(", ", missing)
      );
    } finally {
      _read = null;
    }
  }

  // Fails when a tap's lip moves off its spout's end or its landing off the receiver's lowest metal: the canal tap's
  // (8, 14.5, 8.5) is 0.5 over the floor, the cinder tap's (8, 17.25, 20.5) the same over the lining, landing at 0.9.
  [Theory]
  [InlineData(
    "iiex/blocktypes/molten/canal/brick/tap.json",
    8f,
    14.5f,
    8.5f,
    2f
  )]
  [InlineData(
    "iiex/blocktypes/furnace/puddlinghearth.json",
    8f,
    17.25f,
    20.5f,
    0.9f
  )]
  public void Lips_DrawnTapsDeclareTheirSpoutEnds(
    string path,
    float x,
    float y,
    float z,
    float landing
  ) {
    IExDef def = DefinitionGoldens
      .Collect("iiex", Iiex)
      .Single(d => DefinitionGoldens.RelativePath(d) == path);
    JToken spout = def.ToJson()["attributes"]![MoltenSpout.AttributeKey]!;
    JToken lip = spout["lip"]!;
    Assert.Equal(
      [x, y, z, landing],
      [(float)lip[0]!, (float)lip[1]!, (float)lip[2]!, (float)spout["landing"]!]
    );
  }

  #endregion
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Casting;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// What the molten surfaces draw: a canal cell's footprint as one surface at any fill, the start's
/// level against a canal's, the flasks' feed surface while a pour runs, and the metal's heat on the
/// held ladle's own stack.
/// </summary>
public class MoltenSurfaceDrawTests {
  private const string Iron = "game:ingot-iron";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    return world;
  }

  private static (ICoreClientAPI Capi, List<MeshData> Meshes) Client() {
    var capi = Substitute.For<ICoreClientAPI>();
    var meshes = new List<MeshData>();
    capi.Render.When(r => r.UploadMesh(Arg.Any<MeshData>()))
      .Do(call => meshes.Add(call.Arg<MeshData>()));
    return (capi, meshes);
  }

  private static Cuboidf[] FootprintOf(string shape) =>
    [
      .. MoltenSurfaces
        .Of(
          new AssetLocation($"iiex:molten/canal/{shape}"),
          MoltenSurfaces.Metal
        )
        .Boxes,
    ];

  private static (float MinX, float MaxX, float MinZ, float MaxZ) Extent(
    MeshData mesh
  ) {
    var xs = Enumerable
      .Range(0, mesh.VerticesCount)
      .Select(i => mesh.xyz[3 * i]);
    var zs = Enumerable
      .Range(0, mesh.VerticesCount)
      .Select(i => mesh.xyz[3 * i + 2]);
    return (xs.Min(), xs.Max(), zs.Min(), zs.Max());
  }

  #region Canal footprint

  // Fails when the canal's surface renderer is not combined: the second arm of the start is the only
  // mesh uploaded and the basin is never drawn once the fill passes half.
  [Fact]
  public void The_start_draws_its_basin_and_outlet_as_one_surface() {
    var (capi, meshes) = Client();
    Cuboidf[] boxes = FootprintOf("start");

    BlockEntityMoltenCanal
      .BuildSurface(capi, new BlockPos(0, 0, 0), boxes, 0f, 14f / 16f, 1f)
      .Upload();

    MeshData mesh = Assert.Single(meshes);
    Assert.Equal(8, mesh.VerticesCount);
    var (minX, maxX, minZ, maxZ) = Extent(mesh);
    Assert.Equal(5f / 16f, minX, 0.001f);
    Assert.Equal(11f / 16f, maxX, 0.001f);
    Assert.Equal(5f / 16f, minZ, 0.001f);
    Assert.Equal(1f, maxZ, 0.001f);
  }

  // Fails under the same combine removal: a T draws only its branch past half fill, never its main runner.
  [Fact]
  public void A_tjunction_draws_its_main_runner_and_branch_as_one_surface() {
    var (capi, meshes) = Client();
    Cuboidf[] boxes = FootprintOf("tjunction");

    BlockEntityMoltenCanal
      .BuildSurface(capi, new BlockPos(0, 0, 0), boxes, 0f, 14f / 16f, 1f)
      .Upload();

    MeshData mesh = Assert.Single(meshes);
    Assert.Equal(8, mesh.VerticesCount);
    var (minX, maxX, _, _) = Extent(mesh);
    Assert.Equal(0f, minX, 0.001f);
    Assert.Equal(1f, maxX, 0.001f);
  }

  #endregion

  #region Inclined sheet

  private static (ICoreClientAPI Capi, MoltenSurfaceRenderer Sheet) Inclined(
    float turn,
    float endFill
  ) {
    var capi = HeatShaderDrawTests.Client().Api;
    capi.World.Player.Entity.CameraPos = new Vec3d(1, 1, 1);
    var sheet = new MoltenSurfaceRenderer(
      new BlockPos(2, 3, 4),
      capi,
      [new Cuboidf(7, 0, 0, 9, 16, 16)],
      turn,
      0.5f,
      1f,
      combine: true
    );
    sheet.Incline(new SurfaceSlope(0.666667f, -0.666667f));
    sheet.FillRatio = 1f;
    sheet.StartFill = 1f;
    sheet.EndFill = endFill;
    var iron = new Item {
      Code = new AssetLocation(Iron),
      Textures = new Dictionary<string, CompositeTexture> {
        ["all"] = new CompositeTexture(
          new AssetLocation("game:block/metal/ingot/iron")
        ) {
          Baked = new BakedCompositeTexture { TextureSubId = 3 },
        },
      },
    };
    sheet.MetalStack = new ItemStack(iron);
    return (capi, sheet);
  }

  // World height in blocks of a sheet at BlockPos y 3 standing `voxels` over the cell's floor.
  private static float At(float voxels) => 3f + voxels / 16f;

  // Fails when the frame draws the sheet level or pitched off the plane its faces are cut by (mutant: _shear[9] 0).
  [Fact]
  public void The_inclined_sheet_is_drawn_along_its_pitch() {
    var (capi, sheet) = Inclined(GameMath.PIHALF, 0.5f);

    sheet.OnRenderFrame(0.016f, EnumRenderStage.Opaque);

    var m = (float[])
      capi
        .Render.StandardShader.ReceivedCalls()
        .First(c => c.GetMethodInfo().Name == "set_ModelMatrix")
        .GetArguments()[0]!;
    foreach (
      (float z, float voxels) in new[]
      {
        (0f, 8f + 0.99f + 0.666667f),
        (1f, 8f + 0.495f - 0.666667f),
      }
    ) {
      float x = m[0] * 0.5f + m[8] * z + m[12] + 1f;
      float y = m[1] * 0.5f + m[9] * z + m[13] + 1f;
      float wz = m[2] * 0.5f + m[10] * z + m[14] + 1f;
      Assert.Equal(At(voxels), y, 0.0001f);
      Assert.Equal(sheet.LevelAt(x, wz), y, 0.0001f);
    }
  }

  // Fails when an end's face stands on the other end, across the channel or short of the sheet's edge (mutant:
  // CloseEnd's face taken along x at every turn).
  [Theory]
  [InlineData(0, 2.4375f, 4f, 2.5625f, 4f, 2.4375f, 5f, 2.5625f, 5f)]
  [InlineData(1, 2f, 4.4375f, 2f, 4.5625f, 3f, 4.4375f, 3f, 4.5625f)]
  [InlineData(2, 2.4375f, 5f, 2.5625f, 5f, 2.4375f, 4f, 2.5625f, 4f)]
  [InlineData(3, 3f, 4.4375f, 3f, 4.5625f, 2f, 4.4375f, 2f, 4.5625f)]
  public void An_inclined_sheets_closed_ends_stand_at_every_turn(
    int quarters,
    float sx1,
    float sz1,
    float sx2,
    float sz2,
    float ex1,
    float ez1,
    float ex2,
    float ez2
  ) {
    var (_, sheet) = Inclined(quarters * GameMath.PIHALF, 0.5f);
    sheet.StartFace = true;
    sheet.EndFace = true;
    var faces = new List<MoltenStep>();

    sheet.CollectSteps(faces);

    float[][] expected =
    [
      [sx1, sz1, sx2, sz2, At(8.666667f), At(9.656667f)],
      [ex1, ez1, ex2, ez2, At(7.333333f), At(7.828333f)],
    ];
    Assert.Equal(2, faces.Count);
    for (int i = 0; i < 2; i++) {
      MoltenStep f = faces[i];
      float[] got = [f.X1, f.Z1, f.X2, f.Z2, f.Low, f.High];
      for (int n = 0; n < got.Length; n++)
        Assert.Equal(expected[i][n], got[n], 0.0001f);
    }
  }

  // Fails when an end at no fill still draws a face of no height.
  [Fact]
  public void An_inclined_sheets_empty_end_draws_no_face() {
    var (_, sheet) = Inclined(0f, 0f);
    sheet.EndFace = true;
    var faces = new List<MoltenStep>();

    sheet.CollectSteps(faces);

    Assert.Empty(faces);
  }

  // Fails when a plated inlet still joins the first step to the level canal, leaving its end open (mutant:
  // InletFill without the plate test).
  [Theory]
  [InlineData(false, 0)]
  [InlineData(true, 1)]
  public void A_plated_inlet_closes_the_slope_runners_first_step(
    bool plated,
    int closing
  ) {
    TestWorld world = SlopeRunnerTests.Stand();
    BlockEntityMoltenCanalSlopeRunner runner = SlopeRunnerTests.PlaceRunner(
      world,
      out BlockEntityMoltenCanal level,
      out _
    );
    var block = (BlockMoltenCanalSlopeRunner)runner.Block;
    level.PushMetalRaw(30, Iron, 1500f, world.World);
    world
      .GetBlockEntity(block.CellPositions(runner.Pos)[0])!
      .GetBehavior<BEBehaviorMoltenCell>()!
      .PushMetalRaw(30, Iron, 1500f, world.World);
    level.SetPlate(block.InletFace.Opposite, plated);
    var capi = Substitute.For<ICoreClientAPI>();

    ReflectionHelpers.Invoke(runner, "BuildSurfaces", capi, 0f);

    var first = (MoltenSurfaceRenderer)
      capi
        .Event.ReceivedCalls()
        .First(c => c.GetMethodInfo().Name == "RegisterRenderer")
        .GetArguments()[0]!;
    var faces = new List<MoltenStep>();
    first.CollectSteps(faces);
    Assert.Equal(closing, faces.Count);
    Assert.All(
      faces,
      f => Assert.Equal((runner.Pos.Z, runner.Pos.Z), ((int)f.Z1, (int)f.Z2))
    );
  }

  #endregion

  #region Start level

  private static BlockEntityMoltenCanal Cell(TestWorld world, bool start) {
    BlockEntityMoltenCanal be = start
      ? new BlockEntityMoltenCanalStart()
      : new BlockEntityMoltenCanal();
    be.Pos = new BlockPos(0, 0, 0);
    be.Block = TestBlocks.Configure(
      new Block(),
      start ? "iiex:molten-canal-start-n" : "iiex:molten-canal-straight-ns",
      start ? 2 : 1,
      ("type", start ? "start" : "straight"),
      ("orientation", start ? "s" : "ns")
    );
    world.Attach(be);
    be.PushMetal(
      37,
      MoltenMetal.CreateStack(world.World, Iron, 1400f)!,
      world.World
    );
    return be;
  }

  // Fails when the start measures its surface against its own double capacity: it stands lower than a
  // canal cell holding the same units, a step at the joint.
  [Fact]
  public void A_start_stands_as_high_as_a_canal_cell_holding_the_same_units() {
    var world = NewWorld();
    var start = Cell(world, start: true);
    var canal = Cell(world, start: false);

    Assert.Equal(
      37f / IiexValues.CanalDefaultUnitCapacity,
      canal.DisplayRatio,
      0.0001f
    );
    Assert.Equal(canal.DisplayRatio, start.DisplayRatio, 0.0001f);
  }

  // Fails when the ratio is not clamped: a start holding more than a canal cell's capacity draws above the banks.
  [Fact]
  public void A_start_holding_more_than_a_canal_cell_draws_at_full_level() {
    var world = NewWorld();
    var start = Cell(world, start: true);
    start.PushMetalRaw(150, Iron, 1400f, world.World);

    Assert.Equal(1f, start.DisplayRatio, 0.0001f);
  }

  #endregion

  #region Flask feed

  private static readonly Cuboidf[] Cuts =
  [
    new Cuboidf(7f, 12f, 12f, 9f, 14f, 14f),
    new Cuboidf(7f, 12f, 4f, 9f, 14f, 12f),
    new Cuboidf(9f, 12f, 4f, 14f, 14f, 6f),
  ];

  // Fails when the feed is hidden while metal passes through it, as before this draw existed.
  [Fact]
  public void The_feed_draws_its_metal_while_a_pour_runs_and_hides_after() {
    var world = NewWorld();
    var (capi, _) = Client();
    var feed = BlockEntitySandCastingCell.BuildFeedRenderer(
      capi,
      new BlockPos(0, 0, 0),
      0f,
      Cuts
    );
    ItemStack iron = MoltenMetal.CreateStack(world.World, Iron, 1400f)!;

    BlockEntitySandCastingCell.ShowFeed(feed, true, iron, 1400f);
    Assert.Equal(1f, feed.FillRatio);
    Assert.Same(iron, feed.MetalStack);
    Assert.Equal(1400f, feed.Temperature);

    BlockEntitySandCastingCell.ShowFeed(feed, false, iron, 1400f);
    Assert.Equal(0f, feed.FillRatio);
    Assert.Null(feed.MetalStack);
  }

  // Fails when the feed's boxes are drawn one at a time: they must be a single surface.
  [Fact]
  public void The_feeds_boxes_are_one_surface() {
    var (capi, meshes) = Client();

    BlockEntitySandCastingCell
      .BuildFeedRenderer(capi, new BlockPos(0, 0, 0), 0f, Cuts)
      .Upload();

    Assert.Equal(12, Assert.Single(meshes).VerticesCount);
  }

  // Fails when the feed shows whole from the first unit of a pour (all surfaces at once) or stays hidden while it runs.
  [Fact]
  public void The_feed_runs_with_the_first_pieces_units_while_a_pour_runs() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    Assert.True(
      rig.Interact(
        rig.PatternStack("rollerblanks", size: "pitflask", capacity: 200)
      )
    );
    rig.FeedOneTick(40, 1400f);
    int amount = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!.CellAmount;

    float running = (float)ReflectionHelpers.GetProperty(rig.Cell, "FeedFill")!;

    Assert.InRange(amount, 1, 199);
    Assert.Equal(amount / 200f, running, 0.001f);

    rig.FeedOneTick(0, 1400f);
    rig.FeedOneTick(0, 1400f);
    Assert.Equal(
      0f,
      (float)ReflectionHelpers.GetProperty(rig.Cell, "FeedFill")!
    );
  }

  // Fails when the impression's pieces are drawn one box at a time: the first piece's metal drops out of the
  // surface once the fill rises past it.
  [Fact]
  public void The_impressions_pressed_pieces_are_one_surface() {
    var (capi, meshes) = Client();
    Cuboidf[] pieces =
    [
      new Cuboidf(1f, 1f, 1f, 5f, 4f, 5f),
      new Cuboidf(7f, 1f, 1f, 11f, 4f, 5f),
    ];

    BlockEntitySandCastingCell
      .BuildImpressionRenderer(
        capi,
        new BlockPos(0, 0, 0),
        0f,
        pieces,
        1f / 16f,
        3f
      )
      .Upload();

    Assert.Equal(8, Assert.Single(meshes).VerticesCount);
  }

  // Fails when the head is not counted as metal in the feed, is counted for a pour that has not filled the
  // pieces yet, or is counted where the pattern declares no head.
  [Theory]
  [InlineData(20, 2, 10, false)]
  [InlineData(45, 2, 10, true)]
  [InlineData(45, 2, 0, false)]
  [InlineData(40, 2, 10, false)]
  public void The_head_stands_in_the_feed_once_the_pieces_are_full(
    int amount,
    int pressed,
    int share,
    bool stands
  ) {
    var spec = new MoldSpec(
      1,
      "floorflask",
      "iiex:casting/floorflask-filling-x",
      2,
      40,
      [],
      default,
      new JsonItemStack { Code = null! },
      0f,
      Share: share
    );

    Assert.Equal(stands, SandStationLogic.HeadStands(spec, pressed, amount));
    Assert.False(SandStationLogic.HeadStands(null, pressed, amount));
  }

  #endregion

  #region Client-initialised cells

  private static List<MoltenSurfaceRenderer> Registered(TestWorld world) =>
    world
      .ClientApi.Event.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "RegisterRenderer")
      .Select(c => c.GetArguments()[0])
      .OfType<MoltenSurfaceRenderer>()
      .ToList();

  // The surfaces of a flask's cup and pieces: the run the stream lays along the groove is a MoltenRenderer.
  private static List<MoltenSurfaceRenderer> Feeds(TestWorld world) =>
    [.. Registered(world).Where(r => r.GetType() != typeof(MoltenRenderer))];

  private static int Uploads(TestWorld world) =>
    world
      .ClientApi.Render.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name == "UploadMesh");

  private static Block CanalBlock(
    Block instance,
    IEnumerable<ExpandedLib.Definitions.ExBlockDef> defs,
    string code,
    int id,
    string type,
    string orientation,
    string? only = null
  ) {
    JToken attributes = defs.First(d =>
        only == null || d.ToJson()["variantgroups"]!.ToString().Contains(only)
      )
      .ToJson()["attributes"]!;
    Block block = TestBlocks.Configure(
      instance,
      code,
      id,
      ("type", type),
      ("orientation", orientation)
    );
    block.Attributes = new JsonObject(attributes);
    return block;
  }

  // The renderer of the canal part of a cell the client stood up holding `units`, as the client draws it.
  private static MoltenSurfaceRenderer StandCanal(
    TestWorld world,
    BlockEntityMoltenCanal be,
    Block block,
    int units,
    Action<BlockEntityMoltenCanal>? configure = null
  ) {
    be.Pos = new BlockPos(0, 0, 0);
    world.Place(be.Pos, block, be);
    world.Attach(be);
    be.PushMetal(
      units,
      MoltenMetal.CreateStack(world.World, Iron, 1400f)!,
      world.World
    );
    configure?.Invoke(be);
    ClientTwin.Stand(world, be);
    return Registered(world).First();
  }

  // Fails when the start's client draw measures against its double capacity, or its renderer is built without
  // the clamp: 37 u stands at 37 of a canal cell's 50, not at half of that.
  [Fact]
  public void A_client_start_draws_at_the_height_a_canal_cell_gives_its_units() {
    var world = NewWorld();
    Block block = CanalBlock(
      CanalShapes.Shaped(new BlockMoltenCanalStart()),
      BlockMoltenCanalStart.Definitions("iiex"),
      "iiex:molten-canal-start-n",
      2,
      "start",
      "s"
    );

    MoltenSurfaceRenderer surface = StandCanal(
      world,
      new BlockEntityMoltenCanalStart(),
      block,
      37
    );

    Assert.Equal(
      37f / IiexValues.CanalDefaultUnitCapacity,
      surface.FillRatio,
      0.0001f
    );
    Assert.NotNull(surface.MetalStack);
  }

  // Fails when a tap measures its canal part against its own half capacity: 25 u fills it to the banks at
  // half the height of a canal cell holding the same.
  [Fact]
  public void A_client_tap_draws_its_canal_metal_against_a_canal_cells_capacity() {
    var world = NewWorld();
    Block block = CanalBlock(
      CanalShapes.Shaped(new BlockMoltenCanalTap()),
      BlockMoltenCanalTap.Definitions("iiex"),
      "iiex:moltencanaltap-ns",
      3,
      "tap",
      "ns"
    );

    MoltenSurfaceRenderer surface = StandCanal(
      world,
      new BlockEntityMoltenCanalTap(),
      block,
      25
    );

    Assert.Equal(
      25f / IiexValues.CanalDefaultUnitCapacity,
      surface.FillRatio,
      0.0001f
    );
  }

  // Fails when a client cell builds its surface renderer one box at a time: a T uploads its main run and its
  // branch as two meshes and draws only one of them at a fill.
  [Fact]
  public void A_client_tjunction_uploads_one_surface_for_all_its_arms() {
    var world = NewWorld();
    Block block = CanalBlock(
      CanalShapes.Shaped(new BlockMoltenCanal()),
      BlockMoltenCanal.Definitions("iiex"),
      "iiex:molten-canal-tjunction-nsw",
      5,
      "tjunction",
      "nsw",
      only: "tjunction"
    );

    StandCanal(world, new BlockEntityMoltenCanal(), block, 40).Upload();

    Assert.Equal(1, Uploads(world));
  }

  // The floor flask the client stood up, its stream set pouring or still on the server, and full to the head when poured: a filling with a tap whose metal lists no cuts.
  private static (CastingCellScenes Rig, ClientTwin Twin) StandFlask(
    bool pouring,
    bool poured = false
  ) {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    rig.World.RegisterItem(Iron, 1500f);
    if (poured) {
      JObject mold = CastingJobSpecs.Mold("caststanchions");
      foreach (JObject station in mold["stations"]!.Cast<JObject>())
        station["share"] = 10;
      CastingTestJobs.PressOnce("iiex:pattern-scene-stanchions-share", mold);
      ItemStack pattern = rig.ShippedPatternStack(
        "caststanchions",
        "iiex:pattern-scene-stanchions-share"
      );
      rig.Interact(pattern);
      Assert.True(rig.Cell.HasImpression);
      FlaskTapTests.ServeDrawn(rig, "floorflask-filling-caststanchions");
    }
    var stream = ReflectionHelpers.GetField(rig.Cell, "_stream")!;
    ReflectionHelpers.Invoke(stream, "Update", pouring, Iron, 1400f);
    if (poured) {
      var cell = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!;
      cell.PushMetal(
        cell.MaxUnitCapacity,
        MoltenMetal.CreateStack(rig.World.World, Iron, 1400f)!,
        rig.World.World
      );
    }
    rig.Cell.Block.EntityClass = "testfloorflask";
    rig.World.RegisterBlockEntityFactory(
      "testfloorflask",
      () => {
        var twin = new BlockEntitySandCastingFloorFlask();
        var molten = new BEBehaviorMoltenCell(twin);
        twin.Behaviors.Add(molten);
        molten.ConfigureFromFiller(
          null,
          null,
          new JsonObject(JToken.Parse("{}"))
        );
        return twin;
      }
    );
    return (rig, ClientTwin.Stand(rig.World, rig.Cell)[0]);
  }

  // Fails when the client's feed update passes the pour as stopped: no surface shows in the cup while metal runs.
  [Fact]
  public void A_client_flask_draws_its_feed_while_the_pour_runs() {
    var (rig, _) = StandFlask(pouring: true);

    MoltenSurfaceRenderer feed = Assert.Single(Feeds(rig.World));

    Assert.Equal(1f, feed.FillRatio);
    Assert.NotNull(feed.MetalStack);
  }

  // Fails when the flask's stream lays no run along the groove while the pour runs, or leaves it drawn once the
  // pour stops (mutant: the run's fill ratio 1 whatever the pour does; no run registered).
  [Theory]
  [InlineData(true, 1f)]
  [InlineData(false, 0f)]
  public void A_client_flask_draws_the_run_to_its_tap_while_the_pour_runs(
    bool pouring,
    float fill
  ) {
    var (rig, _) = StandFlask(pouring);

    MoltenSurfaceRenderer run = Assert.Single(
      Registered(rig.World),
      r => r.GetType() == typeof(MoltenRenderer)
    );

    Assert.Equal(fill, run.FillRatio);
  }

  // Fails when the head standing in the tap keeps the feed drawn once the pour stops and the pieces are full.
  [Fact]
  public void A_client_flask_hides_the_pours_head_once_the_pour_stops_and_the_pieces_are_full() {
    var (rig, _) = StandFlask(pouring: false, poured: true);

    var feed = Feeds(rig.World).Skip(1).ToList();

    Assert.NotEmpty(feed);
    Assert.All(feed, f => Assert.Equal(0f, f.FillRatio));
  }

  // Fails when the feed is drawn with no pour and no head: an idle flask shows a surface in its cup.
  [Fact]
  public void A_client_flask_draws_no_feed_with_no_pour_and_no_head() {
    var (rig, _) = StandFlask(pouring: false);

    Assert.Equal(0f, Assert.Single(Feeds(rig.World)).FillRatio);
  }

  #endregion

  #region Held ladle heat

  private static (TestWorld World, BlockShankLadle Block) LadleWorld() {
    var world = NewWorld();
    world.ClientTesselates = true;
    world
      .ClientApi.BlockTextureAtlas.GetOrInsertTexture(
        Arg.Any<CompositeTexture>(),
        out Arg.Any<int>(),
        out Arg.Any<TextureAtlasPosition>(),
        Arg.Any<float>()
      )
      .Returns(call => {
        call[2] = new TextureAtlasPosition {
          x1 = 0.25f,
          y1 = 0.25f,
          x2 = 0.5f,
          y2 = 0.5f,
        };
        return true;
      });
    var block = TestBlocks.Configure(
      new BlockShankLadle(),
      "iiex:molten-shankladle-riveted-dried-n",
      50
    );
    block.Shape = new CompositeShape {
      Base = new AssetLocation("iiex:molten/shankladle-riveted"),
    };
    world.Register(block);
    return (world, block);
  }

  private static MeshData HeldMesh(
    TestWorld world,
    BlockShankLadle block,
    float temperature
  ) {
    ICoreClientAPI capi = world.ClientApi;
    Item iron = world.World.GetItem(new AssetLocation(Iron));
    iron.Textures = new() {
      ["all"] = new CompositeTexture(new AssetLocation("game:item/iron")),
    };
    ItemStack metal = MoltenMetal.CreateStack(world.World, Iron, temperature)!;
    var ladle = new ItemStack(block);
    MoltenContents.Write(ladle, MoltenContents.BarrelUnitsKey, metal, 300);
    var info = new ItemRenderInfo();

    block.OnBeforeRender(capi, ladle, EnumItemRenderTarget.HandTp, ref info);

    return capi
      .Render.ReceivedCalls()
      .Where(c => c.GetMethodInfo().Name == "UploadMultiTextureMesh")
      .Select(c => (MeshData)c.GetArguments()[0]!)
      .Last();
  }

  // Fails when the carried ladle's metal surface takes no heated texture or no glow of its band (mutant: the band
  // taken as 0), or when the band is out of the mesh key (the first mesh is then served at every heat).
  [Theory]
  [InlineData(20f)]
  [InlineData(600f)]
  [InlineData(900f)]
  [InlineData(1250f)]
  [InlineData(1500f)]
  public void A_carried_ladle_s_metal_surface_takes_the_heat_of_its_band(
    float temperature
  ) {
    var (world, block) = LadleWorld();
    MeshData cold = HeldMesh(world, block, 20f);
    world.ClientApi.BlockTextureAtlas.ClearReceivedCalls();

    MeshData held = HeldMesh(world, block, temperature);

    int band = HeatGlow.Band(temperature);
    int glow = band == 0 ? 0 : HeatGlow.Vertex(HeatGlow.BandTemp(band));
    Assert.Equal(cold.VerticesCount, held.VerticesCount);
    Assert.Equal(
      glow,
      held.Flags.Take(held.VerticesCount)
        .Max(f => f & VertexFlags.GlowLevelBitMask)
    );
    Assert.Equal(
      band > 0,
      world
        .ClientApi.BlockTextureAtlas.ReceivedCalls()
        .Select(c => c.GetArguments().FirstOrDefault())
        .OfType<AssetLocation>()
        .Any(a => a.Domain == "exlib" && a.Path.EndsWith($"-{band}"))
    );
  }

  #endregion
}

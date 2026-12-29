using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Casting;

/// <summary>A flask of 2 x 2 cells on <see cref="BlockSandStation"/> and its base entity: its pit, the sand it gives
/// back, the metal it spills and the clicks of its four cells.</summary>
[Collection("WorldState")]
public sealed class OpenFlaskTests : System.IDisposable {
  private const string Iron = "game:ingot-iron";
  private static readonly BlockPos At = new(32, 8, 32, 0);

  private const string Stations = """
    {
      "schema": 1,
      "stations": [
        { "code": "openflask", "moulds": ["open"],
          "name": "test:station", "block": "test:flask", "surface": "exlib:casting/filling",
          "sand": { "base": "test:casting/base", "half": "test:casting/half", "item": "game:sand-*" } }
      ]
    }
    """;

  public void Dispose() => JobRegistry.Shared.Clear();

  #region Rig

  private sealed class Puddle : Block, IMoltenPuddleBlock {
    public bool TakesSlag => false;
  }

  private sealed class PuddleEntity : BlockEntity, IMoltenPuddle {
    public float Yield { get; set; }

    public BEBehaviorMoltenCell? Cell => GetBehavior<BEBehaviorMoltenCell>();

    public void OnNeighbourChanged() { }
  }

  private static ExBlockDef Flask(bool pit, bool staged) {
    ExBlockDef def = ExBlockDef
      .Create("test", "openflask", "casting/openflask")
      .Class<BlockSandStation>()
      .EntityClass<BlockEntitySandStation>()
      .Attribute("sandStation", new { station = "openflask", feedSides = true })
      .FillerOffsets([
        new FillerCellSpec(1, 0, 0),
        new FillerCellSpec(0, 0, -1),
        new FillerCellSpec(1, 0, -1),
      ])
      .SideVariant()
      .EntityBehavior<BEBehaviorMoltenCell>(new JObject { ["capacity"] = 500 })
      .Construction(c => {
        c.PlacedKey("rock").Stage("sand", Sand);
        if (staged)
          c.Stage("rim", Sand);
      });
    return pit
      ? def.Attribute("pit", new { diagram = "test:diagram", sand = 4 })
      : def;
  }

  private static void Sand(ConstructionStage stage) =>
    stage.Require(
      "game:sand-*",
      4,
      "test:sand",
      type: "block",
      storeWildCard: "rock",
      allowedVariants: ["granite"]
    );

  private static Block Solid(TestWorld world, string code, int id) =>
    world.World.GetBlock(new AssetLocation(code)) is { Id: not 0 } known
      ? known
      : Registered(world, TestBlocks.Configure(new Block(), code, id));

  private static Block Registered(TestWorld world, Block block) {
    world.Register(block);
    return block;
  }

  /// <summary>Stone with a 2 x 2 hole one course deep where a flask of <paramref name="side"/> stands.</summary>
  private static (TestWorld World, BlockSandStation Flask) Dug(
    string side = "n",
    bool pit = true,
    bool staged = false
  ) {
    JobRegistry.Shared.Clear();
    CastingTestData.Declare(JobRegistry.Shared, Stations);
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly
    );
    foreach (
      ExBlockDef def in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
        Flask(pit, staged),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    world.RegisterItem(Iron, 1500f);
    Solid(world, "game:sand-granite", 9092);
    Block puddle = TestBlocks.Configure(new Puddle(), "test:puddle", 9093);
    puddle.EntityClass = "test.Puddle";
    puddle.Replaceable = 0;
    world.Register(puddle);
    world.RegisterBlockEntityFactory(
      "test.Puddle",
      () => {
        var be = new PuddleEntity();
        var cell = new BEBehaviorMoltenCell(be);
        be.Behaviors.Add(cell);
        cell.ConfigureFromFiller(
          null,
          null,
          new JsonObject(new JObject { ["capacity"] = 500 })
        );
        return be;
      }
    );

    Block stone = Solid(world, "game:rock-granite", 9090);
    for (int x = -4; x <= 4; x++)
      for (int z = -4; z <= 4; z++)
        for (int y = -1; y <= 0; y++)
          world.Place(At.AddCopy(x, y, z), stone);
    var flask = (BlockSandStation)
      world.World.GetBlock(new AssetLocation($"test:openflask-{side}"));
    foreach (BlockPos cell in Cells(flask))
      world.Place(cell, world.Air);
    return (world, flask);
  }

  private static List<BlockPos> Cells(BlockSandStation flask) =>
    [
      .. new[]
      {
        new Vec3i(0, 0, 0),
        new Vec3i(1, 0, 0),
        new Vec3i(0, 0, -1),
        new Vec3i(1, 0, -1),
      }
        .Select(c => ExOrientation.RotateOffset(c, flask.StructureAngle))
        .Select(c => At.AddCopy(c.X, c.Y, c.Z)),
    ];

  private static TestPlayer PlayerOf(TestWorld world) {
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(At.X + 0.5, At.Y + 3, At.Z + 0.5);
    return player;
  }

  private static string? Refusal(TestWorld world, BlockSandStation flask) {
    string code = "";
    return flask.CanPlaceBlock(
      world.World,
      PlayerOf(world).Player,
      new BlockSelection { Position = At.Copy(), Face = BlockFacing.UP },
      ref code
    )
      ? null
      : code;
  }

  private static BlockEntitySandStation Stand(
    TestWorld world,
    BlockSandStation flask
  ) {
    Assert.True(
      flask.DoPlaceBlock(
        world.World,
        PlayerOf(world).Player,
        new BlockSelection {
          Position = At.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        new ItemStack(flask)
      )
    );
    var station = (BlockEntitySandStation)world.Accessor.GetBlockEntity(At)!;
    FirstSand.Record(station, "granite");
    return station;
  }

  private static bool Stands(TestWorld world, BlockSandStation flask) =>
    world.GetBlock(At).Id == flask.Id;

  private static int SandDropped(TestWorld world) =>
    world
      .Drops.Where(d => d.Collectible.Code.ToString() == "game:sand-granite")
      .Sum(d => d.StackSize);

  #endregion

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  // Fails when the pit is not asked for, or its cells do not turn with the block.
  public void The_flask_is_placed_only_in_its_pit(string side) {
    (TestWorld world, BlockSandStation flask) = Dug(side);
    Assert.Null(Refusal(world, flask));

    BlockPos far = Cells(flask)[3];
    world.Place(far, Solid(world, "game:rock-granite", 9090));
    Assert.Equal(BlockSandStation.BadPitCode, Refusal(world, flask));

    world.Place(far, world.Air);
    world.Place(far.DownCopy(), world.Air);
    Assert.Equal(BlockSandStation.BadPitCode, Refusal(world, flask));
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  // Fails when a canal's two cells do not lie on one face of the footprint.
  public void Both_feed_cells_are_the_flasks_own_and_face_out(string side) {
    (_, BlockSandStation flask) = Dug(side);
    List<BlockPos> cells = Cells(flask);

    IReadOnlyList<LaunderFace> faces = BlockEntitySandStation.LaunderFacesOf(
      flask
    );

    Assert.Equal(2, faces.Count);
    foreach (LaunderFace face in faces) {
      BlockPos cell = At.AddCopy(face.Offset.X, face.Offset.Y, face.Offset.Z);
      Assert.Contains(cell, cells);
      Assert.DoesNotContain(cell.AddCopy(face.Facing), cells);
    }
  }

  [Theory]
  [InlineData(0)]
  [InlineData(3)]
  // Fails when the principal (cell 0) or a filler (cell 3) does not pass on the change beside it, or the sand is
  // not refunded, or the flask drops itself.
  public void The_flask_breaks_when_its_pit_opens_and_gives_back_its_sand(
    int cell
  ) {
    (TestWorld world, BlockSandStation flask) = Dug();
    Stand(world, flask);
    world.NotifyNeighbours(At.DownCopy());
    Assert.True(Stands(world, flask));

    BlockPos under = Cells(flask)[cell].DownCopy();
    world.Place(under, world.Air);
    world.NotifyNeighbours(under);

    Assert.False(Stands(world, flask));
    Assert.All(Cells(flask), c => Assert.Equal(0, world.GetBlock(c).Id));
    Assert.Equal(4, SandDropped(world));
    Assert.DoesNotContain(
      world.Drops,
      d => d.Collectible.Code.Path.StartsWith("openflask")
    );
  }

  [Fact]
  // Fails when the pit is asked of a block that names none, or such a block drops nothing.
  public void A_station_without_a_pit_stands_on_open_ground_and_drops_itself() {
    (TestWorld world, BlockSandStation flask) = Dug(pit: false);
    foreach (BlockPos cell in Cells(flask))
      foreach (BlockFacing face in BlockFacing.HORIZONTALS)
        world.Place(cell.AddCopy(face), world.Air);
    Assert.Null(Refusal(world, flask));
    Stand(world, flask);

    world.NotifyNeighbours(At.DownCopy());
    Assert.True(Stands(world, flask));

    flask.Drops = [new BlockDropItemStack(new ItemStack(flask))];
    Assert.Single(flask.GetDrops(world.World, At, null));
  }

  [Fact]
  // Fails when the metal is read after the break, or is not landed.
  public void Broken_the_flask_spills_its_liquid_metal_in_the_pit() {
    (TestWorld world, BlockSandStation flask) = Dug();
    BlockEntitySandStation station = Stand(world, flask);
    station
      .GetBehavior<BEBehaviorMoltenCell>()!
      .PushMetalRaw(120, Iron, 1600f, world.World);

    flask.OnBlockBroken(world.World, At, PlayerOf(world).Player);

    Assert.Equal(
      120,
      Assert
        .IsType<PuddleEntity>(world.Accessor.GetBlockEntity(At))
        .Cell!.CellAmount
    );
  }

  [Theory]
  [InlineData(0, false)]
  [InlineData(1, false)]
  [InlineData(2, false)]
  [InlineData(3, false)]
  [InlineData(3, true)]
  // Fails when a cell keeps its click, its help or sand that is a block from the station, or an unbuilt flask is rammed.
  public void Every_cell_takes_the_built_flasks_clicks(int cell, bool staged) {
    (TestWorld world, BlockSandStation flask) = Dug(staged: staged);
    BlockEntitySandStation station = Stand(world, flask);
    TestPlayer player = PlayerOf(world);
    var aim = new BlockSelection {
      Position = Cells(flask)[cell],
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    Block clicked = world.GetBlock(aim.Position);
    string[] Help() =>
      [
        .. clicked
          .GetPlacedBlockInteractionHelp(world.World, aim, player.Player)
          .Select(w => w.ActionLangCode)
          .Where(c => c.StartsWith("exlib:sandstation-help-")),
      ];
    Assert.Equal(staged ? [] : ["exlib:sandstation-help-ram"], Help());

    player.Hold(
      new ItemStack(
        world.World.GetBlock(new AssetLocation("game:sand-granite")),
        8
      )
    );
    clicked.OnBlockInteractStart(world.World, player.Player, aim);

    Assert.Equal(!staged, station.Sand != SandStationLevel.Empty);
  }
}

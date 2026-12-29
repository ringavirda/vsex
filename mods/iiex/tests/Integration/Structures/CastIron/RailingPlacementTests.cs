using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Events;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Structural;
using IronIndustryExpanded.BlockStructures.Structural.BlockEntities;
using IronIndustryExpanded.BlockStructures.Structural.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the railings' ghost draws against what the click does: the same block, the same cell and the same
/// refusal.</summary>
[Collection(ItemViewsCollection.Name)]
public class RailingPlacementTests
  : IClassFixture<StructuralGratingAndRailingTests.InTheLoadedGame.Loaded> {
  private const string Floor = "iiex:castiron-floor-fire";

  private static readonly Dictionary<string, Vec3d> Edges = new() {
    ["n"] = new Vec3d(0.5, 1, 0.1),
    ["e"] = new Vec3d(0.9, 1, 0.5),
    ["s"] = new Vec3d(0.5, 1, 0.9),
    ["w"] = new Vec3d(0.1, 1, 0.5),
  };

  // The hit on the left-hand side of a flight climbing each way; the right is its mirror.
  private static readonly Dictionary<string, Vec3d> Left = new() {
    ["north"] = new Vec3d(0.1, 1, 0.5),
    ["east"] = new Vec3d(0.5, 1, 0.1),
    ["south"] = new Vec3d(0.9, 1, 0.5),
    ["west"] = new Vec3d(0.5, 1, 0.9),
  };

  private static int _row;

  private static TestWorld World =>
    StructuralGratingAndRailingTests.InTheLoadedGame.Loaded.Current;

  private static BlockPos Origin() =>
    new(300 + System.Threading.Interlocked.Increment(ref _row) * 8, 100, 900);

  private static Block Get(string code) =>
    World.World.GetBlock(new AssetLocation(code));

  private static BlockPos Set(string code, BlockPos pos) {
    World.Accessor.SetBlock(Get(code).BlockId, pos);
    return pos;
  }

  private static string CodeAt(BlockPos pos) =>
    World.GetBlock(pos).Code.ToString();

  private static BlockSelection At(
    BlockPos pos,
    Vec3d hit,
    bool offset = false
  ) =>
    new() {
      Position = pos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = hit,
      DidOffset = offset,
    };

  private static Vec3d Hit(string facing, string side) =>
    side == "left"
      ? Left[facing]
      : new Vec3d(1 - Left[facing].X, 1, 1 - Left[facing].Z);

  private static string Other(string side) => side == "left" ? "right" : "left";

  private static void Claim(TestPlayer player, BlockPos cell) =>
    World
      .World.Claims.TestAccess(
        player.Player,
        Arg.Is<BlockPos>(p => p.Equals(cell)),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);

  private static RailingPlacement? Rake(
    BlockPos target,
    Vec3d hit,
    TestPlayer? by = null
  ) {
    TestPlayer player = by ?? World.Player();
    BlockSelection selection = At(target, hit);
    BlockPos above = target.UpCopy();
    (string, string) before = (CodeAt(target), CodeAt(above));

    RailingPlacement? aim = RailingPlacement.OnStair(
      World.World,
      player.Player,
      selection
    );
    Assert.Equal(before, (CodeAt(target), CodeAt(above)));

    player.ActiveSlot.Itemstack = new ItemStack(
      World.World.GetItem(new AssetLocation(BlockCastIronStairs.RailingCode)),
      3
    );
    var handling = EnumHandHandling.NotHandled;
    player.ActiveSlot.Itemstack.Collectible.OnHeldInteractStart(
      player.ActiveSlot,
      player.Entity,
      selection,
      null,
      true,
      ref handling
    );

    bool taken = aim != null && aim.Refusal == null;
    Assert.Equal(taken ? 2 : 3, player.ActiveSlot.StackSize);
    if (taken)
      Assert.Equal(aim!.Placed.Code.ToString(), CodeAt(aim.Cell));
    else
      Assert.Equal(before, (CodeAt(target), CodeAt(above)));
    return aim;
  }

  private static void Draws(
    RailingPlacement? aim,
    string code,
    BlockPos cell,
    string? refusal = null
  ) {
    AimedPlacement ghost = aim!.Ghost;
    Assert.Equal(code, ghost.Placed.Code.ToString());
    Assert.Equal(cell, ghost.Cell);
    Assert.Equal(refusal, ghost.Refusal);
  }

  #region Raking

  public static IEnumerable<object[]> Flights() =>
    from stair in new[]
    {
      "iiex:castiron-stairs-fire-up-{0}-free",
      "iiex:castiron-gratestairs-{0}",
      "game:brickstairs-fire-up-{0}-free",
    }
    from facing in Left.Keys
    from side in new[] { "left", "right" }
    select new object[] { stair, facing, side };

  [Theory]
  [MemberData(nameof(Flights))]
  // Fails when the ghost draws the railed stair again, the side not aimed at, both hands where one joins another, or a cell other than the one above the stair.
  public void A_raking_railing_is_drawn_alone_above_the_stair_on_the_side_it_takes(
    string code,
    string facing,
    string side
  ) {
    BlockPos stair = Set(string.Format(code, facing), Origin());
    BlockPos above = stair.UpCopy();
    bool own = World.GetBlock(stair) is BlockCastIronStairs;
    string other = Other(side);

    RailingPlacement? first = Rake(stair, Hit(facing, side));

    Draws(first, $"iiex:castiron-rakingrailing-{side}-{facing}", above);
    Assert.Equal(own ? stair : above, first!.Cell);

    RailingPlacement? taken = Rake(stair, Hit(facing, side));

    Draws(
      taken,
      $"iiex:castiron-rakingrailing-{side}-{facing}",
      above,
      BlockCastIronStairs.RailTakenCode
    );

    RailingPlacement? second = Rake(own ? stair : above, Hit(facing, other));

    Draws(second, $"iiex:castiron-rakingrailing-{other}-{facing}", above);
    if (own)
      Assert.Equal(
        3,
        World
          .Accessor.GetBlockEntity<BlockEntityCastIronStair>(stair)!
          .Held.Rails
      );
    else
      Assert.Contains("both", second!.Placed.Code.Path);

    RailingPlacement? full = Rake(own ? stair : above, Hit(facing, other));

    Draws(
      full,
      $"iiex:castiron-rakingrailing-{other}-{facing}",
      above,
      BlockCastIronStairs.RailTakenCode
    );
  }

  [Fact]
  // Fails when an occupied cell above a stair is drawn as free.
  public void A_raking_railing_over_an_occupied_cell_is_drawn_refused() {
    foreach (string facing in Left.Keys) {
      BlockPos stair = Set($"game:brickstairs-fire-up-{facing}-free", Origin());
      BlockPos above = Set(Floor, stair.UpCopy());

      Draws(
        Rake(stair, Hit(facing, "right")),
        $"iiex:castiron-rakingrailing-right-{facing}",
        above,
        "notreplaceable"
      );
    }
  }

  [Theory]
  [InlineData("iiex:castiron-stairs-fire-up-{0}-free", false)]
  [InlineData("iiex:castiron-stairs-fire-up-{0}-free", true)]
  [InlineData("game:brickstairs-fire-up-{0}-free", false)]
  [InlineData("game:brickstairs-fire-up-{0}-free", true)]
  // Fails when the claim of either cell is left out of the decision, or the click on it no longer asks the game to tell the player.
  public void A_raking_railing_in_anothers_claim_is_drawn_refused(
    string code,
    bool aboveOnly
  ) {
    foreach (string facing in Left.Keys) {
      TestPlayer player = World.Player();
      BlockPos stair = Set(string.Format(code, facing), Origin());
      BlockPos claimed = aboveOnly ? stair.UpCopy() : stair;
      Claim(player, claimed);

      Draws(
        Rake(stair, Hit(facing, "left"), player),
        $"iiex:castiron-rakingrailing-left-{facing}",
        stair.UpCopy(),
        "claimed"
      );
      World
        .World.Claims.Received()
        .TryAccess(
          player.Player,
          Arg.Is<BlockPos>(p => p.Equals(claimed)),
          EnumBlockAccessFlags.BuildOrBreak
        );
    }
  }

  [Theory]
  [InlineData(Floor)]
  [InlineData("game:brickstairs-fire-down-north-free")]
  // Fails when a block that is no upright stair is drawn a railing.
  public void No_stair_aimed_at_draws_nothing(string code) =>
    Assert.Null(Rake(Set(code, Origin()), Hit("north", "left")));

  #endregion

  #region Ghost

  private static ICoreClientAPI Client() {
    var world = new TestWorld();
    foreach (
      Block block in World.World.Blocks.Where(b =>
        b?.Code != null
        && (
          b.Code.Path.StartsWith("castiron-", StringComparison.Ordinal)
          || b.Code.Path.StartsWith(
            "brickstairs-fire",
            StringComparison.Ordinal
          )
        )
      )
    )
      world.Register(block);
    world.ClientTesselates = true;
    _client = world;
    return world.ClientApi;
  }

  private static TestWorld _client = null!;

  private static MeshData Mesh(Block block) =>
    HandAssemblyClient.GhostMesh(_client.ClientApi.Tesselator, block);

  private static HashSet<(double, double, double)> Vertices(
    MeshData mesh,
    double lift = 0
  ) =>
    [
      .. Enumerable
        .Range(0, mesh.VerticesCount)
        .Select(i =>
          (
            Math.Round(mesh.xyz[i * 3], 2),
            Math.Round(mesh.xyz[i * 3 + 1] + lift, 2),
            Math.Round(mesh.xyz[i * 3 + 2], 2)
          )
        ),
    ];

  [Fact]
  // Fails when a raking railing variant has no mesh of its own turn.
  public void Every_raking_railing_variant_meshes() {
    Client();
    foreach (string facing in Left.Keys)
      foreach (string hand in new[] { "left", "right" })
        Assert.NotEmpty(
          Vertices(Mesh(Get($"iiex:castiron-rakingrailing-{hand}-{facing}")))
        );
  }

  [Fact]
  // Fails when the railing or the raking railing registers no ghost, or the ghost stays after a refusal, a look away or a change of item.
  public void The_held_railings_show_their_ghost_and_drop_it() {
    ICoreClientAPI capi = Client();
    EntityPlayer entity = _client.Player().Entity;
    entity.CameraPos = new Vec3d();
    capi.World.Player.Entity.Returns(entity);
    capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(_ => new MultiTextureMeshRef([], []));
    Item raking = World.World.GetItem(
      new AssetLocation(BlockCastIronStairs.RailingCode)
    );
    raking.OnLoadedNative(capi);
    BlockPos floor = new(10, 100, 10);
    BlockPos stair = new(14, 100, 10);
    _client.Accessor.SetBlock(Get(Floor).BlockId, floor);
    BlockPos blocked = new(18, 100, 10);
    _client.Accessor.SetBlock(
      Get("game:brickstairs-fire-up-north-free").BlockId,
      stair
    );
    _client.Accessor.SetBlock(
      Get("game:brickstairs-fire-up-north-free").BlockId,
      blocked
    );
    _client.Accessor.SetBlock(Get(Floor).BlockId, blocked.UpCopy());

    JObject? Look(CollectibleObject? held, BlockSelection? aim) {
      capi.World.Player.InventoryManager.ActiveHotbarSlot.Returns(
        new DummySlot(held == null ? null : new ItemStack(held))
      );
      capi.World.Player.CurrentBlockSelection.Returns(aim);
      _client.StepClientFrames(0.06f, 1);
      return PlacingProjections
        .Of(capi)
        .Select(p => p.Drawn())
        .SingleOrDefault(d => d != null);
    }

    string? Shown(CollectibleObject? held, BlockSelection? aim) =>
      Look(held, aim) is { } drawn
        ? $"{drawn["code"]} {drawn["abs"]![1]} {drawn["state"]}"
        : null;

    Assert.Equal(
      "iiex:castiron-rakingrailing-right-north 101 fits",
      Shown(raking, At(stair, Hit("north", "right")))
    );
    Assert.Equal(
      "iiex:castiron-rakingrailing-left-north 101 refused",
      Shown(raking, At(blocked, Hit("north", "left")))
    );
    Assert.Null(Shown(raking, At(floor, Edges["s"])));
    Assert.Null(Shown(null, At(stair, Hit("north", "right"))));
  }

  [Fact]
  // Fails when the railing or the newel registers no ghost, the ghost is not the aimed part's pieces in the cell the
  // click adds to, a refused part is not drawn alone, or a newel aimed at a railed stair is not drawn on the stair.
  public void The_held_railing_and_newel_show_the_part_they_add() {
    ICoreClientAPI capi = Client();
    EntityPlayer entity = _client.Player().Entity;
    entity.CameraPos = new Vec3d();
    capi.World.Player.Entity.Returns(entity);
    var sent = new List<MeshData>();
    capi.Render.UploadMultiTextureMesh(Arg.Any<MeshData>())
      .Returns(ci => {
        sent.Add(ci.Arg<MeshData>());
        return new MultiTextureMeshRef([], []);
      });
    Item railing = World.World.GetItem(
      new AssetLocation("iiex:castiron-railing-straight")
    );
    Item newel = World.World.GetItem(new AssetLocation("iiex:castnewel"));
    railing.OnLoadedNative(capi);
    newel.OnLoadedNative(capi);
    Block cellBlock = Get("iiex:castiron-railing");
    BlockPos floor = new(10, 100, 10);
    BlockPos covered = new(14, 100, 10);
    BlockPos stair = new(18, 100, 10);
    _client.Accessor.SetBlock(Get(Floor).BlockId, floor);
    _client.Accessor.SetBlock(Get(Floor).BlockId, covered);
    _client.Accessor.SetBlock(Get(Floor).BlockId, covered.UpCopy());
    Block stairBlock = Get("iiex:castiron-stairs-fire-up-north-free");
    var stairEntity = new BlockEntityCastIronStair();
    _client.Place(stair, stairBlock, stairEntity).Initialize(stairEntity);
    ClientTwin.Stand(_client, stairEntity);

    (string? Shown, MeshData? Mesh) Look(
      CollectibleObject held,
      BlockSelection aim
    ) {
      sent.Clear();
      capi.World.Player.InventoryManager.ActiveHotbarSlot.Returns(
        new DummySlot(new ItemStack(held))
      );
      capi.World.Player.CurrentBlockSelection.Returns(aim);
      _client.StepClientFrames(0.06f, 1);
      JObject? drawn = PlacingProjections
        .Of(capi)
        .Select(p => p.Drawn())
        .SingleOrDefault(d => d != null);
      return (
        drawn == null
          ? null
          : $"{drawn["code"]} {drawn["abs"]![1]} {drawn["state"]}",
        sent.LastOrDefault()
      );
    }

    int Count(Block block, params StairRails.Piece[] pieces) =>
      RailingPartMesh
        .Compose(capi, capi.Tesselator, block, pieces)!
        .VerticesCount;

    var (rail, railMesh) = Look(railing, At(floor, Edges["s"]));
    Assert.Equal("iiex:castiron-railing 101 fits", rail);
    Assert.Equal(
      Count(cellBlock, new("rail-face-face", 180, 0), new("stanchion", 180, 0)),
      railMesh!.VerticesCount
    );

    var (post, postMesh) = Look(newel, At(floor, new Vec3d(0.9, 1, 0.9)));
    Assert.Equal("iiex:castiron-railing 101 fits", post);
    Assert.Equal(
      Count(cellBlock, new StairRails.Piece("newel", 180, 0)),
      postMesh!.VerticesCount
    );

    var (blocked, blockedMesh) = Look(railing, At(covered, Edges["n"]));
    Assert.Equal("iiex:castiron-railing 101 refused", blocked);
    Assert.Equal(
      Count(cellBlock, new("rail-face-face", 0, 0), new("stanchion", 0, 0)),
      blockedMesh!.VerticesCount
    );

    var (onStair, stairMesh) = Look(newel, At(stair, Hit("north", "left")));
    Assert.Equal("iiex:castiron-stairs-fire-up-north-free 100 fits", onStair);
    Assert.NotNull(stairMesh);
  }

  #region The railing cell in the world

  private static BlockEntityCastIronRailing CellAt(BlockPos pos) =>
    World.Accessor.GetBlockEntity<BlockEntityCastIronRailing>(pos)!;

  private static string? Add(
    BlockPos cell,
    RailingCell.PartKind kind,
    double x,
    double z,
    TestPlayer? by = null
  ) =>
    RailingCellPlacement.Place(
      World.World,
      (by ?? World.Player()).Player,
      cell,
      kind,
      x,
      z,
      true
    );

  [Fact]
  // Fails when a placement on a floor makes no cell, or puts the part on the edge or corner other than the one aimed at.
  public void A_part_aimed_on_a_floor_stands_in_the_cell_above_on_the_aimed_edge_and_corner() {
    BlockPos floor = Set(Floor, Origin());

    Assert.Null(Add(floor.UpCopy(), RailingCell.PartKind.Straight, 0.9, 0.5));
    Assert.Null(Add(floor.UpCopy(), RailingCell.PartKind.Newel, 0.2, 0.8));

    Assert.Equal("iiex:castiron-railing", CodeAt(floor.UpCopy()));
    RailingCell cell = CellAt(floor.UpCopy()).Cell;
    Assert.Equal(0b0010, cell.Straight);
    Assert.Equal(0b1000, cell.Newels);
  }

  [Fact]
  // Fails when a part is put where one already stands, the refusal is not the taken code, or the refusal changes the cell.
  public void A_part_where_one_stands_is_refused_and_changes_nothing() {
    BlockPos cell = Origin();
    Add(cell, RailingCell.PartKind.Straight, 0.5, 0.1);

    Assert.Equal(
      RailingCell.TakenCode,
      Add(cell, RailingCell.PartKind.Straight, 0.5, 0.2)
    );
    Assert.Equal(0b0001, CellAt(cell).Cell.Straight);
  }

  [Fact]
  // Fails when the second straight railing of an L goes in without a newel, or is refused after the newel stands.
  public void The_second_railing_of_an_L_waits_for_the_newel_at_its_corner() {
    BlockPos cell = Origin();
    Add(cell, RailingCell.PartKind.Straight, 0.5, 0.1);

    Assert.Equal(
      RailingCell.NeedsNewelCode,
      Add(cell, RailingCell.PartKind.Straight, 0.1, 0.5)
    );
    Assert.Null(Add(cell, RailingCell.PartKind.Newel, 0.1, 0.1));
    Assert.Null(Add(cell, RailingCell.PartKind.Straight, 0.1, 0.5));
    Assert.Equal(0b1001, CellAt(cell).Cell.Straight);
  }

  [Fact]
  // Fails when a claim does not refuse a part, or the refusal leaves a cell block behind.
  public void A_part_in_anothers_claim_is_refused_and_leaves_no_cell() {
    BlockPos cell = Origin();
    TestPlayer player = World.Player();
    Claim(player, cell);

    Assert.Equal(
      RailingPlacement.ClaimedCode,
      Add(cell, RailingCell.PartKind.Straight, 0.5, 0.1, player)
    );
    Assert.Equal("game:air", CodeAt(cell));
  }

  [Fact]
  // Fails when a side face of the block below takes the hit's own (x, z), not where the look ray crosses the cell's floor plane, or the crossing is not clamped to the cell.
  public void A_side_face_aims_where_the_look_crosses_the_cells_floor() {
    BlockPos floor = Set(Floor, Origin());
    var selection = new BlockSelection {
      Position = floor.Copy(),
      Face = BlockFacing.NORTH,
      HitPosition = new Vec3d(0.5, 0.5, 0),
    };

    (BlockPos cell, double x, double z) = RailingCellPlacement.Aim(
      World.Accessor,
      selection,
      new Vec3d(floor.X + 0.25, floor.Y + 3, floor.Z - 1),
      new Vec3d(0, -2, 1).Normalize()
    );

    Assert.Equal(floor.UpCopy(), cell);
    Assert.Equal(0.25, x, 4);
    Assert.Equal(0.0, z, 4);

    (_, x, z) = RailingCellPlacement.Aim(
      World.Accessor,
      selection,
      new Vec3d(floor.X + 5.5, floor.Y + 3, floor.Z + 3.5),
      new Vec3d(3, -2, -1).Normalize()
    );

    Assert.Equal(1.0, x, 4);
    Assert.Equal(1.0, z, 4);

    (_, x, z) = RailingCellPlacement.Aim(
      World.Accessor,
      selection,
      new Vec3d(floor.X - 5.5, floor.Y + 3, floor.Z - 3.5),
      new Vec3d(-3, -2, 1).Normalize()
    );

    Assert.Equal(0.0, x, 4);
    Assert.Equal(0.0, z, 4);
  }

  [Fact]
  // Fails when a break returns the cell's other parts, keeps the block after its last part, or a newel between two railings is let out.
  public void Breaking_takes_the_aimed_part_and_the_cell_goes_with_its_last() {
    BlockPos cell = Origin();
    Add(cell, RailingCell.PartKind.Straight, 0.5, 0.1);
    Add(cell, RailingCell.PartKind.Newel, 0.1, 0.1);
    Add(cell, RailingCell.PartKind.Straight, 0.1, 0.5);
    List<RailingCell.Part> parts = CellAt(cell).Cell.Parts();

    Assert.Equal(
      RailingCell.NeedsNewelCode,
      BlockCastIronRailing.TakeAimed(
        World.World,
        cell,
        CellAt(cell),
        0,
        true,
        out _
      )
    );
    Assert.Equal(RailingCell.PartKind.Newel, parts[0].Kind);

    Assert.Null(
      BlockCastIronRailing.TakeAimed(
        World.World,
        cell,
        CellAt(cell),
        1,
        true,
        out var one
      )
    );
    Assert.Equal(
      "iiex:castiron-railing-straight",
      one.Single().Collectible.Code.ToString()
    );
    Assert.Null(
      BlockCastIronRailing.TakeAimed(
        World.World,
        cell,
        CellAt(cell),
        0,
        true,
        out var newel
      )
    );
    Assert.Equal("iiex:castnewel", newel.Single().Collectible.Code.ToString());
    Assert.Null(
      BlockCastIronRailing.TakeAimed(
        World.World,
        cell,
        CellAt(cell),
        0,
        true,
        out _
      )
    );
    Assert.Equal("game:air", CodeAt(cell));
  }

  [Theory]
  [InlineData(0, 0b1001)]
  [InlineData(1, 0b0011)]
  [InlineData(2, 0b0110)]
  [InlineData(3, 0b1100)]
  // Fails when a cell saved with a corner railing does not load as the railings on its two edges and a newel at its
  // corner, saves the corner back, or breaks into other than two railings and a newel.
  public void A_cell_saved_with_a_corner_railing_loads_as_two_railings_and_a_newel(
    int corner,
    int edges
  ) {
    BlockPos cell = Origin();
    Add(cell, RailingCell.PartKind.Straight, 0.5, 0.1);
    var be = (BlockEntityCastIronRailing)
      World.Reload(
        cell,
        saved => {
          saved.SetInt("straight", 0);
          saved.SetInt("corner", 1 << corner);
        }
      )!;
    var resaved = new Vintagestory.API.Datastructures.TreeAttribute();
    be.ToTreeAttributes(resaved);

    Assert.Equal(new RailingCell(edges, 1 << corner), be.Cell);
    Assert.False(resaved.HasAttribute("corner"));
    Assert.Equal(
      [
        "iiex:castiron-railing-straight",
        "iiex:castiron-railing-straight",
        "iiex:castnewel",
      ],
      be.Cell.PlacedKinds()
        .Select(BlockCastIronRailing.ItemCodeOf)
        .OrderBy(c => c, StringComparer.Ordinal)
    );
  }

  #endregion

  #endregion
}

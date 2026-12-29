using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the bevel junction's layout: which neighbour carries the hanger, which axis is geared, where the crown stands, and the kit shape groups each part names.</summary>
public class BevelJunctionTests {
  private static readonly BlockPos Origin = new(0, 0, 0);
  private static int _id = 300;

  private static Block Shaft(string orientation) {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-{orientation}",
      _id++,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest(orientation);
    block.SideSolid = new SmallBoolArray(0);
    return block;
  }

  private static Block Solid() =>
    TestBlocks.Configure(new Block(), "game:rock-granite", _id++);

  private static TestWorld Junction(
    string orientation,
    out BlockEntityCastIronBevel be,
    params (BlockFacing face, string shaft)[] shafts
  ) {
    var world = new TestWorld();
    var block = TestBlocks.Configure(
      new BlockCastIronBevel(),
      $"iiex:mpenergy-bevel-{orientation}",
      _id++,
      ("type", "bevel"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("bevel");
    block.ApplyOrientationForTest(orientation);
    be = new BlockEntityCastIronBevel {
      Block = block,
      Orientation = orientation,
    };
    world.Place(Origin, block, be);
    world.Attach(be);
    foreach ((BlockFacing face, string shaft) in shafts) {
      world.Place(
        Origin.AddCopy(face),
        Shaft(shaft),
        new BlockEntityCastIronShaft()
      );
      if (face.Axis != BevelJunction.AxisOf(orientation))
        be.SetBranchGear(face, true);
    }
    return world;
  }

  private static BevelPlan PlanOf(TestWorld world, string orientation) {
    var be = (BlockEntityCastIronBevel)world.Accessor.GetBlockEntity(Origin);
    return BevelJunction.Plan(
      world.Accessor,
      Origin,
      orientation,
      be.ThroughEnd,
      be.BranchGears
    );
  }

  // Fails when the nest is one constant instead of picked from the neighbour.
  [Theory]
  [InlineData("up", BevelNest.Beam)]
  [InlineData("down", BevelNest.Pedestal)]
  [InlineData("west", BevelNest.WallTurn)]
  public void A_solid_neighbour_picks_the_nest_for_a_branch_to_the_east(
    string solidFace,
    BevelNest nest
  ) {
    TestWorld world = Junction("ns", out _, (BlockFacing.EAST, "we"));
    BlockFacing face = BlockFacing.FromCode(solidFace);
    world.Place(Origin.AddCopy(face), Solid());

    BevelPlan plan = PlanOf(world, "ns");

    Assert.Equal(nest, plan.Nest);
    Assert.Equal(face, plan.Arm);
  }

  // Fails when a wall beside the through shaft and across a vertical branch is not the cross nest.
  [Fact]
  public void A_wall_beside_a_vertical_branch_is_a_cross_nest() {
    TestWorld world = Junction("ns", out _, (BlockFacing.UP, "ud"));
    world.Place(Origin.AddCopy(BlockFacing.EAST), Solid());

    BevelPlan plan = PlanOf(world, "ns");

    Assert.Equal(BevelNest.WallCross, plan.Nest);
    Assert.Equal(BlockFacing.EAST, plan.Arm);
  }

  // Fails when a missing neighbour still draws an arm.
  [Fact]
  public void With_no_solid_neighbour_the_hanger_draws_no_arm() {
    TestWorld world = Junction("ns", out _, (BlockFacing.EAST, "we"));

    BevelPlan plan = PlanOf(world, "ns");

    Assert.Equal(BevelNest.Open, plan.Nest);
    Assert.Null(plan.Arm);
  }

  // Fails when the arm order is not beam, wall, floor.
  [Fact]
  public void The_beam_is_taken_before_the_wall_and_the_wall_before_the_floor() {
    TestWorld world = Junction("ns", out _, (BlockFacing.EAST, "we"));
    world.Place(Origin.AddCopy(BlockFacing.DOWN), Solid());
    world.Place(Origin.AddCopy(BlockFacing.WEST), Solid());
    Assert.Equal(BlockFacing.WEST, PlanOf(world, "ns").Arm);

    world.Place(Origin.AddCopy(BlockFacing.UP), Solid());
    Assert.Equal(BlockFacing.UP, PlanOf(world, "ns").Arm);
  }

  // Fails when a solid block on the shaft's own axis is taken for the arm.
  [Fact]
  public void A_solid_block_on_the_axis_is_not_an_arm() {
    TestWorld world = Junction("ns", out _, (BlockFacing.EAST, "we"));
    world.Place(Origin.AddCopy(BlockFacing.NORTH), Solid());

    Assert.Equal(BevelNest.Open, PlanOf(world, "ns").Nest);
  }

  // Fails when the pinions are derived from the neighbours instead of the stored gears.
  [Fact]
  public void The_pinions_are_the_stored_branch_gears() {
    TestWorld world = Junction("ns", out var be, (BlockFacing.UP, "ud"));

    Assert.Equal(new[] { BlockFacing.UP }, PlanOf(world, "ns").Pinions);

    be.SetBranchGear(BlockFacing.UP, false);
    be.SetBranchGear(BlockFacing.WEST, true);
    Assert.Equal(new[] { BlockFacing.WEST }, PlanOf(world, "ns").Pinions);
  }

  // Fails when the pure overload reads the world for the gears or reorders them.
  [Fact]
  public void The_plan_takes_the_given_gears() {
    TestWorld world = Junction("ud", out _, (BlockFacing.EAST, "we"));

    BevelPlan plan = BevelJunction.Plan(
      world.Accessor,
      Origin,
      "ud",
      BlockFacing.DOWN,
      [BlockFacing.NORTH]
    );

    Assert.Equal(new[] { BlockFacing.NORTH }, plan.Pinions);
    Assert.Equal(BlockFacing.DOWN, plan.Driver);
  }

  // Fails when a shaft turned into a bevel keeps a gear derived from the branches beside it.
  [Fact]
  public void Turning_a_shaft_into_a_bevel_stores_the_positive_through_end_and_no_branch() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var shaft = (BlockCastIronShaft)Shaft("ud");
    var bevel = TestBlocks.Configure(
      new BlockCastIronBevel(),
      "iiex:mpenergy-bevel-ud",
      _id++,
      ("type", "bevel"),
      ("orientation", "ud")
    );
    bevel.SetNetworkTypeForTest("bevel");
    bevel.ApplyOrientationForTest("ud");
    bevel.EntityClass = "BlockEntityCastIronBevel";
    world.Register(bevel);
    world.RegisterBlockEntityFactory(
      "BlockEntityCastIronBevel",
      () => new BlockEntityCastIronBevel()
    );
    world.Place(Origin, shaft);
    world.Place(Origin.AddCopy(BlockFacing.WEST), Solid());
    world.Place(
      Origin.AddCopy(BlockFacing.NORTH),
      Shaft("ns"),
      new BlockEntityCastIronShaft()
    );
    var player = world.Player();
    player.GameMode = EnumGameMode.Creative;
    player.Hold(
      new ItemStack(TestBlocks.Configure(new Block(), "iiex:bevelgear", _id++))
    );

    string code = "";
    ((IHandFitCellTarget)shaft).Fit(
      world.World,
      Origin,
      new HandFitPoint(Origin, new Vec3d(0.5, 0.9, 0.5)),
      player.Player,
      player.ActiveSlot,
      ref code
    );

    Assert.Same(bevel, world.GetBlock(Origin));
    var be = Assert.IsType<BlockEntityCastIronBevel>(
      world.Accessor.GetBlockEntity(Origin)
    );
    Assert.Equal(BlockFacing.UP, be.ThroughEnd);
    Assert.Empty(be.BranchGears);
  }

  // Fails when the bevel swap refuses a cell merely because it already stands in a run.
  [Fact]
  public void A_bevel_gear_on_an_open_run_is_fitted() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    var shaft = (BlockCastIronShaft)Shaft("ud");
    var bevel = TestBlocks.Configure(
      new BlockCastIronBevel(),
      "iiex:mpenergy-bevel-ud",
      _id++,
      ("type", "bevel"),
      ("orientation", "ud")
    );
    bevel.SetNetworkTypeForTest("bevel");
    bevel.ApplyOrientationForTest("ud");
    bevel.EntityClass = "BlockEntityCastIronBevel";
    world.Register(bevel);
    world.RegisterBlockEntityFactory(
      "BlockEntityCastIronBevel",
      () => new BlockEntityCastIronBevel()
    );
    BlockPos above = Origin.AddCopy(BlockFacing.UP);
    world.Place(Origin, shaft, new BlockEntityCastIronShaft());
    world.Place(above, Shaft("ud"), new BlockEntityCastIronShaft());
    world.Place(Origin.AddCopy(BlockFacing.WEST), Solid());
    world.AddNode(Origin, "mpshaft");
    world.AddNode(above, "mpshaft");
    var player = world.Player();
    player.GameMode = EnumGameMode.Creative;
    player.Hold(
      new ItemStack(
        TestBlocks.Configure(new Block(), "iiex:bevelgear", _id++),
        2
      )
    );

    string code = "";
    ((IHandFitCellTarget)shaft).Fit(
      world.World,
      Origin,
      new HandFitPoint(Origin, new Vec3d(0.5, 0.9, 0.5)),
      player.Player,
      player.ActiveSlot,
      ref code
    );

    Assert.Same(bevel, world.GetBlock(Origin));
    Assert.Equal(2, player.ActiveSlot.StackSize);
  }

  // Fails when a straight run's crown leaves the positive face.
  [Fact]
  public void Without_a_branch_the_crown_stands_on_the_positive_face() {
    TestWorld world = Junction("ns", out _, (BlockFacing.NORTH, "ns"));

    Assert.Equal(BlockFacing.SOUTH, PlanOf(world, "ns").Driver);
  }

  // Fails when a tee keeps its crown anywhere but the stored through end.
  [Fact]
  public void The_crown_stands_on_the_stored_through_end() {
    TestWorld world = Junction(
      "ns",
      out var be,
      (BlockFacing.NORTH, "ns"),
      (BlockFacing.SOUTH, "ns"),
      (BlockFacing.EAST, "we")
    );
    Assert.Equal(BlockFacing.SOUTH, PlanOf(world, "ns").Driver);

    be.SetThroughEnd(BlockFacing.NORTH);
    Assert.Equal(BlockFacing.NORTH, PlanOf(world, "ns").Driver);
  }

  // Fails when the through gear is drawn with none stored (mutant: Parts always adds HubS on the driver).
  [Fact]
  public void The_crown_is_drawn_only_with_a_through_gear() {
    TestWorld world = Junction("ns", out _, (BlockFacing.EAST, "we"));
    BevelPlan plan = PlanOf(world, "ns");

    Assert.Contains(
      BevelJunction.Parts(plan, "ns"),
      p => p.Keep[0] == "HubS/*" && p.Face == plan.Driver
    );
    Assert.DoesNotContain(
      BevelJunction.Parts(plan, "ns", true, false),
      p => p.Keep[0] == "HubS/*" && p.Face == plan.Driver
    );
    Assert.Contains(
      BevelJunction.Parts(plan, "ns", true, false),
      p => p.Keep[0] == "ShaftNS/*"
    );
  }

  // Fails when a pinion's cross group is kept for a face with no branch.
  [Theory]
  [InlineData("east", "JunctionHanger/CrossW")]
  [InlineData("west", "JunctionHanger/CrossE")]
  public void The_beam_nest_drops_the_cross_group_with_no_branch(
    string branch,
    string dropped
  ) {
    TestWorld world = Junction(
      "ns",
      out _,
      (BlockFacing.FromCode(branch), "we")
    );
    world.Place(Origin.AddCopy(BlockFacing.UP), Solid());

    BevelPart nest = BevelJunction
      .Parts(PlanOf(world, "ns"), "ns")
      .Single(p => p.Keep[0] == "JunctionHanger/*");

    Assert.Equal(new[] { dropped }, nest.Drop);
  }

  // Fails when the turn nest's frame does not carry its east group onto the branch.
  [Fact]
  public void The_turn_frame_carries_the_cross_group_onto_the_branch() {
    TestWorld world = Junction("ns", out _, (BlockFacing.EAST, "we"));
    world.Place(Origin.AddCopy(BlockFacing.WEST), Solid());

    float[] frame = BevelJunction
      .Parts(PlanOf(world, "ns"), "ns")
      .Single(p => p.Keep[0] == "JunctionBracket/*")
      .Frame!;

    Assert.Equal(new float[] { 1, 0, 0 }, frame[0..3]);
    Assert.Equal(new float[] { 0, 0, 1 }, frame[8..11]);
  }

  // Fails when a nest's frame does not carry its authored arm direction onto the solid neighbour.
  [Theory]
  [InlineData("east", "we", "up", "JunctionHanger/*", 1)]
  [InlineData("east", "we", "down", "JunctionPedestal/*", -1)]
  [InlineData("up", "ud", "east", "JunctionWall/*", 1)]
  public void The_frame_carries_the_authored_arm_onto_the_neighbour(
    string branch,
    string branchShaft,
    string face,
    string group,
    int authoredY
  ) {
    TestWorld world = Junction(
      "ns",
      out _,
      (BlockFacing.FromCode(branch), branchShaft)
    );
    BlockFacing arm = BlockFacing.FromCode(face);
    world.Place(Origin.AddCopy(arm), Solid());

    float[] frame = BevelJunction
      .Parts(PlanOf(world, "ns"), "ns")
      .Single(p => p.Keep[0] == group)
      .Frame!;

    Assert.Equal(arm.Normali.X, authoredY * frame[4]);
    Assert.Equal(arm.Normali.Y, authoredY * frame[5]);
    Assert.Equal(arm.Normali.Z, authoredY * frame[6]);
  }

  // Fails when a part names a group the shipped kit shape does not have.
  [Fact]
  public void Every_part_names_groups_the_kit_shape_carries() {
    JObject kit = JObject.Parse(
      System.IO.File.ReadAllText(
        System.IO.Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes/mpenergy/bevelgear.json"
        )
      )
    );
    var paths = new HashSet<string>();
    void Walk(JToken elements, string parent) {
      foreach (JToken e in elements) {
        string path = parent + (string?)e["name"];
        paths.Add(path);
        if (e["children"] is { } children)
          Walk(children, path + "/");
      }
    }
    Walk(kit["elements"]!, "");

    var seen = new HashSet<string>();
    foreach (string orientation in new[] { "ns", "we", "ud" })
      foreach (
        BlockFacing? arm in new BlockFacing?[]
        {
        null,
        BlockFacing.UP,
        BlockFacing.DOWN,
        BlockFacing.EAST,
        BlockFacing.WEST,
        }
      )
        foreach (
          BlockFacing[] pinions in new BlockFacing[][]
          {
        [],
        [BlockFacing.EAST],
        [BlockFacing.WEST],
        [BlockFacing.EAST, BlockFacing.WEST],
          }
        )
          foreach (BevelNest nest in System.Enum.GetValues<BevelNest>())
            if (
              (nest == BevelNest.Open) == (arm == null)
              && (nest != BevelNest.WallTurn || pinions.Length == 1)
            )
              foreach (
                BevelPart part in BevelJunction.Parts(
                  new BevelPlan(BlockFacing.SOUTH, pinions, arm, nest),
                  orientation
                )
              )
                foreach (string pattern in part.Keep.Concat(part.Drop))
                  seen.Add(pattern.EndsWith("/*") ? pattern[..^2] : pattern);

    Assert.NotEmpty(seen);
    Assert.All(seen, p => Assert.Contains(p, paths));
    foreach (
      string nest in new[]
      {
        "JunctionHanger",
        "JunctionPedestal",
        "JunctionWall",
        "JunctionBracket",
        "ShaftNS",
        "HubS",
        "BranchS",
        "StubS",
        "Hanger",
      }
    )
      Assert.Contains(nest, seen);
  }

  // Fails when the aimed face leaves out a face that competes on the bevel (mutant: AimedFace skips the cross faces whatever crossFaces says).
  [Theory]
  [InlineData(0.95, 0.5, 0.5, "east")]
  [InlineData(0.5, 0.05, 0.5, "down")]
  [InlineData(0.7, 0.5, 0.95, "south")]
  [InlineData(0.5, 0.5, 0.1, "north")]
  public void The_aim_on_a_bevel_picks_the_face_the_hit_is_nearest(
    double x,
    double y,
    double z,
    string face
  ) =>
    Assert.Equal(
      BlockFacing.FromCode(face),
      BevelJunction.AimedFace(new Vec3d(x, y, z), EnumAxis.Z, true)
    );

  // Fails when the dot product's sign flips (mutant: AimedFace takes the face whose normal is least aligned with the hit).
  [Theory]
  [InlineData(0.5, 0.5, 0.1, EnumAxis.Z, "north")]
  [InlineData(0.5, 0.5, 0.9, EnumAxis.Z, "south")]
  [InlineData(0.1, 0.5, 0.5, EnumAxis.X, "west")]
  [InlineData(0.5, 0.9, 0.5, EnumAxis.Y, "up")]
  public void The_aim_on_a_plain_shaft_picks_the_nearer_main_end(
    double x,
    double y,
    double z,
    EnumAxis axis,
    string face
  ) =>
    Assert.Equal(
      BlockFacing.FromCode(face),
      BevelJunction.AimedFace(new Vec3d(x, y, z), axis, false)
    );

  // Fails when a cross face competes on a plain shaft (mutant: crossFaces ignored in AimedFace).
  [Fact]
  public void The_aim_on_a_plain_shaft_never_picks_a_cross_face() =>
    Assert.Equal(
      BlockFacing.SOUTH,
      BevelJunction.AimedFace(new Vec3d(0.95, 0.5, 0.6), EnumAxis.Z, false)
    );
}

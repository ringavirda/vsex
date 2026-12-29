using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the cast-iron bevel: connector derivation, gear growth off neighbouring shafts, buffer inertia and salvage drops.</summary>
public class CastIronBevelTests {
  private sealed class OpenBevel : BlockCastIronBevel {
    public bool Shape(IBlockAccessor world, BlockPos pos, BlockFacing face) =>
      ShapeConnectorAt(world, pos, face);
  }

  private static BlockCastIronBevel BevelBlock(string orientation) {
    var block = TestBlocks.Configure(
      new BlockCastIronBevel(),
      $"iiex:mpenergy-bevel-{orientation}",
      210,
      ("type", "bevel"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("bevel");
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  private static BlockCastIronShaft ShaftBlock(string orientation, int id) {
    var block = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-{orientation}",
      id,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest("shaft");
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  // A bevel at the origin, linked to a world.
  private static (
    TestWorld world,
    BlockPos pos,
    BlockEntityCastIronBevel be
  ) Scene(string orientation) {
    var world = new TestWorld();
    var block = BevelBlock(orientation);
    var be = new BlockEntityCastIronBevel {
      Block = block,
      Orientation = orientation,
    };
    var pos = new BlockPos(0, 0, 0);
    world.Place(pos, block, be);
    world.Attach(be);
    return (world, pos, be);
  }

  #region Junction connectors + perpendicular rule

  // Fails when the bevel connects on a cross face with no geared shaft behind it.
  [Theory]
  [InlineData("ns", "n", true)]
  [InlineData("ns", "s", true)]
  [InlineData("ns", "e", false)]
  [InlineData("ns", "u", false)]
  [InlineData("we", "e", true)]
  [InlineData("we", "n", false)]
  [InlineData("ud", "u", true)]
  [InlineData("ud", "d", true)]
  [InlineData("ud", "w", false)]
  public void A_bevel_with_no_branch_connects_on_its_axis_only(
    string orientation,
    string face,
    bool connects
  ) {
    var (world, pos, _) = Scene(orientation);

    Assert.Equal(
      connects,
      BevelBlock(orientation)
        .HasConnectorAt(
          world.Accessor,
          pos,
          BlockFacing.FromFirstLetter(face[0])
        )
    );
  }

  // Mutant: HasConnectorAt returns true.
  [Fact]
  public void The_ungeared_cross_axis_stays_off_the_network() {
    var (world, pos, be) = Scene("ns");
    be.SetThroughEnd(BlockFacing.SOUTH);
    be.SetBranchGear(BlockFacing.EAST, true);
    world.Place(
      pos.AddCopy(BlockFacing.UP),
      ShaftBlock("ud", 265),
      new BlockEntityCastIronShaft()
    );
    world.Place(
      pos.AddCopy(BlockFacing.EAST),
      ShaftBlock("we", 263),
      new BlockEntityCastIronShaft()
    );
    BlockCastIronBevel bevel = BevelBlock("ns");

    Assert.True(bevel.HasConnectorAt(world.Accessor, pos, BlockFacing.EAST));
    Assert.False(bevel.HasConnectorAt(world.Accessor, pos, BlockFacing.WEST));
    Assert.False(bevel.HasConnectorAt(world.Accessor, pos, BlockFacing.UP));
    Assert.False(bevel.HasConnectorAt(world.Accessor, pos, BlockFacing.DOWN));
    Assert.True(be.HasConnectorAt(BlockFacing.EAST));
    Assert.False(be.HasConnectorAt(BlockFacing.UP));
  }

  // Fails when a bevel asks a bevel neighbour for its geared axis and the two recurse.
  [Fact]
  public void Two_bevels_side_by_side_answer_without_recursing() {
    var (world, pos, _) = Scene("ns");
    var eastPos = pos.AddCopy(BlockFacing.EAST);
    var neighbourBe = new BlockEntityCastIronBevel {
      Block = BevelBlock("ns"),
      Orientation = "ns",
    };
    world.Place(eastPos, neighbourBe.Block, neighbourBe);
    world.Attach(neighbourBe);

    Assert.False(
      BevelBlock("ns").HasConnectorAt(world.Accessor, pos, BlockFacing.EAST)
    );
    Assert.False(
      BevelBlock("ns").HasConnectorAt(world.Accessor, eastPos, BlockFacing.WEST)
    );
  }

  // Fails when the shape connector narrows to the network connector and a branch cannot be placed on a cross axis.
  [Fact]
  public void A_neighbour_sees_an_open_connector_on_every_face_of_a_bevel() {
    var (world, pos, _) = Scene("ns");
    var open = new OpenBevel();
    TestBlocks.Configure(
      open,
      "iiex:mpenergy-bevel-ns",
      214,
      ("type", "bevel"),
      ("orientation", "ns")
    );
    open.ApplyOrientationForTest("ns");

    foreach (BlockFacing face in BlockFacing.ALLFACES)
      Assert.True(open.Shape(world.Accessor, pos, face), $"{face}");
  }

  // Fails when the blocktype's shape is the whole kit, every nest drawn at once.
  [Fact]
  public void The_blocktype_shape_is_the_shaft_the_crown_and_the_open_hanger() {
    var shape = (Newtonsoft.Json.Linq.JObject)
      BlockCastIronBevel.Definitions("iiex").Single().ToJson()["shapebytype"]![
        "*-ns"
      ]!;

    Assert.Equal(
      new[] { "ShaftNS/*", "HubS/*", "Hanger/*" },
      shape["selectiveElements"]!.Select(e => (string)e!)
    );
  }

  // Fails when the bevel's bar is the 6 voxels again (mutant: BlockCastIronBevel keeps SingleCollisionBox(0.3125 .. 0.6875)).
  [Fact]
  public void The_bevels_bar_is_the_shaft_drawn_4_across() {
    Newtonsoft.Json.Linq.JToken box = BlockCastIronBevel
      .Definitions("iiex")
      .Single()
      .ToJson()["collisionbox"]!;

    Assert.Equal(4.0, 16 * ((double)box["x2"]! - (double)box["x1"]!), 3);
  }

  // Fails when the crown's slab stays on the positive end after the through gear is fitted on the other (mutant: GetCollisionBoxes takes Positive(axis) for the end) or stands with no through gear (mutant: the ThroughEnd test is dropped).
  [Theory]
  [InlineData("ns", "SOUTH", 2, true)]
  [InlineData("ns", "NORTH", 2, false)]
  [InlineData("we", "EAST", 0, true)]
  [InlineData("we", "WEST", 0, false)]
  [InlineData("ud", "UP", 1, true)]
  [InlineData("ud", "DOWN", 1, false)]
  public void The_crown_slab_stands_on_the_through_end(
    string orientation,
    string end,
    int axis,
    bool positive
  ) {
    var (world, pos, be) = Scene(orientation);
    int bare = be.Block.GetCollisionBoxes(world.Accessor, pos)?.Length ?? 0;

    be.SetThroughEnd(BlockFacing.FromCode(end.ToLowerInvariant()));
    Cuboidf[] boxes = be.Block.GetCollisionBoxes(world.Accessor, pos);
    Assert.Equal(bare + 1, boxes.Length);
    Cuboidf slab = boxes[^1];

    float[] low = [slab.X1, slab.Y1, slab.Z1];
    float[] high = [slab.X2, slab.Y2, slab.Z2];
    Assert.Equal(positive ? 0.7425f : 0.007f, low[axis], 3);
    Assert.Equal(positive ? 0.993f : 0.2575f, high[axis], 3);
    Assert.Equal(15.6, 16 * (high[(axis + 1) % 3] - low[(axis + 1) % 3]), 1);
  }

  [Fact]
  public void Every_shaft_orientation_can_become_a_bevel() {
    // A bevel is grown from a shaft of the same axis by code (`mpenergy-bevel-{orientation}`).
    Assert.Equal(
      BlockCastIronShaft
        .Definitions("iiex")
        .Single(d => d.Location.Path == "blocktypes/mpenergy/shaft.json")
        .VariantStates("orientation"),
      BlockCastIronBevel
        .Definitions("iiex")
        .Single()
        .VariantStates("orientation")
    );
  }

  [Fact]
  public void IsBevelGearItem_matches_the_gear_code() {
    var gear = new ItemStack(
      TestBlocks.Configure(new Block(), "iiex:bevelgear", 211)
    );
    var other = new ItemStack(
      TestBlocks.Configure(new Block(), "iiex:mpenergy-shaft-main-ns", 212)
    );

    Assert.True(BlockCastIronBevel.IsBevelGearItem(gear));
    Assert.False(BlockCastIronBevel.IsBevelGearItem(other));
    Assert.False(BlockCastIronBevel.IsBevelGearItem(null));
  }

  #endregion

  #region Stored gears

  // Fails when a cross face connects on its gear alone, with no through gear fitted (mutant: drop the ThroughEnd test).
  [Fact]
  public void A_cross_face_connects_only_with_its_gear_and_a_through_gear() {
    var (world, pos, be) = Scene("ns");
    BlockCastIronBevel bevel = BevelBlock("ns");

    be.SetBranchGear(BlockFacing.EAST, true);
    Assert.False(bevel.HasConnectorAt(world.Accessor, pos, BlockFacing.EAST));
    Assert.False(be.HasConnectorAt(BlockFacing.EAST));

    be.SetThroughEnd(BlockFacing.SOUTH);
    Assert.True(bevel.HasConnectorAt(world.Accessor, pos, BlockFacing.EAST));
    Assert.True(be.HasConnectorAt(BlockFacing.EAST));
    Assert.False(bevel.HasConnectorAt(world.Accessor, pos, BlockFacing.WEST));
    Assert.True(bevel.HasConnectorAt(world.Accessor, pos, BlockFacing.NORTH));
  }

  // Fails when the gears are not saved (mutant: ToTreeAttributes skips branchGears).
  [Fact]
  public void The_stored_gears_survive_a_save() {
    var (world, _, be) = Scene("ns");
    be.SetThroughEnd(BlockFacing.NORTH);
    be.SetBranchGear(BlockFacing.UP, true);
    be.SetBranchGear(BlockFacing.EAST, true);
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    be.ToTreeAttributes(tree);

    var loaded = new BlockEntityCastIronBevel();
    world.Place(new BlockPos(5, 0, 0), be.Block, loaded);
    loaded.FromTreeAttributes(tree, world.World);

    Assert.Equal(BlockFacing.NORTH, loaded.ThroughEnd);
    Assert.Equal(
      new[] { BlockFacing.EAST, BlockFacing.UP },
      loaded.BranchGears
    );
    Assert.Equal(3, loaded.GearCount);
    Assert.True(loaded.HasGearAt(BlockFacing.NORTH));
    Assert.False(loaded.HasGearAt(BlockFacing.SOUTH));
  }

  // Fails when a save without the keys reads a gear (mutant: the absent throughEnd defaults to 0).
  [Fact]
  public void A_save_without_the_gear_keys_reads_no_gears() {
    var (world, _, be) = Scene("ns");
    var tree = new Vintagestory.API.Datastructures.TreeAttribute();
    tree.SetInt("crossAxis", 0);

    be.FromTreeAttributes(tree, world.World);

    Assert.Null(be.ThroughEnd);
    Assert.Empty(be.BranchGears);
    Assert.Equal(0, be.GearCount);
  }

  // Fails when a branch face reads a rating or ultimate it does not own (mutant: MeshUltimateNm answers 137000 on every face).
  [Fact]
  public void The_gear_ultimate_is_137000_on_a_branch_face_and_0_elsewhere() {
    var (_, _, be) = Scene("ns");
    be.SetThroughEnd(BlockFacing.SOUTH);
    be.SetBranchGear(BlockFacing.EAST, true);

    Assert.Equal(137000f, be.MeshUltimateNm(BlockFacing.EAST));
    Assert.Equal(0f, be.MeshUltimateNm(BlockFacing.WEST));
    Assert.Equal(0f, be.MeshUltimateNm(BlockFacing.SOUTH));
    Assert.Equal(new[] { BlockFacing.EAST }, be.MeshFaces);
  }

  // Fails when the branches stay in the mesh with no through gear (mutant: MeshFaces ignores ThroughEnd).
  [Fact]
  public void With_no_through_gear_no_face_meshes() {
    var (_, _, be) = Scene("ns");
    be.SetBranchGear(BlockFacing.EAST, true);

    Assert.Empty(be.MeshFaces);
  }

  #endregion

  #region Buffer + drops

  [Fact]
  public void The_bevel_inherits_the_shaft_buffer_inertia() {
    // A bevel is still a Buffer node, carrying the shaft's rotating mass.
    Assert.Equal(
      IiexValues.ShaftInertia,
      new BlockEntityCastIronBevel().Inertia,
      3
    );
  }

  // Fails when the bevel or its entity joins the mpenergy network instead of the shaft run.
  [Fact]
  public void The_bevel_and_its_entity_join_the_mpshaft_run() {
    Assert.Equal("mpshaft", BevelBlock("ns").NetworkType);
    Assert.Equal("mpshaft", new BlockEntityCastIronBevel().NetworkType);
    Assert.Equal(MpShaftSize.Main, new BlockEntityCastIronBevel().Size);
  }

  // Fails when the bevel looks its drop up under the pre-size shaft code.
  [Fact]
  public void Bevel_finds_the_main_shaft_beside_it() {
    foreach (string orientation in new[] { "ns", "we", "ud" }) {
      var world = new TestWorld();
      var bevel = BevelBlock(orientation);
      var pos = new BlockPos(0, 0, 0);
      world.Place(pos, bevel);
      world.Register(ShaftBlock(orientation, 201));
      world.RegisterItem("iiex:bevelgear");

      var drops = bevel.GetDrops(world.World, pos, null);

      Assert.Contains(
        drops,
        d =>
          d.Collectible?.Code?.ToString()
          == $"iiex:mpenergy-shaft-main-{orientation}"
      );
    }
  }

  // Fails when a drop is one gear whatever is fitted (mutant: GetDrops adds one gear stack of 1).
  [Fact]
  public void A_broken_bevel_returns_the_shaft_and_one_gear_per_stored_gear() {
    var (world, pos, be) = Scene("ns");
    world.Register(ShaftBlock("ns", 201));
    world.RegisterItem("iiex:bevelgear");
    be.SetThroughEnd(BlockFacing.SOUTH);
    be.SetBranchGear(BlockFacing.EAST, true);
    be.SetBranchGear(BlockFacing.WEST, true);

    var drops = BevelBlock("ns").GetDrops(world.World, pos, null);

    Assert.Equal(2, drops.Length);
    Assert.Contains(
      drops,
      d => d.Collectible?.Code?.ToString() == "iiex:mpenergy-shaft-main-ns"
    );
    Assert.Equal(
      3,
      drops
        .Where(d => d.Collectible?.Code?.ToString() == "iiex:bevelgear")
        .Sum(d => d.StackSize)
    );
  }

  // Fails when a bevel with no gears still drops one.
  [Fact]
  public void A_broken_bevel_with_no_gears_returns_only_the_shaft() {
    var (world, pos, _) = Scene("ns");
    world.Register(ShaftBlock("ns", 201));
    world.RegisterItem("iiex:bevelgear");

    var drops = BevelBlock("ns").GetDrops(world.World, pos, null);

    Assert.Single(drops);
  }

  #endregion

  #region Fit plan and stub boxes

  private static readonly ItemStack Gear = new(
    TestBlocks.Configure(new Block(), "iiex:bevelgear", 901)
  );

  // A ns bevel with a through gear on the south end and the given branch gears; the shafts stand across each listed
  // face. through is null for a bevel with no through gear.
  private static (TestWorld world, BlockPos pos) Fitted(
    BlockFacing? through,
    BlockFacing[] branches,
    params BlockFacing[] shafts
  ) {
    var (world, pos, be) = Scene("ns");
    be.SetThroughEnd(through);
    foreach (BlockFacing branch in branches)
      be.SetBranchGear(branch, true);
    int id = 270;
    foreach (BlockFacing face in shafts)
      world.Place(
        pos.AddCopy(face),
        ShaftBlock(face.Axis == EnumAxis.Y ? "ud" : "we", id++),
        new BlockEntityCastIronShaft()
      );
    return (world, pos);
  }

  private static (HandFitPlan? plan, string? code) PlanAt(
    TestWorld world,
    BlockPos pos,
    double x,
    double y,
    double z
  ) {
    HandFitPlan? plan = ((IHandFitCellTarget)world.GetBlock(pos)).Plan(
      world.Accessor,
      pos,
      new HandFitPoint(pos, new Vec3d(x, y, z)),
      Gear,
      out string? code
    );
    return (plan, code);
  }

  // Fails when a face holding a gear is offered another (mutant: the HasGearAt row dropped from BlockCastIronBevel.Refusal).
  [Fact]
  public void A_branch_face_holding_a_gear_is_refused_geared() {
    var (world, pos) = Fitted(
      BlockFacing.SOUTH,
      [BlockFacing.EAST],
      BlockFacing.EAST
    );

    var (plan, code) = PlanAt(world, pos, 0.95, 0.5, 0.5);

    Assert.NotNull(plan);
    Assert.Equal("iiex-bevel-geared", code);
  }

  // Fails when the other main end takes a second through gear (mutant: BlockCastIronBevel.Refusal answers null for the main axis).
  [Fact]
  public void The_other_main_end_is_refused_geared() {
    var (world, pos) = Fitted(BlockFacing.SOUTH, []);

    var (plan, code) = PlanAt(world, pos, 0.5, 0.5, 0.05);

    Assert.NotNull(plan);
    Assert.Equal("iiex-bevel-geared", code);
  }

  // Fails when a bevel with no through gear refuses a main end (mutant: BlockCastIronBevel.Refusal answers iiex-bevel-geared for a main end whatever ThroughEnd is).
  [Theory]
  [InlineData(0.05)]
  [InlineData(0.95)]
  public void A_bevel_with_no_through_gear_takes_one_on_either_end(double z) {
    var (world, pos) = Fitted(null, []);

    var (plan, code) = PlanAt(world, pos, 0.5, 0.5, z);

    Assert.NotNull(plan);
    Assert.Null(code);
    Assert.Equal(1, plan.Fasteners);
    Assert.Empty(plan.Companions);
  }

  // Fails when a branch is taken before the through gear (mutant: the ThroughEnd == null row dropped from BlockCastIronBevel.Refusal).
  [Fact]
  public void A_branch_before_the_through_gear_is_refused() {
    var (world, pos) = Fitted(null, [], BlockFacing.EAST);

    var (_, code) = PlanAt(world, pos, 0.95, 0.5, 0.5);

    Assert.Equal("iiex-bevel-throughfirst", code);
  }

  // Fails when a branch is taken with no cast shaft reaching the face (mutant: the HasShaftAcross row dropped from BlockCastIronBevel.Refusal).
  [Fact]
  public void A_branch_with_no_shaft_across_is_refused() {
    var (world, pos) = Fitted(BlockFacing.SOUTH, []);

    var (_, code) = PlanAt(world, pos, 0.95, 0.5, 0.5);

    Assert.Equal("iiex-bevel-nobranch", code);
  }

  // Fails when a shaft that does not connect across the face counts as a branch (mutant: HasShaftAcross answers true for any cast shaft).
  [Fact]
  public void A_branch_with_a_shaft_turned_away_is_refused() {
    var (world, pos) = Fitted(BlockFacing.SOUTH, []);
    world.Place(
      pos.AddCopy(BlockFacing.EAST),
      ShaftBlock("ns", 280),
      new BlockEntityCastIronShaft()
    );

    var (_, code) = PlanAt(world, pos, 0.95, 0.5, 0.5);

    Assert.Equal("iiex-bevel-nobranch", code);
  }

  // Fails when a branch goes on the other cross axis from one fitted (mutant: the crossaxis row dropped from BlockCastIronBevel.Refusal).
  [Fact]
  public void A_branch_off_the_axis_of_the_fitted_one_is_refused() {
    var (world, pos) = Fitted(
      BlockFacing.SOUTH,
      [BlockFacing.EAST],
      BlockFacing.EAST,
      BlockFacing.UP
    );

    var (_, code) = PlanAt(world, pos, 0.5, 0.95, 0.5);

    Assert.Equal("iiex-bevel-crossaxis", code);
  }

  // Fails when a branch on a shafted cross face is refused (mutant: BlockCastIronBevel.Refusal ends in iiex-bevel-crossaxis).
  [Theory]
  [InlineData(false, 0.95)]
  [InlineData(true, 0.05)]
  public void A_branch_on_a_shafted_cross_face_is_accepted(
    bool oppositeFitted,
    double x
  ) {
    var (world, pos) = Fitted(
      BlockFacing.SOUTH,
      oppositeFitted ? [BlockFacing.EAST] : [],
      BlockFacing.EAST,
      BlockFacing.WEST
    );

    var (plan, code) = PlanAt(world, pos, x, 0.5, 0.5);

    Assert.NotNull(plan);
    Assert.Null(code);
  }

  // Fails when a gear that is not a bevel gear is planned (mutant: IsBevelGearItem dropped from BlockCastIronBevel's Plan).
  [Fact]
  public void Anything_but_a_bevel_gear_has_no_plan() {
    var (world, pos) = Fitted(BlockFacing.SOUTH, [], BlockFacing.EAST);

    HandFitPlan? plan = ((IHandFitCellTarget)world.GetBlock(pos)).Plan(
      world.Accessor,
      pos,
      new HandFitPoint(pos, new Vec3d(0.95, 0.5, 0.5)),
      new ItemStack(TestBlocks.Configure(new Block(), "game:stick", 902)),
      out string? code
    );

    Assert.Null(plan);
    Assert.Null(code);
  }

  // Fails when a geared cross face has no stub to aim at (mutant: the stub boxes dropped from BlockCastIronBevel.GetSelectionBoxes).
  [Fact]
  public void A_geared_cross_face_has_a_stub_selection_box() {
    var (world, pos) = Fitted(
      BlockFacing.SOUTH,
      [BlockFacing.EAST],
      BlockFacing.EAST
    );

    Cuboidf[] boxes = world
      .GetBlock(pos)
      .GetSelectionBoxes(world.Accessor, pos);

    Cuboidf stub = Assert.Single(boxes, b => b.X1 > 0.6f);
    Assert.Equal(1f, stub.X2);
    Assert.Equal(0.3125f, stub.Y1);
    Assert.Equal(0.6875f, stub.Z2);
  }

  // Fails when a cross face with neither gear nor shaft gets a stub (mutant: the stub filter of BlockCastIronBevel.GetSelectionBoxes admits every cross face).
  [Fact]
  public void A_bare_cross_face_has_no_stub_selection_box() {
    var (world, pos) = Fitted(BlockFacing.SOUTH, []);

    Cuboidf[] boxes = world
      .GetBlock(pos)
      .GetSelectionBoxes(world.Accessor, pos);

    Assert.DoesNotContain(boxes, b => b.X1 > 0.6f || b.X2 < 0.4f);
  }

  #endregion
}

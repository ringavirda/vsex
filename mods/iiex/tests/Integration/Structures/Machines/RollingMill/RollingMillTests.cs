using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The rolling mill: the iron tier's forming megablock and a consumer of the mechanical-energy network.
/// Covers the footprint (fifteen fillers, the principal centred on its own drive), the mill as an
/// <c>mpshaft</c> consumer, and the pass load it puts on the run.
/// </summary>
public class RollingMillTests {
  private static BlockRollingMill MillBlock(string orientation) =>
    TestBlocks.Configure(
      new BlockRollingMill(),
      $"iiex:forming-rollingmill-{orientation}",
      1,
      ("type", "rollingmill"),
      ("orientation", orientation)
    );

  // Fails when a broken or picked mill of the placed orientation drops itself instead of the craftable north block.
  [Fact]
  public void A_placed_west_mill_drops_and_picks_the_craftable_north_block() {
    var world = new TestWorld();
    world.Register(MillBlock("n"));
    BlockRollingMill placed = MillBlock("w");
    var pos = new BlockPos(0, 0, 0);
    world.Place(pos, placed);

    Assert.Equal(
      "iiex:forming-rollingmill-n",
      placed
        .GetDrops(world.World, pos, null!)
        .Single()
        .Collectible.Code.ToString()
    );
    Assert.Equal(
      "iiex:forming-rollingmill-n",
      placed.OnPickBlock(world.World, pos).Collectible.Code.ToString()
    );
  }

  #region Footprint

  /// <summary>The mill's <c>fillerOffsets</c> from the code-first def, in the north/we frame,
  /// ahead of placement rotation.</summary>
  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockRollingMill.Definitions("iiex").Single();
    return (JArray)
      DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;
  }

  // Fails when the block's own network type is not mpshaft, which the placement and wrench checks read.
  [Fact]
  public void The_rolling_mill_block_is_a_node_of_the_mpshaft_type() {
    Assert.Equal("mpshaft", new BlockRollingMill().NetworkType);
  }

  [Fact]
  public void The_footprint_reserves_fifteen_fillers() {
    // The two decks, the shaft line of four m cells, and the roll-height and screw cells over it.
    Assert.Equal(15, FillerOffsetsJson().Count);
  }

  [Fact]
  public void The_footprint_is_the_two_decks_and_the_roll_stand() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (-1, 0, -1),
      (0, 0, -1),
      (1, 0, -1),
      (-2, 0, 0),
      (-1, 0, 0),
      (1, 0, 0),
      (2, 0, 0),
      (-1, 0, 1),
      (0, 0, 1),
      (1, 0, 1),
      (-2, 1, 0),
      (-1, 1, 0),
      (0, 1, 0),
      (1, 1, 0),
      (2, 1, 0),
    };

    Assert.Equal(expected, cells);
  }

  [Fact]
  public void The_footprint_excludes_the_principal() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    Assert.DoesNotContain((0, 0, 0), cells);
  }

  /// <summary>The four <c>m</c> cells each carry an east and west <c>BEBehaviorNetworkMember</c>,
  /// passing the mpshaft run through to the opposite face.</summary>
  [Fact]
  public void Every_m_cell_carries_an_mpshaft_membership_east_and_west() {
    var mCells = FillerOffsetsJson()
      .Where(o => (int)o["y"]! == 0 && (int)o["z"]! == 0)
      .ToList();

    Assert.Equal(
      [-2, -1, 1, 2],
      mCells.Select(c => (int)c["x"]!).OrderBy(x => x).ToList()
    );
    Assert.Equal(BlockEntityRollingMill.RunNodes, mCells.Count + 1);
    foreach (JToken cell in mCells) {
      var codes = cell["behaviors"]!.Select(b => (string)b["code"]!).ToList();
      var faces = cell["behaviors"]!
        .Select(b => (string)b["face"]!)
        .ToHashSet();

      Assert.All(codes, c => Assert.Equal("exlib.BEBehaviorNetworkMember", c));
      Assert.Equal(new HashSet<string> { "east", "west" }, faces);
      Assert.All(
        cell["behaviors"]!,
        b => {
          Assert.Equal("mpshaft", (string)b["properties"]!["networkType"]!);
          Assert.True((bool)b["properties"]!["passThrough"]!);
        }
      );
    }
  }

  [Theory]
  [InlineData("n", 0)]
  [InlineData("w", 90)]
  [InlineData("s", 180)]
  [InlineData("e", 270)]
  public void The_structure_angle_follows_the_orientation_variant(
    string orientation,
    int expected
  ) {
    Assert.Equal(expected, MillBlock(orientation).StructureAngle);
  }

  #endregion

  #region Network node

  private static (TestWorld world, BlockPos pos) PlacedMill() {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));

    var block = MillBlock("n");
    block.SetNetworkTypeForTest("rollingmill");
    block.ApplyOrientationForTest("n");

    var pos = new BlockPos(0, 0, 0);
    world.Place(pos, block, new BlockEntityRollingMill());
    world.AddNode(pos, "mpshaft");
    return (world, pos);
  }

  [Fact]
  public void A_placed_mill_forms_an_mpshaft_run() {
    var (world, pos) = PlacedMill();
    Assert.IsType<MpShaftNetwork>(world.NetworkAt(pos));
  }

  /// <summary>A shaft coupled through the <c>m</c> filler must land on the same network as the
  /// principal.</summary>
  [Fact]
  public void A_shaft_beyond_the_m_filler_joins_the_mills_network() {
    var (world, pos) = PlacedMill();

    world.PlaceFillerNode(
      pos.AddCopy(1, 0, 0),
      "mpshaft",
      "we",
      principal: pos
    );
    world.PlaceNode(pos.AddCopy(2, 0, 0), "mpshaft", "we");

    var net = world.NetworkAt(pos);
    Assert.NotNull(net);
    Assert.Equal(3, net!.Nodes.Count);
    Assert.Same(net, world.NetworkAt(pos.AddCopy(2, 0, 0)));
  }

  /// <summary>Each <c>m</c> cell, placed from the shipped footprint with both of its memberships,
  /// couples the principal on one side and a shaft on the other. The graph reads only the first
  /// membership of a type, so this fails if the two stop passing through (each then couples one
  /// face).</summary>
  [Theory]
  [InlineData(1)]
  [InlineData(-1)]
  [InlineData(-2)]
  public void An_m_cell_placed_from_the_footprint_couples_both_faces(int side) {
    var (world, pos) = PlacedMill();
    world.RegisterBlockEntityBehaviorFactory(
      TestWorld.NetworkMemberClass,
      be => new BEBehaviorNetworkMember(be)
    );
    BlockRollingMill block = MillBlock("we");
    block.Attributes = new JsonObject(
      DefinitionLayouts.Resolved(BlockRollingMill.Definitions("iiex").Single())[
        "attributes"
      ]!
    );
    List<FillerCell> cells = StructureFillers.FootprintCells(
      block,
      pos,
      block.StructureAngle
    );
    int step = Math.Sign(side);
    int count = 0;
    for (int dx = step; dx != side + step; dx += step) {
      BlockPos mPos = pos.AddCopy(dx, 0, 0);
      FillerCell inner = cells.Single(c => c.Pos.Equals(mPos));
      Assert.Equal(2, inner.Behaviors!.Length);
      world.PlaceFiller(mPos, inner.Behaviors, principal: pos);
      count++;
    }
    BlockPos shaft = pos.AddCopy(side + step, 0, 0);
    world.PlaceNode(shaft, "mpshaft", "we");

    Assert.Same(world.NetworkAt(pos), world.NetworkAt(shaft));
    Assert.Equal(count + 2, world.NetworkAt(pos)!.Nodes.Count);
  }

  /// <summary>The drive cell east of the stand, placed from the shipped footprint, carries the run from a
  /// shaft on its east face through the stand's east <c>m</c> cell to the principal.</summary>
  [Fact]
  public void The_drive_cell_carries_the_run_from_its_east_face_to_the_principal() {
    var (world, pos) = PlacedMill();
    world.RegisterBlockEntityBehaviorFactory(
      TestWorld.NetworkMemberClass,
      be => new BEBehaviorNetworkMember(be)
    );
    BlockRollingMill block = MillBlock("we");
    block.Attributes = new JsonObject(
      DefinitionLayouts.Resolved(BlockRollingMill.Definitions("iiex").Single())[
        "attributes"
      ]!
    );
    List<FillerCell> cells = StructureFillers.FootprintCells(
      block,
      pos,
      block.StructureAngle
    );
    BlockPos stand = pos.AddCopy(1, 0, 0);
    BlockPos drive = pos.AddCopy(2, 0, 0);
    world.PlaceFiller(
      stand,
      cells.Single(c => c.Pos.Equals(stand)).Behaviors,
      principal: pos
    );
    FillerCell driveCell = cells.Single(c => c.Pos.Equals(drive));
    world.PlaceFiller(drive, driveCell.Behaviors, principal: pos);
    BlockPos shaft = pos.AddCopy(3, 0, 0);
    world.PlaceNode(shaft, "mpshaft", "we");

    Assert.Contains(
      driveCell.Behaviors!,
      b => b.ConnectorFace == BlockFacing.EAST
    );
    Assert.Same(world.NetworkAt(pos), world.NetworkAt(shaft));
    Assert.Equal(4, world.NetworkAt(pos)!.Nodes.Count);
  }

  [Fact]
  public void An_idle_mill_is_a_consumer_that_loads_nothing() {
    var be = new BlockEntityRollingMill();

    // A consumer that imposes no torque with nothing under the rolls.
    Assert.IsAssignableFrom<IMpEnergyConsumer>(be);
    Assert.Equal(0f, be.LoadTorque(0f));
  }

  #endregion

  #region The pass - the network's first real demand

  // A mill with stock under the rolls: hot, one round's draft, and a travel length.
  private static BlockEntityRollingMill Rolling(
    float tempC = 1100f,
    float draft = 0.25f,
    float length = 4f
  ) {
    var be = new BlockEntityRollingMill();
    Assert.True(
      be.BeginPass(
        draft,
        width: RollingPass.ReferenceWidth,
        length: length,
        tempC: tempC,
        rollRadius: 3.7f
      )
    );
    return be;
  }

  [Fact]
  public void A_pass_under_the_rolls_actually_loads_the_run() {
    // The load belongs to the pass, not the machine: an idle mill draws nothing.
    var be = Rolling();
    Assert.True(be.IsRolling);
    Assert.True(be.LoadTorque(1f) > 0f);

    be.CancelPass();
    Assert.Equal(0f, be.LoadTorque(1f));
  }

  [Fact]
  public void Cold_stock_is_taken_and_loads_the_run_harder() {
    var cold = Rolling(tempC: 400f);

    Assert.True(cold.IsRolling);
    Assert.True(cold.LoadTorque(1f) > Rolling().LoadTorque(1f));
  }

  [Fact]
  public void An_over_deep_gap_is_refused_even_when_the_stock_is_hot() {
    var be = new BlockEntityRollingMill();
    Assert.False(
      be.BeginPass(
        draft: 99f,
        width: 3f,
        length: 4f,
        tempC: 1200f,
        rollRadius: 3.7f
      )
    );
  }

  [Fact]
  public void Only_one_piece_can_be_under_the_rolls_at_a_time() {
    var be = Rolling();
    Assert.False(
      be.BeginPass(
        draft: 0.25f,
        width: 3f,
        length: 4f,
        tempC: 1100f,
        rollRadius: 3.7f
      )
    );
  }

  [Fact]
  public void The_stock_is_drawn_through_at_the_roll_surface_speed() {
    var be = Rolling(length: 4f);
    float before = be.Remaining;

    Assert.False(be.AdvancePass(dt: 0.1f, speed: 1f)); // not finished yet
    Assert.True(be.Remaining < before, "the bite should have advanced");

    // A faster run draws the same stock through in fewer ticks.
    var slow = Rolling(length: 4f);
    var fast = Rolling(length: 4f);
    slow.AdvancePass(0.1f, speed: 0.5f);
    fast.AdvancePass(0.1f, speed: 2f);
    Assert.True(fast.Remaining < slow.Remaining);
  }

  [Fact]
  public void A_stalled_run_makes_no_progress_but_does_not_lose_the_pass() {
    var be = Rolling(length: 4f);
    float before = be.Remaining;

    Assert.False(be.AdvancePass(dt: 1f, speed: 0f));
    Assert.True(be.IsStalled);
    Assert.Equal(before, be.Remaining, 4); // the piece is still there, mid-bite

    // With the run spinning again the pass resumes from where it jammed.
    be.AdvancePass(dt: 1f, speed: 1f);
    Assert.False(be.IsStalled);
    Assert.True(be.Remaining < before);
  }

  [Fact]
  public void The_pass_completes_once_the_stock_has_cleared_the_rolls() {
    var be = Rolling(length: 1f);

    Assert.True(be.AdvancePass(dt: 10f, speed: 1f)); // plenty of travel: it clears
    Assert.False(be.IsRolling);
    Assert.Equal(0f, be.LoadTorque(1f)); // and stops loading the run
  }

  [Fact]
  public void Cooler_stock_loads_the_run_harder_than_hotter_stock() {
    // Both are above rolling heat and both bite, but the cooler piece resists more: the load is a gradient
    // in temperature, not a threshold.
    var hot = Rolling(tempC: 1200f);
    var barely = Rolling(tempC: 900f);
    Assert.True(hot.LoadTorque(1f) <= barely.LoadTorque(1f));
  }

  #endregion

  #region Roll-set art

  private static string ShapeFile() =>
    Path.Combine(
      RepoPaths.Assets("iiex"),
      "shapes",
      "forming",
      "rollingmill.json"
    );

  private static HashSet<string> ShapeElementPaths() {
    Shape shape = JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(ShapeFile())
    )!;
    return [.. ExShapeElements.AllPaths(shape)];
  }

  private static JObject SetGroup(string family) =>
    (JObject)
      JObject.Parse(File.ReadAllText(ShapeFile()))["elements"]!.Single(e =>
        (string)e["name"]! == RollingMillLayout.RollElement(family)
      );

  private static string[] ChildNames(JObject group) =>
    [.. group["children"]!.Select(c => (string)c["name"]!)];

  public static TheoryData<string, bool> FamiliesBySide() =>
    new()
    {
      { "flat", false },
      { "flat", true },
      { "grooved", false },
      { "grooved", true },
      { "flatwide", false },
      { "flatwide", true },
    };

  [Theory]
  [InlineData("flat", "RollersFlat")]
  [InlineData("grooved", "RollersGrooved")]
  [InlineData("flatwide", "RollersFlatWide20")]
  public void Every_family_names_a_group_the_shape_carries(
    string family,
    string expectedElement
  ) {
    Assert.Equal(expectedElement, RollingMillLayout.RollElement(family));

    HashSet<string> art = ShapeElementPaths();
    foreach (bool feedFromFar in new[] { false, true })
      foreach (string el in RollingMillLayout.ElementsFor(family, feedFromFar))
        Assert.Contains(el[..^2], art); // strip the "/*" subtree marker
  }

  [Fact]
  public void Wide_top_roll_path_is_drawn() {
    Assert.Equal(
      RollingMillLayout.TopRollPath,
      RollingMillLayout.TopRollPathFor("flatwide")
    );
    Assert.Contains(RollingMillLayout.TopRollPath, ShapeElementPaths());
  }

  [Theory]
  [InlineData("flat")]
  [InlineData("grooved")]
  public void Flat_and_grooved_top_roll_paths_are_drawn(string family) {
    HashSet<string> art = ShapeElementPaths();

    Assert.Contains(RollingMillLayout.TopRollPathFor(family)!, art);
    Assert.Contains(RollingMillLayout.LiftPath, art);
  }

  [Fact]
  public void An_unknown_family_draws_only_the_stand() {
    Assert.Null(RollingMillLayout.RollElement("slitting"));
    Assert.Equal(
      RollingMillLayout.StandElements,
      RollingMillLayout.ElementsFor(null)
    );
  }

  // Fails when a feed side draws a fitting of the other side, both sides' fittings or none of its own: the parts
  // the shape carries under the set that the drawn list selects are the shared ones and one side's.
  [Theory]
  [MemberData(nameof(FamiliesBySide))]
  public void A_feed_side_draws_the_shared_parts_and_its_own_fittings_only(
    string family,
    bool feedFromFar
  ) {
    string root = RollingMillLayout.RollElement(family)!;
    string[] drawn = RollingMillLayout.ElementsFor(family, feedFromFar);

    string[] drawnChildren =
    [
      .. ChildNames(SetGroup(family))
        .Where(n => ExShapeElements.Matches($"{root}/{n}", drawn)),
    ];

    string[] expected =
    [
      .. RollingMillLayout.SharedParts(family),
      .. RollingMillLayout
        .FeedParts(family)
        .Select(n => feedFromFar ? n + RollingMillLayout.FarSuffix : n),
    ];
    Assert.Equal(expected.Order(), drawnChildren.Order());
  }

  // Fails when a set carries a part no side draws, a one-sided part has no mirror, or a mirror has no original.
  [Theory]
  [InlineData("flat")]
  [InlineData("grooved")]
  [InlineData("flatwide")]
  public void Every_part_of_a_set_is_drawn_by_one_side_at_least(string family) {
    string[] carried = ChildNames(SetGroup(family));
    string root = RollingMillLayout.RollElement(family)!;

    string[] reachable =
    [
      .. carried.Where(n =>
        ExShapeElements.Matches(
          $"{root}/{n}",
          [
            .. RollingMillLayout.ElementsFor(family, false),
            .. RollingMillLayout.ElementsFor(family, true),
          ]
        )
      ),
    ];

    Assert.Equal(carried.Order(), reachable.Order());
    Assert.NotEmpty(RollingMillLayout.FeedParts(family));
    Assert.Equal(
      RollingMillLayout.SharedParts(family).Length
        + 2 * RollingMillLayout.FeedParts(family).Length,
      carried.Length
    );
  }

  // Fails when a mirrored fitting is not its original turned over the roll line (z 8): a box, a pivot, a lean or a
  // face off by a voxel, a part of the casting missing, or the north and south faces left unswapped.
  [Theory]
  [InlineData("flat")]
  [InlineData("grooved")]
  [InlineData("flatwide")]
  public void A_mirrored_fitting_is_its_original_over_the_roll_line(
    string family
  ) {
    JObject group = SetGroup(family);
    foreach (string name in RollingMillLayout.FeedParts(family)) {
      JToken original = group["children"]!.Single(c =>
        (string)c["name"]! == name
      );
      JToken mirror = group["children"]!.Single(c =>
        (string)c["name"]! == name + RollingMillLayout.FarSuffix
      );
      AssertMirrored(original, mirror, 16d, name);
    }
  }

  // The mirror of a child is taken in its parent's frame, whose z extent is span; a set's own children lie in the
  // block frame, reflected over z 8.
  private static void AssertMirrored(
    JToken original,
    JToken mirror,
    double span,
    string path
  ) {
    double[] from = original["from"]!.Select(v => (double)v).ToArray();
    double[] to = original["to"]!.Select(v => (double)v).ToArray();
    Assert.Equal(from[0], (double)mirror["from"]![0]!, 4);
    Assert.Equal(from[1], (double)mirror["from"]![1]!, 4);
    Assert.Equal(to[0], (double)mirror["to"]![0]!, 4);
    Assert.Equal(to[1], (double)mirror["to"]![1]!, 4);
    Assert.Equal(span - to[2], (double)mirror["from"]![2]!, 4);
    Assert.Equal(span - from[2], (double)mirror["to"]![2]!, 4);
    if (original["rotationOrigin"] is JArray pivot) {
      Assert.Equal((double)pivot[0], (double)mirror["rotationOrigin"]![0]!, 4);
      Assert.Equal((double)pivot[1], (double)mirror["rotationOrigin"]![1]!, 4);
      Assert.Equal(
        span - (double)pivot[2],
        (double)mirror["rotationOrigin"]![2]!,
        4
      );
    }
    Assert.Equal(
      -(double)(original["rotationX"] ?? 0),
      (double)(mirror["rotationX"] ?? 0),
      4
    );
    foreach (string face in new[] { "up", "down", "east", "west" })
      Assert.Equal(
        (string?)original["faces"]?[face]?["texture"],
        (string?)mirror["faces"]?[face]?["texture"]
      );
    Assert.Equal(
      (string?)original["faces"]?["north"]?["texture"],
      (string?)mirror["faces"]?["south"]?["texture"]
    );
    Assert.Equal(
      (string?)original["faces"]?["south"]?["texture"],
      (string?)mirror["faces"]?["north"]?["texture"]
    );

    JToken[] kids = [.. original["children"] ?? new JArray()];
    JToken[] mirrored = [.. mirror["children"] ?? new JArray()];
    Assert.Equal(kids.Length, mirrored.Length);
    for (int i = 0; i < kids.Length; i++) {
      Assert.Equal((string)kids[i]["name"]!, (string)mirrored[i]["name"]!);
      AssertMirrored(
        kids[i],
        mirrored[i],
        to[2] - from[2],
        path + "/" + (string)kids[i]["name"]!
      );
    }
  }

  #endregion
}

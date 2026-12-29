using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bevel junction's turning parts: the axes it draws about, the sense each cross face carries and what a
/// run past a branch reads when the through gear moves to the other end.</summary>
public class BevelTurningTests {
  private static readonly string[] Orientations = ["ns", "we", "ud"];

  private static BlockFacing[] Mains(string orientation) =>
    BevelJunction.AxisOf(orientation) switch {
      EnumAxis.X => [BlockFacing.WEST, BlockFacing.EAST],
      EnumAxis.Y => [BlockFacing.DOWN, BlockFacing.UP],
      _ => [BlockFacing.NORTH, BlockFacing.SOUTH],
    };

  private static BlockFacing[] Crosses(string orientation) =>
    [
      .. BlockFacing.ALLFACES.Where(f =>
        f.Axis != BevelJunction.AxisOf(orientation)
      ),
    ];

  // The rotation a block of the type draws its orientation at, from its definition (degrees about x, y and z).
  private static Vec3f Rotation(ExBlockDef def, string orientation) {
    JToken shape = def.ToJson()["shapebytype"]![$"*-{orientation}"]!;
    return new Vec3f(
      (float?)shape["rotateX"] ?? 0f,
      (float?)shape["rotateY"] ?? 0f,
      (float?)shape["rotateZ"] ?? 0f
    );
  }

  // The world direction a positive turn about the shape's Z is about, under the block's rotation, from the renderer's
  // own composition.
  private static Vec3f DrawnAxisOf(Vec3f rotation) {
    var part = new TurningPart([]);
    float[] from = Mat4f.MulWithVec4(
      BEBehaviorTurningParts.Compose(new Vec3f(), rotation, part, 0d),
      [0.5f, 0.5f, 0.5f, 1f]
    );
    float[] to = Mat4f.MulWithVec4(
      BEBehaviorTurningParts.Compose(new Vec3f(), rotation, part, 0d),
      [0.5f, 0.5f, 1.5f, 1f]
    );
    return new Vec3f(to[0] - from[0], to[1] - from[1], to[2] - from[2]);
  }

  private static Vec3f BevelAxis(string orientation) =>
    DrawnAxisOf(
      Rotation(BlockCastIronBevel.Definitions("iiex").Single(), orientation)
    );

  private static Vec3f ShaftAxis(EnumAxis axis) =>
    DrawnAxisOf(
      Rotation(
        BlockCastIronShaft.Definitions("iiex").First(),
        axis switch {
          EnumAxis.X => "we",
          EnumAxis.Y => "ud",
          _ => "ns",
        }
      )
    );

  private static float Dot(BlockFacing face, Vec3f v) =>
    face.Normalf.X * v.X + face.Normalf.Y * v.Y + face.Normalf.Z * v.Z;

  // Fails when a drawn axis is taken for another than the block rotation's image of +Z (mutant: BevelJunction.DrawnAxis answers UP for Y).
  [Fact]
  public void The_drawn_axis_is_the_images_of_z_under_each_orientations_rotation() {
    foreach (string orientation in Orientations) {
      EnumAxis axis = BevelJunction.AxisOf(orientation);
      BlockFacing drawn = BevelJunction.DrawnAxis(axis);
      Vec3f bevel = BevelAxis(orientation);
      Vec3f shaft = ShaftAxis(axis);

      Assert.Equal(1f, Dot(drawn, bevel), 3);
      Assert.Equal(1f, Dot(drawn, shaft), 3);
    }
  }

  private static BevelPlan Plan(
    BlockFacing through,
    params BlockFacing[] pinions
  ) => new(through, pinions, null, BevelNest.Open);

  // Fails when a branch part keeps its sign as the through gear moves to the other end (mutant: TurningParts gives every pinion Sign 1).
  [Fact]
  public void Moving_the_through_gear_flips_the_pinions_sign_and_the_sense_on_a_cross_face() {
    foreach (string orientation in Orientations)
      foreach (BlockFacing end in Mains(orientation))
        foreach (BlockFacing cross in Crosses(orientation)) {
          List<TurningPart> here = BevelJunction.TurningParts(
            Plan(end, cross),
            orientation,
            true
          );
          List<TurningPart> there = BevelJunction.TurningParts(
            Plan(end.Opposite, cross),
            orientation,
            true
          );

          Assert.Equal(-here[1].Sign, here[2].Sign);
          Assert.Equal(-here[2].Sign, there[2].Sign);
          Assert.Equal(
            -BevelJunction.Sense(orientation, end, cross),
            BevelJunction.Sense(orientation, end.Opposite, cross)
          );
        }
  }

  // Fails when a cross face reads the sense of a shaft drawn along its axis without the through gear's sign (mutant: Sense drops the minus of the through sign).
  [Fact]
  public void A_cross_face_reads_the_pinions_turn_against_the_shaft_across_it() {
    foreach (string orientation in Orientations)
      foreach (BlockFacing end in Mains(orientation)) {
        var bevel = new BlockEntityCastIronBevel { Orientation = orientation };
        bevel.SetThroughEnd(end);
        float s = Dot(end, BevelAxis(orientation));

        foreach (BlockFacing cross in Crosses(orientation)) {
          float pinion = -s * Dot(cross, ShaftAxis(cross.Axis));

          Assert.Equal(MathF.Sign(pinion), bevel.SenseAt(0, cross));
        }
        foreach (BlockFacing main in Mains(orientation))
          Assert.Equal(1, bevel.SenseAt(0, main));
      }
  }

  // Fails when a junction with no through gear reads a reversed sense on a cross face.
  [Fact]
  public void A_junction_with_no_through_gear_reads_every_face_the_same() {
    var bevel = new BlockEntityCastIronBevel { Orientation = "ud" };

    foreach (BlockFacing face in BlockFacing.ALLFACES)
      Assert.Equal(1, bevel.SenseAt(0, face));
  }

  // Fails when a branch part keeps the shape's own frame or a wrong element list (mutant: the pinion's Frame is null).
  [Fact]
  public void The_parts_are_the_body_the_crown_on_the_through_end_and_a_pinion_per_branch() {
    List<TurningPart> parts = BevelJunction.TurningParts(
      Plan(BlockFacing.SOUTH, BlockFacing.EAST, BlockFacing.WEST),
      "ns",
      true
    );

    Assert.Equal(4, parts.Count);
    // The other half of each port lies in the cell beside it (mutant: the bar's part keeps ShaftNS whole).
    string[] cut = BevelJunction
      .Parts(Plan(BlockFacing.SOUTH), "ns")
      .First(p => p.Keep[0] == "ShaftNS/*")
      .Drop;
    Assert.Equal(2, Lips(parts[0]).Length);
    Assert.DoesNotContain(
      Lips(parts[0]),
      lip => cut.Contains("ShaftNS/" + lip)
    );
    Assert.Null(parts[0].Frame);
    Assert.Equal(["HubS/*"], parts[1].Elements);
    Assert.Equal(
      ExCellFrames.Turn(BlockFacing.SOUTH, BlockFacing.SOUTH),
      parts[1].Frame
    );
    Assert.Equal("HubS/*", parts[2].Elements[0]);
    Assert.Equal("BranchS/Step/*", parts[2].Elements[^1]);
    Assert.Single(Lips(parts[2]));
    Assert.Equal(
      ExCellFrames.Turn(BlockFacing.SOUTH, BlockFacing.EAST),
      parts[2].Frame
    );
    Assert.Equal(
      ExCellFrames.Turn(BlockFacing.SOUTH, BlockFacing.WEST),
      parts[3].Frame
    );
    Assert.Equal(
      parts[0].Elements,
      BevelJunction
        .TurningParts(Plan(BlockFacing.SOUTH), "ns", false)
        .Single()
        .Elements
    );
  }

  private static string[] Lips(TurningPart part) =>
    [
      .. part
        .Elements.Select(e => e.Split('/')[^2])
        .Where(name => name.Contains("Lip"))
        .Order(),
    ];

  private static readonly BlockPos Principal = new(8, 0, 8);

  private static int _id = 3000;

  private static void Configure(
    BlockNetworkNode block,
    string code,
    string type,
    string orientation
  ) {
    TestBlocks.Configure(
      block,
      code,
      _id++,
      ("type", type),
      ("orientation", orientation)
    );
    block.SetNetworkTypeForTest(type);
    block.ApplyOrientationForTest(orientation);
  }

  private static BlockCastIronShaft ShaftBlock(string orientation) {
    var block = new BlockCastIronShaft();
    Configure(
      block,
      $"iiex:mpenergy-shaft-main-{orientation}",
      "shaft",
      orientation
    );
    return block;
  }

  // A bevel on an ns run with a branch gear east, its ends and its branch shaft placed; the helve ring cell is the
  // branch's, so the run past the branch is the helve's.
  private static (
    TestWorld World,
    BlockEntityBellyHelve Helve,
    BlockEntityCastIronBevel Bevel
  ) HelveScene(BlockFacing through) {
    var world = new TestWorld();
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    BlockBellyHelve block = TestBlocks.Configure(
      new BlockBellyHelve(),
      "iiex:forming-bellyhelve-n",
      1,
      ("type", "bellyhelve"),
      ("orientation", "n")
    );
    var helve = new BlockEntityBellyHelve();
    world.Place(Principal, block, helve);
    BlockPos ringPos = block.RingCell(Principal);
    BlockPos bevelPos = ringPos.WestCopy();
    var ring = new BlockEntityStructureFiller { Principal = Principal };
    var member = new RingMember(ring) { NetworkSystem = world.Networks };
    ring.Behaviors.Add(member);
    world.Place(
      ringPos,
      TestBlocks.Configure(new Block(), "iiex:bellyhelvering", 702),
      ring
    );

    var bevelBlock = new BlockCastIronBevel();
    Configure(bevelBlock, "iiex:mpenergy-bevel-ns", "bevel", "ns");
    world.RegisterItem("iiex:bevelgear");
    world.RegisterItem("iiex:metalbit-castiron");
    var bevel = new BlockEntityCastIronBevel {
      Block = bevelBlock,
      Orientation = "ns",
    };
    world.Place(bevelPos, bevelBlock, bevel);
    world.Attach(bevel);
    bevel.SetThroughEnd(through);
    bevel.SetBranchGear(BlockFacing.EAST, true);
    world.Place(
      bevelPos.NorthCopy(),
      ShaftBlock("ns"),
      new BlockEntityCastIronShaft()
    );
    world.Place(
      bevelPos.SouthCopy(),
      ShaftBlock("ns"),
      new BlockEntityCastIronShaft()
    );
    world.Initialize(helve);
    RccFake.Plant(helve, 6, 7);
    foreach (
      BlockPos pos in new[]
      {
        ringPos,
        bevelPos,
        bevelPos.NorthCopy(),
        bevelPos.SouthCopy(),
      }
    )
      world.AddNode(pos, "mpshaft");
    return (world, helve, bevel);
  }

  private sealed class RingMember : BEBehaviorBellyHelveRing {
    public RingMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      Connectors = [BlockFacing.WEST, BlockFacing.EAST];
    }
  }

  private static void Tick(TestWorld world, BlockPos at, int times) {
    for (int i = 0; i < times; i++)
      ((MpShaftNetwork)world.NetworkAt(at)!).OnTick(
        world.Accessor,
        0.05f,
        world.Networks
      );
  }

  private static void Turn(TestWorld world, BlockPos north, float speed) {
    Tick(world, north, 5);
    for (int i = 0; i < 12; i++) {
      var net = (MpShaftNetwork)world.NetworkAt(north)!;
      net.FailureOverride = true;
      int node = net.Store.IndexOf(NodeKey.Centre(north));
      net.Store.Mix(
        net.Store.GroupOf(node),
        1e9f,
        speed / net.Store.RatioOf(node)
      );
      Tick(world, north, 1);
    }
  }

  // The helve's reading of a main turned at 2 rad/s past a branch with the through gear at the end given.
  private static float HelveReads(BlockFacing through) {
    var (world, helve, bevel) = HelveScene(through);
    using (world) {
      BlockPos ringPos = ((BlockBellyHelve)helve.Block).RingCell(Principal);
      Turn(world, ringPos.WestCopy().NorthCopy(), 2f);
      return helve.WorkingSpeedRadS;
    }
  }

  // Fails when a belly helve past a branch reads the run the same way whichever end holds the through gear (mutant: the bevel's SenseAt answers 1 on every face).
  [Fact]
  public void A_helve_past_a_branch_reads_the_run_against_it_with_the_through_gear_at_the_other_end() {
    float south = HelveReads(BlockFacing.SOUTH);
    float north = HelveReads(BlockFacing.NORTH);

    Assert.NotEqual(0f, south);
    Assert.Equal(-south, north, 2);
  }
}

/// <summary>What the bevel draws in the loaded game: the angle the branch shaft's turning parts show for a main run
/// at the same speed, with the through gear at each end.</summary>
[Collection(ItemViewsCollection.Name)]
public class BevelTurningDrawnTests : IClassFixture<AxleWallWorld> {
  public BevelTurningDrawnTests(AxleWallWorld shared) {
    this.shared = shared;
    ReflectionHelpers.SetStaticField(
      typeof(RoomRegistry),
      "blockAccessor",
      null
    );
    foreach (
      Block block in World.World.Blocks.Where(b =>
        b?.Code?.ToString().StartsWith("iiex:mpenergy-bevel") == true
      )
    )
      block.OnLoadedNative(World.Api);
  }

  private readonly AxleWallWorld shared;

  private TestWorld World => shared.World;

  private static int _row;

  private static BlockPos Origin() {
    int row = System.Threading.Interlocked.Increment(ref _row);
    return new BlockPos(100 + row * 12, 100, 500);
  }

  private void Set(string code, BlockPos pos) =>
    World.Accessor.SetBlock(
      World.World.GetBlock(new AssetLocation(code)).BlockId,
      pos
    );

  // The unwrapped angle (rad) the east branch shaft's turning parts show after a main of the through gear's end is
  // turned at 2 rad/s and published to the client.
  private double BranchAngle(BlockFacing through) {
    BlockPos origin = Origin();
    BlockPos north = origin.NorthCopy();
    BlockPos east = origin.EastCopy();
    Set("iiex:mpenergy-bevel-ns", origin);
    Set("iiex:mpenergy-shaft-main-ns", north);
    Set("iiex:mpenergy-shaft-main-ns", origin.SouthCopy());
    Set("iiex:mpenergy-shaft-main-we", east);
    var bevel = (BlockEntityCastIronBevel)World.GetBlockEntity(origin)!;
    bevel.SetThroughEnd(through);
    bevel.SetBranchGear(BlockFacing.EAST, true);
    var net = new MpShaftNetwork(World.Networks) { FailureOverride = true };
    foreach (BlockPos pos in new[] { origin, north, origin.SouthCopy(), east }) {
      net.Nodes.Add(pos);
      net.NodeKeys.Add(NodeKey.Centre(pos));
    }
    net.OnTick(World.Accessor, 0.05f, World.Networks);
    int node = net.Store.IndexOf(NodeKey.Centre(north));
    net.Store.Mix(net.Store.GroupOf(node), 1e9f, 2f / net.Store.RatioOf(node));
    MpRunAngles.SetServerSend(p =>
      MpRunAngles.For(World.ClientApi).Receive(p, 0)
    );
    try {
      for (int i = 0; i < 6; i++)
        net.OnTick(World.Accessor, 0.05f, World.Networks);
      ClientTwin twin = ClientTwin.Stand(
        World,
        (BlockEntityCastIronShaft)World.GetBlockEntity(east)!
      )[0];
      for (int i = 0; i < 12; i++)
        net.OnTick(World.Accessor, 0.05f, World.Networks);
      return twin.Twin.GetBehavior<BEBehaviorTurningParts>()!.NodeAngle(0);
    } finally {
      MpRunAngles.SetServerSend(null);
    }
  }

  // Fails when the branch shaft is drawn turning the same way with the through gear at either end (mutant: the bevel's SenseAt answers 1 on every face).
  [Fact]
  public void The_branch_shaft_is_drawn_turning_the_other_way_with_the_through_gear_at_the_other_end() {
    double south = BranchAngle(BlockFacing.SOUTH);
    double north = BranchAngle(BlockFacing.NORTH);

    Assert.NotEqual(0d, south);
    Assert.Equal(-south, north, 2);
  }

  // Fails when a bevel keeps drawing the hanger it had before a neighbour changed (mutant: BlockCastIronBevel.OnNeighbourBlockChange does not call ApplyTurning).
  [Fact]
  public void A_neighbour_change_refreshes_the_turning_parts_on_the_client() {
    BlockPos origin = Origin();
    Set("iiex:mpenergy-bevel-ns", origin);
    var bevel = (BlockEntityCastIronBevel)World.GetBlockEntity(origin)!;
    bevel.SetThroughEnd(BlockFacing.NORTH);
    bevel.SetBranchGear(BlockFacing.EAST, true);
    ClientTwin twin = ClientTwin.Stand(World, bevel)[0];
    var turning = twin.Twin.GetBehavior<BEBehaviorTurningParts>()!;
    string before = Drawn(turning.Parts);

    Set("game:rock-granite", origin.UpCopy());
    var client = (BlockEntityCastIronBevel)twin.Twin;
    World
      .ClientApi.World.BlockAccessor.GetBlock(origin)
      .OnNeighbourBlockChange(World.ClientApi.World, origin, origin.UpCopy());

    List<TurningPart> expected = BevelJunction.TurningParts(
      client.Plan()!,
      "ns",
      true
    );
    Assert.NotEqual(before, Drawn(expected));
    Assert.Equal(Drawn(expected), Drawn(turning.Parts));
  }

  private static string Drawn(IEnumerable<TurningPart> parts) =>
    string.Join(";", parts.Select(p => string.Join(",", p.Elements)));
}

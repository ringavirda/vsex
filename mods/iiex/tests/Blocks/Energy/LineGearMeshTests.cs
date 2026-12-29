using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the mesh of line gears on parallel shafts: the speed each partner turns at, the partners a wheel finds, the jam probe and the phase the wheels are drawn in.</summary>
public class LineGearMeshTests {
  private sealed class DrivenShaft : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float DriveTorque(float speed) => 1000f;
  }

  private sealed class Rig {
    public TestWorld World { get; } = new();

    public Rig() {
      World.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
      int id = 100;
      foreach (int wheel in new[] { 16, 21, 11 }) {
        var block = new BlockCastIronLineGearShaft();
        TestBlocks.Configure(
          block,
          $"iiex:mpenergy-shaft-linegear{wheel}-ns",
          id++,
          ("type", "shaft"),
          ("fit", "linegear" + wheel),
          ("orientation", "ns")
        );
        block.EntityClass = "iiex.CastIronShaft";
        block.Shape = new CompositeShape {
          Base = new AssetLocation("block/basic/cube"),
        };
        block.SetNetworkTypeForTest("shaft");
        block.ApplyOrientationForTest("ns");
        World.Register(block);
      }
    }

    public BlockCastIronLineGearShaft Block(int wheel) =>
      (BlockCastIronLineGearShaft)
        World.World.GetBlock(
          new AssetLocation($"iiex:mpenergy-shaft-linegear{wheel}-ns")
        );

    public BEBehaviorLineGear Place(
      BlockPos pos,
      int wheel,
      BlockEntityCastIronShaft? be = null
    ) {
      be ??= new BlockEntityCastIronShaft();
      var gear = new BEBehaviorLineGear(be);
      be.Behaviors.Add(new BEBehaviorMpMesh(be));
      be.Behaviors.Add(gear);
      World.Place(pos, Block(wheel), be);
      World.Initialize(be);
      World.AddNode(pos, "mpshaft");
      return gear;
    }

    public float SpeedAt(BlockPos pos) {
      var run = (MpShaftNetwork)World.NetworkAt(pos)!;
      return run.Store.NodeSpeed(run.Store.IndexOf(NodeKey.Centre(pos)));
    }

    /// <summary>True while the run holds the node at <paramref name="pos"/> in a jammed group.</summary>
    public bool JammedAt(BlockPos pos) {
      var run = (MpShaftNetwork)World.NetworkAt(pos)!;
      return run.Store.Jammed(
        run.Store.GroupOf(run.Store.IndexOf(NodeKey.Centre(pos)))
      );
    }

    public void Tick(BlockPos pos, int steps) {
      for (int i = 0; i < steps; i++)
        ((MpShaftNetwork)World.NetworkAt(pos)!).OnTick(
          World.Accessor,
          0.2f,
          World.Networks
        );
    }
  }

  private static readonly BlockPos A = new(10, 10, 10);
  private static readonly BlockPos B = new(11, 10, 10);

  // Fails when a mesh turns the partner the same way (mutant: MpMesh.Sign answers 1).
  [Fact]
  public void An_l16_pair_turns_the_far_shaft_the_other_way_at_the_same_speed() {
    var rig = new Rig();
    rig.Place(B, 16);
    var near = rig.Place(A, 16, new DrivenShaft());
    near.Mesh();
    rig.Tick(A, 20);

    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));
    Assert.True(rig.SpeedAt(A) > 5f);
    Assert.Equal(-rig.SpeedAt(A), rig.SpeedAt(B), 3);
  }

  // Fails when the tooth counts are read the wrong way round (mutant: BEBehaviorLineGear.Mesh swaps the two tooth counts).
  [Fact]
  public void An_l21_drives_its_l11_at_twice_its_speed_the_other_way() {
    var rig = new Rig();
    rig.Place(B, 11);
    var near = rig.Place(A, 21, new DrivenShaft());
    near.Mesh();
    rig.Tick(A, 20);

    Assert.True(rig.SpeedAt(A) > 1f);
    Assert.Equal(-2f * rig.SpeedAt(A), rig.SpeedAt(B), 3);
  }

  // Fails when the partner holds a mesh back to the wheel that fitted it as well as the wheel's own (mutant: BEBehaviorLineGear.Mesh does nothing).
  [Fact]
  public void A_mesh_is_held_by_the_wheel_fitted_second_and_recorded_by_the_first() {
    var rig = new Rig();
    var far = rig.Place(B, 16);
    var near = rig.Place(A, 16);
    near.Mesh();

    BEBehaviorMpMesh held = near.Blockentity.GetBehavior<BEBehaviorMpMesh>()!;
    BEBehaviorMpMesh recorded =
      far.Blockentity.GetBehavior<BEBehaviorMpMesh>()!;
    Assert.Single(held.Links);
    Assert.Empty(recorded.Links);
    Assert.Single(recorded.Meshes);
    Assert.Equal(B, Assert.Single(near.Partners));
  }

  // Fails when a wheel meshes with a wheel of the wrong pitch (mutant: LineGearFit.Partners drops the partner wheel test).
  [Theory]
  [InlineData(16, 21)]
  [InlineData(21, 16)]
  [InlineData(16, 11)]
  [InlineData(21, 21)]
  [InlineData(11, 11)]
  public void Wheels_whose_pitch_does_not_sum_to_a_cell_idle(int near, int far) {
    var rig = new Rig();
    rig.Place(B, far);
    var gear = rig.Place(A, near, new DrivenShaft());
    gear.Mesh();
    rig.Tick(A, 20);

    Assert.Empty(gear.Partners);
    Assert.Empty(gear.Blockentity.GetBehavior<BEBehaviorMpMesh>()!.Meshes);
    rig.Tick(B, 1);
    Assert.Equal(0f, rig.SpeedAt(B));
  }

  // Fails when a wheel between two partners meshes with one only (mutant: BEBehaviorLineGear.Mesh stops at the first partner).
  [Fact]
  public void A_wheel_between_two_partners_is_an_idler() {
    var rig = new Rig();
    var ends = new[] { A, A.AddCopy(2, 0, 0) };
    foreach (BlockPos end in ends)
      rig.Place(end, 16);
    BlockPos middle = A.AddCopy(1, 0, 0);
    var idler = rig.Place(middle, 16);
    idler.Mesh();
    rig.Tick(A, 1);

    Assert.Equal(2, idler.Partners.Count);
    Assert.Equal(
      2,
      idler.Blockentity.GetBehavior<BEBehaviorMpMesh>()!.Links.Count()
    );
    Assert.Same(rig.World.NetworkAt(ends[0]), rig.World.NetworkAt(ends[1]));
  }

  // Fails when a wheel fitted beside a wheel that already meshes is left idle (mutant: BEBehaviorLineGear.Mesh skips a partner that holds a mesh).
  [Fact]
  public void Four_wheels_in_a_row_all_mesh_and_turn_each_the_other_way() {
    var rig = new Rig();
    BlockPos[] row = [A, B, A.AddCopy(2, 0, 0), A.AddCopy(3, 0, 0)];
    rig.Place(row[0], 16, new DrivenShaft());
    foreach (BlockPos cell in row.Skip(1))
      rig.Place(cell, 16).Mesh();
    rig.Tick(A, 20);

    Assert.True(rig.SpeedAt(row[0]) > 5f);
    for (int i = 1; i < row.Length; i++) {
      Assert.Same(rig.World.NetworkAt(row[0]), rig.World.NetworkAt(row[i]));
      Assert.Equal(
        i % 2 == 0 ? rig.SpeedAt(row[0]) : -rig.SpeedAt(row[0]),
        rig.SpeedAt(row[i]),
        3
      );
    }
  }

  // Fails when taking the wheel off leaves the partner on the run (mutant: BEBehaviorLineGear.Unmesh does nothing).
  [Fact]
  public void Unmeshing_leaves_the_partner_alone_and_idle() {
    var rig = new Rig();
    var far = rig.Place(B, 16);
    var near = rig.Place(A, 16, new DrivenShaft());
    near.Mesh();
    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));

    near.Unmesh();
    rig.Tick(A, 20);

    Assert.NotSame(rig.World.NetworkAt(A), rig.World.NetworkAt(B));
    Assert.Empty(far.Blockentity.GetBehavior<BEBehaviorMpMesh>()!.Meshes);
    rig.Tick(B, 1);
    Assert.Equal(0f, rig.SpeedAt(B));
  }

  // A and B joined by two elbows south of them, so a mesh between them closes a ring.
  private static Rig Ring() {
    var rig = new Rig();
    rig.Place(A, 16);
    rig.Place(B, 16);
    rig.World.PlaceMemberBlock(A.AddCopy(0, 0, 1), "mpshaft", "ne", 810);
    rig.World.PlaceMemberBlock(B.AddCopy(0, 0, 1), "mpshaft", "wn", 811);
    return rig;
  }

  // Fails when the block answers no links for its own meshes (mutant: BlockCastIronLineGearShaft.LinksAt answers none).
  [Fact]
  public void The_block_lists_the_meshes_its_wheel_holds() {
    var rig = new Rig();
    rig.Place(B, 16);
    var near = rig.Place(A, 16);
    near.Mesh();

    IMpEnergyLink link = Assert.Single(
      rig.Block(16).LinksAt(rig.World.Accessor, A)
    );
    Assert.Equal(NodeKey.Centre(B), link.To);
    Assert.Empty(rig.Block(16).LinksAt(rig.World.Accessor, B));
  }

  // Fails when a mesh closing a ring of 1:1 joints leaves it turning (mutant: MpMesh.Sign answers 1; BuildJoints leaves out SetJam).
  [Fact]
  public void A_mesh_closing_a_ring_of_fixed_joints_fits_and_jams() {
    var rig = Ring();
    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));

    rig.World.GetBlockEntity(A)!.GetBehavior<BEBehaviorLineGear>()!.Mesh();
    rig.Tick(A, 3);

    Assert.Single(
      rig.World.GetBlockEntity(A)!.GetBehavior<BEBehaviorLineGear>()!.Partners
    );
    Assert.True(rig.JammedAt(A));
    Assert.True(rig.JammedAt(B));
  }

  // Fails when a mesh joining separate runs jams them (mutant: MpShaftStore.TryAddEdge checks the ratios of nodes in two groups as of one).
  [Fact]
  public void A_mesh_between_separate_runs_does_not_jam() {
    var rig = new Rig();
    rig.Place(B, 16);
    var near = rig.Place(A, 16);
    Assert.NotSame(rig.World.NetworkAt(A), rig.World.NetworkAt(B));

    near.Mesh();
    rig.Tick(A, 3);

    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));
    Assert.False(rig.JammedAt(A));
  }

  private static BlockCastIronLineGearShaft Shaft(int wheel, string orientation) {
    var block = new BlockCastIronLineGearShaft();
    TestBlocks.Configure(
      block,
      $"iiex:mpenergy-shaft-linegear{wheel}-{orientation}",
      900,
      ("type", "shaft"),
      ("fit", "linegear" + wheel),
      ("orientation", orientation)
    );
    block.Shape = new CompositeShape {
      Base = new AssetLocation("block/basic/cube"),
      rotateX = orientation == "ud" ? 90 : 0,
      rotateY = orientation == "we" ? 90 : 0,
    };
    block.ApplyOrientationForTest(orientation);
    return block;
  }

  // Fails when the parity reads one coordinate only (mutant: LineGearMesh.OddCell reads x alone for ns).
  [Theory]
  [InlineData(0, 0, false)]
  [InlineData(1, 0, true)]
  [InlineData(0, 1, true)]
  [InlineData(1, 1, false)]
  [InlineData(5, 7, false)]
  public void An_ns_wheel_in_an_odd_cell_is_drawn_half_a_tooth_turned(
    int x,
    int y,
    bool odd
  ) {
    float[] frame = LineGearMesh.Frame(Shaft(16, "ns"), new BlockPos(x, y, 3));

    float half = MathF.PI / 24f;
    Assert.Equal(odd ? MathF.Cos(half) : 1f, frame[0], 4);
    Assert.Equal(odd ? MathF.Sin(half) : 0f, frame[1], 4);
  }

  // Fails when the half tooth is read from the wrong tooth count (mutant: LineGearMesh.Frame turns by half a tooth of 24 for every wheel).
  [Theory]
  [InlineData(16, 24)]
  [InlineData(21, 32)]
  [InlineData(11, 16)]
  public void The_half_tooth_follows_the_wheels_teeth(int wheel, int teeth) {
    float[] frame = LineGearMesh.Frame(
      Shaft(wheel, "ns"),
      new BlockPos(1, 0, 0)
    );

    Assert.Equal(MathF.Sin(MathF.PI / teeth), frame[1], 4);
  }

  // Fails when a turned shaft reads the parity of the wrong plane (mutant: LineGearMesh.OddCell reads x and y for every orientation).
  [Theory]
  [InlineData("we", 5, 1, 0, true)]
  [InlineData("we", 5, 0, 1, true)]
  [InlineData("we", 6, 1, 1, false)]
  [InlineData("we", 5, 0, 0, false)]
  [InlineData("ud", 1, 5, 0, true)]
  [InlineData("ud", 0, 5, 1, true)]
  [InlineData("ud", 1, 5, 1, false)]
  [InlineData("ud", 0, 5, 0, false)]
  public void The_parity_is_read_in_the_plane_across_the_shaft(
    string orientation,
    int x,
    int y,
    int z,
    bool odd
  ) {
    var pos = new BlockPos(x, y, z);

    Assert.Equal(odd, LineGearMesh.OddCell(pos, orientation));
    float[] even = LineGearMesh.Frame(
      Shaft(16, orientation),
      new BlockPos(0, 0, 0)
    );
    float[] frame = LineGearMesh.Frame(Shaft(16, orientation), pos);
    Assert.Equal(odd, !even.SequenceEqual(frame));
  }

  // Fails when the wheel stays in the shaft's part or loses its frame (mutant: LineGearMesh.Parts keeps the wheel among the shaft's elements).
  [Fact]
  public void The_wheel_is_drawn_as_its_own_part_in_its_own_frame() {
    BlockCastIronLineGearShaft block = Shaft(16, "ns");
    var cell = new BlockPos(1, 0, 0);
    var shaft = new TurningPart(["Barrel", "Wheel", "Key"]);

    IReadOnlyList<TurningPart> parts = LineGearMesh.Parts([shaft], block, cell);

    Assert.Equal(2, parts.Count);
    Assert.Equal(["Barrel", "Key"], parts[0].Elements);
    Assert.Equal(["Wheel"], parts[1].Elements);
    Assert.Equal(0, parts[1].Slot);
    Assert.Equal(1f, parts[1].Ratio);
    Assert.Equal(1, parts[1].Sign);
    Assert.Equal(LineGearMesh.Frame(block, cell), parts[1].Frame);
  }

  // Fails when a shaft with no wheel is split (mutant: LineGearMesh.Parts splits every block).
  [Fact]
  public void A_cell_that_is_not_a_line_gear_keeps_its_parts() {
    var shaft = new TurningPart(["Barrel", "Wheel"]);
    var bare = new BlockCastIronShaft();

    IReadOnlyList<TurningPart> parts = LineGearMesh.Parts(
      [shaft],
      bare,
      new BlockPos(0, 0, 0)
    );

    Assert.Same(shaft, Assert.Single(parts));
  }

  // Fails when a shape that draws everything is split (mutant: LineGearMesh.Parts drops the whole-shape guard).
  [Fact]
  public void A_part_drawing_the_whole_shape_is_left_whole() {
    var whole = new TurningPart(["*"]);

    IReadOnlyList<TurningPart> parts = LineGearMesh.Parts(
      [whole],
      Shaft(16, "ns"),
      new BlockPos(1, 0, 0)
    );

    Assert.Same(whole, Assert.Single(parts));
  }

  // Fails when the ratings are not a tenth of the ultimate or the wrong pair's (mutant: LineGearMesh.PairUltimateNm answers the L21 value for an L16).
  [Theory]
  [InlineData(16, 16, 131000f, 13100f)]
  [InlineData(21, 11, 175000f, 8750f)]
  [InlineData(11, 21, 87500f, 17500f)]
  public void A_mesh_rates_the_pair_at_the_ends_it_runs_between(
    int wheel,
    int partner,
    float ultimate,
    float rating
  ) {
    Assert.Equal(ultimate, LineGearMesh.UltimateNm(wheel, partner));
    Assert.Equal(rating, LineGearMesh.RatingNm(wheel, partner), 1);
  }

  // Fails when the numbers follow the holder instead of the pair (mutant: RatingNm(wheel, partner) ignores the partner).
  [Fact]
  public void Either_holder_gives_the_same_load_at_the_smaller_wheel() {
    float fromBig = LineGearMesh.RatingNm(21, 11);
    float fromSmall =
      LineGearMesh.RatingNm(11, 21)
      * LineGearMesh.Teeth(11)
      / LineGearMesh.Teeth(21);

    Assert.Equal(fromBig, fromSmall, 1);
  }
}

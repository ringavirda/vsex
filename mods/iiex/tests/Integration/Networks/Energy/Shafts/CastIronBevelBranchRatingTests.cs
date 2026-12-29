using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A bevel's geared face is held to its own rating, strains apart from the main axis and strips the gear at strain 1.</summary>
public class CastIronBevelBranchRatingTests {
  private sealed class Driven : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float Torque { get; set; }

    public float DriveTorque(float speed) => Torque;
  }

  private sealed class Loaded : BlockEntityCastIronShaft, IMpEnergyConsumer {
    public float Torque { get; set; }

    public float LoadTorque(float speed) => Torque;
  }

  private static int _id = 700;

  private static BlockCastIronShaft ConfiguredShaft(
    string code,
    string type,
    string orientation
  ) {
    var block = new BlockCastIronShaft();
    Configure(block, code, type, orientation);
    return block;
  }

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

  private sealed class Scene {
    public TestWorld World = new();
    public MpShaftNetwork Net = null!;
    public BlockEntityCastIronBevel Bevel = null!;
    public BlockCastIronShaft Shaft = null!;
    public Item Gear = null!;
    public readonly BlockPos Origin = new(0, 0, 0);
  }

  // A bevel on an ns run at the origin: the drive to its north, a through load to its south and a branch load to its
  // east. The joints are the ones the network's gather builds from the placed cells.
  private static Scene Row(float drive, float branch, float through) {
    var s = new Scene();
    var w = s.World;
    w.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    s.Shaft = ConfiguredShaft("iiex:mpenergy-shaft-main-ns", "shaft", "ns");
    s.Shaft.EntityClass = "BlockEntityCastIronShaft";
    w.Register(s.Shaft);
    w.RegisterBlockEntityFactory(
      "BlockEntityCastIronShaft",
      () => new BlockEntityCastIronShaft()
    );
    var bevelBlock = new BlockCastIronBevel();
    Configure(bevelBlock, "iiex:mpenergy-bevel-ns", "bevel", "ns");
    bevelBlock.EntityClass = "BlockEntityCastIronBevel";
    w.Register(bevelBlock);
    w.RegisterBlockEntityFactory(
      "BlockEntityCastIronBevel",
      () => new BlockEntityCastIronBevel()
    );
    s.Gear = w.RegisterItem("iiex:bevelgear");
    w.RegisterItem("iiex:metalbit-castiron");

    s.Bevel = new BlockEntityCastIronBevel {
      Block = bevelBlock,
      Orientation = "ns",
    };
    w.Place(s.Origin, bevelBlock, s.Bevel);
    w.Attach(s.Bevel);
    s.Bevel.SetThroughEnd(BlockFacing.SOUTH);
    s.Bevel.SetBranchGear(BlockFacing.EAST, true);
    var cells = new (
      BlockFacing Face,
      string Orientation,
      BlockEntityCastIronShaft Be
    )[]
    {
      (BlockFacing.NORTH, "ns", new Driven { Torque = drive }),
      (BlockFacing.SOUTH, "ns", new Loaded { Torque = through }),
      (BlockFacing.EAST, "we", new Loaded { Torque = branch }),
    };
    foreach (var (face, orientation, be) in cells) {
      var block = ConfiguredShaft(
        $"iiex:mpenergy-shaft-main-{orientation}",
        "shaft",
        orientation
      );
      w.Place(s.Origin.AddCopy(face), block, be);
    }
    s.Net = new MpShaftNetwork(w.Networks) { FailureOverride = true };
    foreach (
      BlockPos pos in new[] { s.Origin }.Concat(
        cells.Select(c => s.Origin.AddCopy(c.Face))
      )
    ) {
      s.Net.Nodes.Add(pos);
      s.Net.NodeKeys.Add(NodeKey.Centre(pos));
    }
    s.Net.OnTick(w.Accessor, 0.2f, w.Networks);
    return s;
  }

  private static void Tick(Scene s, double hours) {
    s.World.AdvanceHours(hours);
    s.Net.OnTick(s.World.Accessor, 0.2f, s.World.Networks);
  }

  // Fails when the geared face answers the shaft's rating (mutant: RatingAcross returns RatingNm).
  [Fact]
  public void The_geared_face_answers_4100_and_the_main_axis_17000() {
    var s = Row(0f, 0f, 0f);

    Assert.Equal(4100f, s.Bevel.RatingAcross(BlockFacing.EAST));
    Assert.Equal(17000f, s.Bevel.RatingAcross(BlockFacing.NORTH));
    Assert.Equal(17000f, s.Bevel.RatingNm);
  }

  // Fails when a branch past its own rating is held to the main axis's (mutant: the geared face answers 17 000).
  [Fact]
  public void A_branch_at_4_2_kNm_strips_and_the_main_runs_on() {
    var s = Row(4400f, 4400f, 0f);

    Tick(s, 0.5);
    Assert.IsType<BlockCastIronBevel>(s.World.GetBlock(s.Origin));
    Assert.True(s.Bevel.MeshStrain(BlockFacing.EAST) > 0f);
    Tick(s, 100);

    Assert.IsType<BlockCastIronBevel>(s.World.GetBlock(s.Origin));
    Assert.Empty(s.Bevel.BranchGears);
    Assert.Equal(BlockFacing.SOUTH, s.Bevel.ThroughEnd);
    Assert.Equal(0f, s.Bevel.MeshStrain(BlockFacing.EAST));
    Assert.Equal(0f, s.Bevel.Strain);
  }

  // Fails when the cell's rating answers for the main axis at the geared face's value (mutant: RatingNm answers 4 100).
  [Fact]
  public void A_through_main_at_10_kNm_past_a_light_branch_takes_no_set() {
    var s = Row(10500f, 500f, 10000f);

    Tick(s, 5);
    Tick(s, 5);

    Assert.Equal(0f, s.Bevel.Strain);
    Assert.Equal(0f, s.Bevel.MeshStrain(BlockFacing.EAST));
    Assert.IsType<BlockCastIronBevel>(s.World.GetBlock(s.Origin));
  }

  // Fails when the strip drops other than two bits (mutant: Strip drops one bit).
  [Fact]
  public void A_strip_drops_two_bits() {
    var s = Row(4400f, 4400f, 0f);
    s.Bevel.Strip(BlockFacing.EAST);

    Assert.Equal(
      new[] { 2 },
      s.World.Spawns.Where(x =>
          x.Stack.Collectible.Code.Path == "metalbit-castiron"
        )
        .Select(x => x.Stack.StackSize)
    );
  }

  // Fails when a strip swaps the bevel, takes the through gear or the other branch with it, or leaves the face's strain (mutant: Strip clears every branch gear; or Strip skips the strain reset).
  [Fact]
  public void A_strip_takes_only_its_own_gear_and_strain_and_swaps_nothing() {
    var s = Row(0f, 0f, 0f);
    s.Bevel.SetBranchGear(BlockFacing.WEST, true);
    s.Bevel.SetMeshStrain(BlockFacing.EAST, 0.9f);
    s.Bevel.SetMeshStrain(BlockFacing.WEST, 0.3f);
    var block = s.World.GetBlock(s.Origin);

    s.Bevel.Strip(BlockFacing.EAST);

    Assert.Same(block, s.World.GetBlock(s.Origin));
    Assert.Same(s.Bevel, s.World.GetBlockEntity(s.Origin));
    Assert.Equal(BlockFacing.SOUTH, s.Bevel.ThroughEnd);
    Assert.Equal([BlockFacing.WEST], s.Bevel.BranchGears);
    Assert.Equal(0f, s.Bevel.MeshStrain(BlockFacing.EAST));
    Assert.Equal(0.3f, s.Bevel.MeshStrain(BlockFacing.WEST));
  }

  // Fails when a strip of a face with no branch gear spends bits or changes the gears (mutant: Strip's IsBranchFace guard removed).
  [Fact]
  public void A_strip_of_a_face_with_no_branch_gear_does_nothing() {
    var s = Row(0f, 0f, 0f);

    s.Bevel.Strip(BlockFacing.WEST);
    s.Bevel.Strip(BlockFacing.SOUTH);

    Assert.Equal(BlockFacing.SOUTH, s.Bevel.ThroughEnd);
    Assert.Equal([BlockFacing.EAST], s.Bevel.BranchGears);
    Assert.Empty(s.World.Spawns);
  }

  // Fails when only the first branch face's strain is shown (mutant: BranchGears.Take(1) back in BlockEntityCastIronBevel.GetBlockInfo).
  [Fact]
  public void A_strained_second_branch_shows_its_strain() {
    var s = Row(0f, 0f, 0f);
    s.Bevel.SetBranchGear(BlockFacing.WEST, true);
    s.Bevel.SetMeshStrain(s.Bevel.BranchGears.Last(), 0.3f);
    var text = new System.Text.StringBuilder();

    s.Bevel.GetBlockInfo(null!, text);

    Assert.Contains("bevel-strain", text.ToString());
  }

  // Fails when the through gear's strain is left out of the info (mutant: BlockEntityCastIronBevel.GetBlockInfo reads the branch faces alone).
  [Fact]
  public void A_strained_through_gear_shows_its_strain() {
    var s = Row(0f, 0f, 0f);
    s.Bevel.SetMeshStrain(s.Bevel.ThroughEnd!, 0.3f);
    var text = new System.Text.StringBuilder();

    s.Bevel.GetBlockInfo(null!, text);

    Assert.Contains("bevel-strain", text.ToString());
  }

  // Fails when a plain shaft shows no strain, or shows it at none (mutant: the Strain > 0 test dropped or inverted in BlockEntityCastIronShaft.GetBlockInfo).
  [Fact]
  public void A_plain_shafts_strain_line_shows_only_above_zero() {
    var s = Row(0f, 0f, 0f);
    var strained = new BlockEntityCastIronShaft { Strain = 0.3f };
    var sound = new BlockEntityCastIronShaft();
    s.World.Place(new BlockPos(9, 0, 0), s.Shaft, strained);
    s.World.Place(new BlockPos(10, 0, 0), s.Shaft, sound);
    var strainedText = new System.Text.StringBuilder();
    var soundText = new System.Text.StringBuilder();

    strained.GetBlockInfo(null!, strainedText);
    sound.GetBlockInfo(null!, soundText);

    Assert.Contains("shaft-strain", strainedText.ToString());
    Assert.DoesNotContain("shaft-strain", soundText.ToString());
  }

  // Fails when the face's strain is not saved (mutant: ToTreeAttributes skips meshStrain).
  [Fact]
  public void The_mesh_strain_survives_a_save() {
    var s = Row(0f, 0f, 0f);
    s.Bevel.SetMeshStrain(BlockFacing.EAST, 0.4f);
    var tree = new TreeAttribute();
    s.Bevel.ToTreeAttributes(tree);

    var loaded = new BlockEntityCastIronBevel();
    s.World.Place(new BlockPos(9, 0, 0), s.Bevel.Block, loaded);
    loaded.FromTreeAttributes(tree, s.World.World);

    Assert.Equal(0.4f, loaded.MeshStrain(BlockFacing.EAST));
    Assert.Equal(0f, loaded.MeshStrain(BlockFacing.WEST));
    Assert.Equal(0f, loaded.MeshStrain(BlockFacing.NORTH));
  }
}

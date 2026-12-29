using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Assembling;
using ExpandedLib.Industry;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins what a line gear mesh does past its rating: the strain it takes, the wheel that strips and what the stripped cell keeps and gives.</summary>
public class LineGearStripTests {
  private sealed class Driven : BlockEntityCastIronShaft, IMpEnergyProducer {
    public float Torque { get; set; }

    public float DriveTorque(float speed) => Torque;
  }

  private sealed class Loaded : BlockEntityCastIronShaft, IMpEnergyConsumer {
    public float Torque { get; set; }

    public float LoadTorque(float speed) => Torque;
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
      var bare = new BlockCastIronShaft();
      TestBlocks.Configure(
        bare,
        "iiex:mpenergy-shaft-main-ns",
        id++,
        ("type", "shaft"),
        ("orientation", "ns")
      );
      bare.EntityClass = "iiex.CastIronShaft";
      bare.SetNetworkTypeForTest("shaft");
      bare.ApplyOrientationForTest("ns");
      World.Register(bare);
      World.RegisterItem("iiex:metalbit-castiron");
      World.RegisterItem("iiex:shaftkey");
    }

    public Block Block(int wheel) =>
      World.World.GetBlock(
        new AssetLocation($"iiex:mpenergy-shaft-linegear{wheel}-ns")
      );

    public BEBehaviorLineGear Place(
      BlockPos pos,
      int wheel,
      BlockEntityCastIronShaft be
    ) {
      var gear = new BEBehaviorLineGear(be);
      be.Behaviors.Add(new BEBehaviorMpMesh(be));
      be.Behaviors.Add(gear);
      World.Place(pos, Block(wheel), be);
      World.Initialize(be);
      World.AddNode(pos, "mpshaft");
      return gear;
    }

    public MpShaftNetwork Net(BlockPos pos) =>
      (MpShaftNetwork)World.NetworkAt(pos)!;

    public void Tick(BlockPos pos, double hours, int steps = 1) {
      Net(pos).FailureOverride = true;
      for (int i = 0; i < steps; i++) {
        World.AdvanceHours(hours / steps);
        Net(pos).OnTick(World.Accessor, 0.2f, World.Networks);
      }
    }

    public float Speed(BlockPos pos) =>
      Net(pos).Store.NodeSpeed(Net(pos).Store.IndexOf(NodeKey.Centre(pos)));

    public string CodeAt(BlockPos pos) =>
      World.World.BlockAccessor.GetBlock(pos).Code.Path;
  }

  private static readonly BlockPos A = new(10, 10, 10);
  private static readonly BlockPos B = new(11, 10, 10);

  // Wheels near and far, the drive at one and the load at the other; the mesh is held by the wheel fitted second.
  private static Rig Pair(
    int nearWheel,
    int farWheel,
    float driveNm,
    float loadNm,
    bool driveAtNear = true
  ) {
    var rig = new Rig();
    BlockEntityCastIronShaft far = driveAtNear
      ? new Loaded { Torque = loadNm }
      : new Driven { Torque = driveNm };
    BlockEntityCastIronShaft near = driveAtNear
      ? new Driven { Torque = driveNm }
      : new Loaded { Torque = loadNm };
    rig.Place(B, farWheel, far);
    rig.Place(A, nearWheel, near).Mesh();
    return rig;
  }

  private static float Strain(Rig rig, BlockPos holder) =>
    rig
      .World.World.BlockAccessor.GetBlockEntity(holder)
      .GetBehavior<BEBehaviorMpMesh>()!
      .Meshes.Max(m => m.Strain);

  // Fails when the wheel that strips is the L21 (mutant: LineGearMesh.Lost answers the L21's cell).
  [Fact]
  public void At_twice_its_rating_an_l11_strips_after_the_strain_time_and_the_l21_stays() {
    Rig rig = Pair(21, 11, 36000f, 17500f);

    rig.Tick(A, IndustryValues.MpStrainTauHours / 2, 5);
    Assert.Equal("mpenergy-shaft-linegear11-ns", rig.CodeAt(B));
    Assert.InRange(Strain(rig, A), 0.1f, 0.9f);

    rig.Tick(A, IndustryValues.MpStrainTauHours * 2, 10);

    Assert.Equal("mpenergy-shaft-main-ns", rig.CodeAt(B));
    Assert.Equal("mpenergy-shaft-linegear21-ns", rig.CodeAt(A));
  }

  // Fails when the load a mesh carries is read against the wrong end's rating (mutant: LineGearMesh.RatingNm answers the holder's own teeth for the output).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_strain_rate_is_the_same_whichever_wheel_holds_the_mesh(
    bool l21Holds
  ) {
    var rig = new Rig();
    var drive = new Driven { Torque = 36000f };
    var load = new Loaded { Torque = 17500f };
    rig.Place(B, l21Holds ? 11 : 21, l21Holds ? load : drive);
    rig.Place(A, l21Holds ? 21 : 11, l21Holds ? drive : load).Mesh();

    rig.Tick(A, IndustryValues.MpStrainTauHours / 10, 5);

    Assert.InRange(Strain(rig, A), 0.07f, 0.13f);
  }

  // Fails when the wheel that strips is the holder of the mesh, not the one driven (mutant: LineGearMesh.Lost answers the mesh's holder in an L16 pair).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_l16_pair_strips_the_driven_wheel_driven_from_either_side(
    bool driveAtNear
  ) {
    Rig rig = Pair(16, 16, 40000f, 26200f, driveAtNear);

    rig.Tick(A, IndustryValues.MpStrainTauHours * 2, 10);

    BlockPos driven = driveAtNear ? B : A;
    BlockPos driver = driveAtNear ? A : B;
    Assert.Equal("mpenergy-shaft-main-ns", rig.CodeAt(driven));
    Assert.Equal("mpenergy-shaft-linegear16-ns", rig.CodeAt(driver));
  }

  // Fails when a mesh at ten times its rating waits out the strain time (mutant: MpMesh.CapNm answers the rating).
  [Fact]
  public void At_ten_times_its_rating_the_mesh_strips_in_one_step() {
    Rig rig = Pair(16, 16, 145000f, 140000f);

    rig.Tick(A, 0.001);

    Assert.Equal("mpenergy-shaft-main-ns", rig.CodeAt(B));
  }

  // Fails when a strip drops other than two bits (mutant: Strip drops one bit).
  [Fact]
  public void A_strip_drops_two_cast_iron_bits() {
    Rig rig = Pair(16, 16, 40000f, 26200f);

    rig.Tick(A, IndustryValues.MpStrainTauHours * 2, 10);

    Assert.Equal(
      [2],
      rig.World.Spawns.Where(x =>
          x.Stack.Collectible.Code.Path == "metalbit-castiron"
        )
        .Select(x => x.Stack.StackSize)
    );
  }

  // Fails when the stripped wheel's key is kept in the cell's record (mutant: Strip skips KeepGearKeys).
  [Fact]
  public void A_strip_loses_the_key_of_its_fit() {
    var rig = new Rig();
    var be = new Loaded { Torque = 26200f };
    var record = new BEBehaviorAssembled(be);
    be.Behaviors.Add(record);
    rig.Place(B, 16, be);
    rig.Place(A, 16, new Driven { Torque = 40000f }).Mesh();
    record.Joint = new ItemStack(
      rig.World.World.GetItem(new AssetLocation("iiex:shaftkey")),
      2
    );

    rig.Tick(A, IndustryValues.MpStrainTauHours * 2, 10);

    Assert.Equal(1, record.Joint?.StackSize);
  }

  // Fails when the info line shows at no strain or not at all (mutant: the strain test in BEBehaviorLineGear.GetBlockInfo dropped).
  [Fact]
  public void The_strain_line_shows_only_once_the_mesh_has_strain() {
    Rig rig = Pair(16, 16, 0f, 0f);
    BEBehaviorLineGear gear = rig
      .World.World.BlockAccessor.GetBlockEntity(A)
      .GetBehavior<BEBehaviorLineGear>()!;
    var calm = new StringBuilder();
    var worn = new StringBuilder();

    gear.GetBlockInfo(null!, calm);
    gear.Blockentity.GetBehavior<BEBehaviorMpMesh>()!.Meshes[0].Strain = 0.4f;
    gear.GetBlockInfo(null!, worn);

    Assert.DoesNotContain("linegear-strain", calm.ToString());
    Assert.Contains("linegear-strain", worn.ToString());
  }

  // Fails when the info leaves out the drag the meshes put on the driving line, shows it with no mesh or at none, or
  // shows it unrounded (mutant: the drag line of BEBehaviorLineGear.GetBlockInfo dropped).
  [Theory]
  [InlineData(0f, false)]
  [InlineData(3970f, true)]
  public void The_drag_line_shows_the_load_the_meshes_put_on_the_driving_line(
    float dragNm,
    bool shown
  ) {
    Rig rig = Pair(21, 11, 0f, 0f);
    BEBehaviorLineGear gear = rig
      .World.World.BlockAccessor.GetBlockEntity(A)
      .GetBehavior<BEBehaviorLineGear>()!;
    var tree = new TreeAttribute();
    gear.ToTreeAttributes(tree);
    tree.SetFloat("lineGearDragNm", dragNm);
    gear.FromTreeAttributes(tree, rig.World.World);

    string info = Info(rig, A);

    Assert.Equal(shown, info.Contains("linegear-drag"));
    if (shown)
      TestLang
        .Service.Received()
        .Get(
          "iiex:linegear-drag",
          Arg.Is<object[]>(a => a.Length == 1 && a[0].Equals(dragNm))
        );
  }

  private static string Info(Rig rig, BlockPos pos) {
    var info = new StringBuilder();
    rig.World.World.BlockAccessor.GetBlockEntity(pos)
      .GetBehavior<BEBehaviorLineGear>()!
      .GetBlockInfo(null!, info);
    return info.ToString();
  }

  // Fails when a wheel names the partner's wheel, side or the turns there per turn here from the wrong end (mutant:
  // BEBehaviorLineGear.GetBlockInfo divides the partner's teeth by its own, or names its own wheel).
  [Theory]
  [InlineData(10, 11, "iiex:linegear-side-east", 2f)]
  [InlineData(11, 21, "iiex:linegear-side-west", 0.5f)]
  public void Each_end_of_a_mesh_names_its_partner_side_and_ratio(
    int holder,
    int partner,
    string side,
    float ratio
  ) {
    Rig rig = Pair(21, 11, 0f, 0f);
    BlockPos pos = holder == 10 ? A : B;

    string info = Info(rig, pos);

    Assert.Contains("linegear-meshed", info);
    Assert.DoesNotContain("linegear-unmeshed", info);
    TestLang
      .Service.Received()
      .Get(
        "iiex:linegear-meshed",
        Arg.Is<object[]>(a =>
          a.Length == 3
          && a[0].Equals(partner)
          && a[1].Equals(side)
          && a[2].Equals(ratio)
        )
      );
  }

  // Fails when a fitted wheel with no partner prints nothing (mutant: BEBehaviorLineGear.GetBlockInfo drops the
  // no-mesh line).
  [Fact]
  public void A_wheel_with_no_partner_says_no_gear_is_meshed() {
    var rig = new Rig();
    rig.Place(A, 16, new Driven());

    string info = Info(rig, A);

    Assert.Contains("linegear-unmeshed", info);
    Assert.DoesNotContain("linegear-meshed", info);
  }

  // Fails when a break strips the first worn mesh's wheel, not the mesh that broke (mutant: BEBehaviorLineGear.OnStripped picks the first engaged worn mesh).
  [Fact]
  public void A_break_strips_the_wheel_of_the_mesh_that_broke() {
    var rig = new Rig();
    BlockPos c = new(9, 10, 10);
    rig.Place(B, 11, new Loaded());
    rig.Place(c, 11, new Loaded());
    BEBehaviorMpMesh meshes = rig.Place(A, 21, new Driven())
      .Blockentity.GetBehavior<BEBehaviorMpMesh>()!;
    rig.World.World.BlockAccessor.GetBlockEntity(A)
      .GetBehavior<BEBehaviorLineGear>()!
      .Mesh();
    Assert.Equal(2, meshes.Meshes.Count);
    foreach (MpMesh mesh in meshes.Meshes)
      mesh.Strain = 1f;

    MpMesh first = meshes.Meshes[0];
    MpMesh second = meshes.Meshes[1];

    second.Break();

    Assert.Equal("mpenergy-shaft-main-ns", rig.CodeAt(second.FarCell));
    Assert.Equal("mpenergy-shaft-linegear11-ns", rig.CodeAt(first.FarCell));
  }

  // Fails when a wheel fitted on a standing line beside a turning one strips in the step after its fit (mutant: MpMesh.Advance marks the catch as a slip).
  [Fact]
  public void A_wheel_fitted_beside_a_turning_line_keeps_both_wheels_and_turns_the_far_run_the_other_way() {
    var rig = new Rig();
    rig.Place(A, 16, new Driven { Torque = 1000f });
    rig.Tick(A, 0.00002, 20);
    Assert.True(rig.Speed(A) > 1f);

    rig.Place(B, 16, new Loaded { Torque = 0f }).Mesh();
    rig.Tick(A, 0.00002, 20);

    Assert.Equal("mpenergy-shaft-linegear16-ns", rig.CodeAt(A));
    Assert.Equal("mpenergy-shaft-linegear16-ns", rig.CodeAt(B));
    Assert.Same(rig.World.NetworkAt(A), rig.World.NetworkAt(B));
    Assert.True(rig.Speed(A) > 1f);
    Assert.Equal(-rig.Speed(A), rig.Speed(B), 3);
  }

  // Fails when a mesh that broke before it carried anything strips the driver at the far end (mutant: MpMesh starts naming the far end as driven).
  [Fact]
  public void A_mesh_that_never_carried_strips_the_wheel_that_was_fitted() {
    Rig rig = Pair(16, 16, 0f, 0f);
    MpMesh mesh = rig
      .World.World.BlockAccessor.GetBlockEntity(A)
      .GetBehavior<BEBehaviorMpMesh>()!
      .Meshes.Single();
    mesh.Strain = 1f;

    mesh.Break();

    Assert.Equal("mpenergy-shaft-main-ns", rig.CodeAt(A));
    Assert.Equal("mpenergy-shaft-linegear16-ns", rig.CodeAt(B));
  }
}

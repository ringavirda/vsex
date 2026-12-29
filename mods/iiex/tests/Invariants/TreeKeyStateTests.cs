using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Save keys a block entity writes only in some states, which the tree-key goldens of a fresh
/// entity do not hold: each is loaded from a tree, or brought to the state, and must be written.
/// </summary>
public class TreeKeyStateTests {
  private sealed class Host : BlockEntity;

  private sealed class Cell(BlockEntity be) : BEBehaviorPipeFlowCell(be) {
    public override FlowBore? Bore =>
      new(
        0.25,
        5,
        FlowBore.BurstFor(5),
        4,
        0.03,
        BlockPipe.FlangedJoint,
        90,
        0.015
      );
  }

  private sealed class PipeCell : BlockEntityNetworkNode {
    public override string NetworkType {
      get => "pipeflow";
      set { }
    }

    public PipeCell() => Behaviors.Add(new Cell(this));
  }

  private static void Rewrites(
    Func<BlockEntity> make,
    Action<TreeAttribute> state,
    params string[] keys
  ) => Rewrites(new TestWorld(), make, state, keys);

  private static void Rewrites(
    TestWorld world,
    Func<BlockEntity> make,
    Action<TreeAttribute> state,
    params string[] keys
  ) {
    BlockEntity Placed() {
      BlockEntity be = make();
      be.Pos = new BlockPos(0, 1, 0);
      be.Block = TestBlocks.Configure(new Block(), "iiex:probe", 1);
      world.Attach(be);
      return be;
    }
    var tree = new TreeAttribute();
    Placed().ToTreeAttributes(tree);
    state(tree);
    BlockEntity loaded = Placed();

    loaded.FromTreeAttributes(tree, world.World);

    Writes(loaded, keys);
  }

  /// <summary>Asserts that <paramref name="be"/> writes every one of <paramref name="keys"/>, each as
  /// <see cref="TreeKeys.Of"/> lists it.</summary>
  public static void Writes(BlockEntity be, params string[] keys) {
    IReadOnlyList<string> written = TreeKeys.Of(be);
    Assert.All(keys, k => Assert.Contains(k, written));
  }

  // Fails when Writes passes an entity that lacks a key it is given.
  [Fact]
  [PlantedDefect(typeof(TreeKeyStateTests), nameof(Writes))]
  public void A_key_the_entity_does_not_write_is_reported() {
    var be = new Host {
      Pos = new BlockPos(0, 1, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:probe", 1),
    };

    Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Writes(be, "planted:int"));
  }

  private static Func<BlockEntity> Hosting(
    System.Func<BlockEntity, BlockEntityBehavior> behaviour
  ) =>
    () => {
      var be = new Host();
      be.Behaviors.Add(behaviour(be));
      return be;
    };

  private static void SetPos(ITreeAttribute tree, string name) {
    tree.SetInt(name + "X", 1);
    tree.SetInt(name + "Y", 1);
    tree.SetInt(name + "Z", 1);
  }

  private static string[] PosKeys(string name) =>
    [$"{name}X:int", $"{name}Y:int", $"{name}Z:int"];

  [Fact]
  public void A_shaft_with_drawn_ends_and_a_decided_support_writes_both() =>
    Rewrites(
      () => new BlockEntityCastIronShaft(),
      tree => {
        tree.SetInt("ends", 1);
        tree.SetInt("support", 0);
      },
      "ends:int",
      "support:int"
    );

  [Fact]
  public void A_bevel_with_a_strained_mesh_writes_each_face() =>
    Rewrites(
      () => new BlockEntityCastIronBevel(),
      tree => {
        for (int face = 0; face < 6; face++)
          tree.SetFloat("meshStrain" + face, 1f);
      },
      "meshStrain0:float",
      "meshStrain1:float",
      "meshStrain2:float",
      "meshStrain3:float",
      "meshStrain4:float",
      "meshStrain5:float"
    );

  [Fact]
  public void A_filler_linked_to_a_principal_with_a_port_writes_them() {
    // No Api: the link is taken as holding without a principal block, and no hosted behaviour is created.
    static BlockEntityStructureFiller Filler() =>
      new() {
        Pos = new BlockPos(0, 1, 0),
        Block = TestBlocks.Configure(new Block(), "iiex:probe", 1),
      };
    var tree = new TreeAttribute();
    Filler().ToTreeAttributes(tree);
    tree.SetInt("cx", 1);
    tree.SetInt("cy", 1);
    tree.SetInt("cz", 0);
    tree.SetString("attachFaces", "n");
    tree["cboxes"] = new FloatArrayAttribute([0, 0, 0, 1, 1, 1]);
    tree.SetString("portFace", "n");
    tree.SetString("portNet", "pipe");
    var hosted = new TreeAttribute();
    hosted.SetInt("n", 1);
    hosted.SetString("c0", "probe");
    hosted.SetString("f0", "");
    hosted["p0"] = new ByteArrayAttribute(Encoding.UTF8.GetBytes(""));
    tree["hostedBehaviors"] = hosted;
    BlockEntityStructureFiller loaded = Filler();

    loaded.FromTreeAttributes(tree, new TestWorld().World);

    Writes(
      loaded,
      "ox:int",
      "oy:int",
      "oz:int",
      "attachFaces:string",
      "cboxes:floatarray",
      "portFace:string",
      "portNet:string",
      "hostedBehaviors/n:int",
      "hostedBehaviors/c0:string",
      "hostedBehaviors/f0:string",
      "hostedBehaviors/p0:bytearray"
    );
  }

  [Fact]
  public void A_molten_cell_holding_slag_under_a_set_capacity_writes_them() =>
    Rewrites(
      Hosting(be => new BEBehaviorMoltenCell(be)),
      tree => {
        tree.SetInt("mc_amount", 1);
        tree.SetInt("mc_slag", 1);
        tree.SetInt("mc_sound", 1);
        tree.SetInt("mc_patcap", 1);
      },
      "mc_slag:int",
      "mc_sound:int",
      "mc_patcap:int"
    );

  [Fact]
  public void An_assembled_part_with_fixed_joints_and_caps_writes_them() {
    var world = new TestWorld();
    var rivet = new ItemStack(world.RegisterItem("iiex:probe-rivet"));
    Rewrites(
      world,
      Hosting(be => new BEBehaviorAssembled(be)),
      tree => {
        tree.SetBool("asmFixed", true);
        tree.SetItemstack("asmFastnorth", rivet.Clone());
        tree.SetBool("asmFreesouth", true);
        tree.SetItemstack("asmCapeast", rivet.Clone());
        tree.SetItemstack("asmCapFasteast", rivet.Clone());
      },
      "asmFixed:bool",
      "asmFastnorth:itemstack",
      "asmFreesouth:bool",
      "asmCapeast:itemstack",
      "asmCapFasteast:itemstack"
    );
  }

  [Fact]
  public void A_belt_with_a_far_pulley_writes_the_link() =>
    Rewrites(
      Hosting(be => new BEBehaviorMpBelt(be)),
      tree => {
        SetPos(tree, "mpBeltFar");
        SetPos(tree, "mpBeltFrom");
        SetPos(tree, "mpBeltTo");
      },
      [
        "mpBeltFarOff:intarray",
        "mpBeltFromOff:intarray",
        "mpBeltToOff:intarray",
        "mpBeltFromSlot:int",
        "mpBeltToSlot:int",
        "mpBeltBack:bool",
        "mpBeltSizes:int",
        "mpBeltSign:int",
      ]
    );

  [Fact]
  public void A_gear_mesh_writes_its_entry() =>
    Rewrites(
      Hosting(be => new BEBehaviorMpMesh(be)),
      tree => {
        tree.SetInt("mpMeshCount", 1);
        tree["mpMesh0"] = new TreeAttribute();
      },
      [
        "mpMesh0/fromOff:intarray",
        "mpMesh0/toOff:intarray",
        "mpMesh0/fromSlot:int",
        "mpMesh0/toSlot:int",
        "mpMesh0/back:bool",
        "mpMesh0/teeth:int",
        "mpMesh0/rating:float",
        "mpMesh0/ultimate:float",
        "mpMesh0/efficiency:float",
        "mpMesh0/strain:float",
        "mpMesh0/slipped:bool",
      ]
    );

  [Fact]
  public void A_turning_part_with_a_run_writes_its_anchor() =>
    Rewrites(
      Hosting(be => new BEBehaviorTurningParts(be)),
      tree => {
        var runs = new TreeAttribute();
        runs["s0"] = new TreeAttribute();
        tree["turnRun"] = runs;
      },
      "turnRun/s0/off:intarray",
      "turnRun/s0/sl:int",
      "turnRun/s0/r:float"
    );

  [Fact]
  public void A_breast_wheel_with_a_shaft_reading_writes_it() =>
    Rewrites(
      () => new BlockEntityBreastWheel(),
      tree => tree["mpReading"] = new TreeAttribute(),
      "mpReading/t:float",
      "mpReading/r:float",
      "mpReading/s:float",
      "mpReading/w:float",
      "mpReading/z:int"
    );

  [Fact]
  public void A_belly_helve_pad_holding_a_pile_and_a_work_writes_them() {
    var world = new TestWorld();
    var work = new ItemStack(world.RegisterItem("iiex:probe-work"));
    Rewrites(
      world,
      () => new BlockEntityBellyHelve(),
      tree => {
        var pad = new TreeAttribute();
        pad.SetString("pileCode", "iiex:probe-bloom");
        pad.SetItemstack("work", work);
        tree["helvePad"] = pad;
      },
      "helvePad/pileCode:string",
      "helvePad/work:itemstack"
    );
  }

  [Fact]
  public void A_charge_hopper_with_a_queued_load_writes_tank_and_queue() {
    var world = new TestWorld();
    var load = new ItemStack(world.RegisterItem("iiex:probe-load"));
    Rewrites(
      world,
      () => new BlockEntityHopperTop(),
      tree => {
        tree.SetItemstack("tank", load.Clone());
        var queue = new TreeAttribute();
        queue.SetItemstack("0", load.Clone());
        tree["queue"] = queue;
      },
      "tank:itemstack",
      "queue/0:itemstack"
    );
  }

  [Theory]
  [InlineData(typeof(BEBehaviorMPFillerPort))]
  [InlineData(typeof(BEBehaviorTakeoffPort))]
  public void A_filler_hosting_a_power_port_writes_the_ports_keys(Type port) {
    var filler = new BlockEntityStructureFiller {
      Pos = new BlockPos(0, 1, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:probe", 1),
    };
    new TestWorld().Attach(filler);
    filler.Behaviors.Add(
      (BlockEntityBehavior)Activator.CreateInstance(port, filler)!
    );

    Writes(filler, "turnDirFromFacing:int");
  }

  [Fact]
  public void A_flow_cell_on_a_run_writes_its_node() {
    var world = new TestWorld();
    world.RegisterNetwork("pipeflow", sys => new PipeFlowNetwork(sys));
    var be = new PipeCell();
    world.Place(
      new BlockPos(0, 0, 0),
      TestNetworkBlock.Create("pipeflow", "we", 1),
      be
    );
    using (world) {
      world.Initialize(be);
      world
        .NetworkAt(new BlockPos(0, 0, 0))!
        .OnTick(world.Accessor, 1e-12f, world.Networks);

      Writes(
        be,
        "pf0/v:int",
        "pf0/g:double",
        "pf0/a:double",
        "pf0/l:double",
        "pf0/t:double",
        "pf0/w:double",
        "pf0/q:double",
        "pf0/dmg:bytearray"
      );
    }
  }

  [Fact]
  public void A_flywheel_on_a_run_writes_the_run() {
    var (world, wheel) = FlywheelTests.Scene();
    using (world) {
      FlywheelTests.Tick(world, 1);

      Writes(wheel, "mpRun/v:int", "mpRun/w:float", "mpRun/i:float");
    }
  }
}

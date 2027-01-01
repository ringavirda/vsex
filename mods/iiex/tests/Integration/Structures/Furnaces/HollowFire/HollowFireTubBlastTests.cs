using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire on a main the twin tubs blow, their axle on a vanilla rotor too weak to turn them against
/// the ceiling: the blast holds where the drive and the load meet.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class HollowFireTubBlastTests {
  private const double FireTickHours = 0.5 * 30.0 / 3600.0;
  private const int SettleSeconds = 90;

  // The blast that is 5 C on the fire, 700 C a unit.
  private const float SteadyBlast = 5f / 700f;

  private sealed class PortHost : BlockEntity;

  private sealed class RotorHost : BlockEntity;

  private sealed class Plant {
    public readonly HollowFireBlockTests.Rig Rig = HollowFireBlockTests.Stand();
    public readonly PipeNetwork Main;
    public readonly BEBehaviorMPFillerPort Port;
    public readonly MechanicalNetwork Axle = new();
    public BlockEntityTwinTubMPBlower Blower = new();
    public double DrawnLitres;

    private readonly BlockPos _rotor;
    private long _ms;

    public Plant() {
      TestWorld world = Rig.World;
      HollowFireMainTests.Main joined = HollowFireMainTests.Join(Rig);
      BlockPos blast = joined.Pipe.Pos.NorthCopy();
      var member = new BlockEntityPipe {
        Pos = blast.Copy(),
        Block = joined.Pipe.Block,
      };
      world.Place(blast, joined.Pipe.Block, member);
      world.Attach(member);
      world.AddNode(blast, "pipe");
      world.Place(
        blast.NorthCopy(),
        TestBlocks.Configure(new Block(), "game:rock-granite", 141)
      );

      BlockPos at = blast.AddCopy(0, -1, -2);
      var block = TestBlocks.Configure(
        new BlockTwinTubMPBlower(),
        "iiex:furnace-twintubblower-s",
        142,
        ("type", "twintubblower"),
        ("orientation", "s")
      );
      block.SetNetworkTypeForTest("twintubblower");
      block.ApplyOrientationForTest("s");
      world.Place(at, block, Blower);
      world.AddNode(at, "pipe");
      Attach(Blower);

      var host = new PortHost { Pos = at.UpCopy() };
      Port = MechPower.Attach(host, new BEBehaviorMPFillerPort(host), Axle);
      world.Place(host.Pos, new Block(), host);
      world.Attach(host);
      _rotor = host.Pos.EastCopy();
      Axle.nodes[host.Pos] = Port;
      Axle.nodes[_rotor] = Rotor(_rotor);

      Main = (PipeNetwork)world.NetworkAt(blast)!;
      Assert.Same(Main, world.NetworkAt(joined.Pipe.Pos));
      Rig.Fire.ToggleCock();
    }

    // Vanilla's creative rotor as placed, torque setting 3 and speed setting 3, driving the way it faces.
    private static BEBehaviorMPCreativeRotor Rotor(BlockPos at) {
      var rotor = new BEBehaviorMPCreativeRotor(
        new RotorHost {
          Pos = at,
          Block = TestBlocks.Configure(
            new Block(),
            "game:creativerotor-east",
            143,
            ("side", "east")
          ),
        }
      );
      ReflectionHelpers.SetField(
        rotor,
        "propagationDir",
        rotor.OutFacingForNetworkDiscovery
      );
      return rotor;
    }

    private void Attach(BlockEntityTwinTubMPBlower blower) {
      Rig.World.Attach(blower);
      ReflectionHelpers.SetProperty(
        blower,
        nameof(blower.NetworkSystem),
        Rig.World.Networks
      );
      RccFake.Complete(blower);
    }

    // The blower as a save read back leaves it.
    public void Reload() {
      var tree = new TreeAttribute();
      Blower.ToTreeAttributes(tree);
      Block block = Blower.Block;
      BlockPos at = Blower.Pos;
      Blower = new BlockEntityTwinTubMPBlower();
      Rig.World.Place(at, block, Blower);
      Attach(Blower);
      Blower.FromTreeAttributes(tree, Rig.World.World);
    }

    public void CutDrive() => Axle.nodes.Remove(_rotor);

    // The vanilla network steps ten times a second, the fire twice, the tubs and the main once.
    public List<float> Run(int seconds) {
      var blasts = new List<float>();
      for (int step = 1; step <= seconds * 10; step++) {
        _ms += 100;
        Rig.World.World.ElapsedMilliseconds.Returns(_ms);
        Axle.updateNetwork(_ms / 100);
        Axle.UpdateAngle(Axle.Speed * 0.1f * 50f);
        if (step % 5 == 0) {
          Rig.World.AdvanceDays(FireTickHours / 24.0);
          ReflectionHelpers.Invoke(Rig.Fire, "OnServerTick", 0.5f);
          blasts.Add(Rig.Fire.MainBlast);
          DrawnLitres +=
            Rig.Fire.MainBlast
            / MaxBlast
            * BlockEntityHollowFire.MainNeedM3s
            * 1000.0
            * 0.5;
        }
        if (step % 10 == 0) {
          ReflectionHelpers.Invoke(Blower, "OnBlowTick", 1f);
          Main.BroadcastUpdate(Rig.World.Accessor);
        }
      }
      return blasts;
    }

    public double ReachedLitres =>
      Main.OfferedTotalLitres - BlastMain.UnblownLitres(Main, _ms);
  }

  [Fact]
  // Fails with the load set at the gauge of the last stroke: the wheel stalls and races and the blast runs 0 to full.
  public void A_weak_drive_holds_the_fire_at_one_blast() {
    var plant = new Plant();
    plant.Run(SettleSeconds);

    List<float> blasts = plant.Run(60);

    Assert.InRange(blasts.Average(), 0.6f * MaxBlast, 0.9f * MaxBlast);
    Assert.InRange(blasts.Max() - blasts.Min(), 0f, SteadyBlast);
  }

  [Fact]
  // Fails with the blast taken at half the litres drawn off the main.
  public void The_fire_burns_the_air_the_tubs_blow() {
    var plant = new Plant();
    plant.Run(SettleSeconds);
    double reached = plant.ReachedLitres;
    double held = plant.Main.State!.Volume;
    plant.DrawnLitres = 0.0;

    plant.Run(60);

    double blown =
      plant.ReachedLitres - reached - (plant.Main.State!.Volume - held);
    Assert.True(blown > 5000.0, $"the tubs blew {blown} L");
    Assert.InRange(plant.DrawnLitres / blown, 0.99, 1.01);
  }

  [Fact]
  // Fails with the blast kept while the main gives nothing.
  public void A_stopped_drive_lets_the_blast_fall_in_seconds() {
    var plant = new Plant();
    plant.Run(SettleSeconds);
    Assert.True(plant.Rig.Fire.MainBlast > 0f);

    plant.CutDrive();
    List<float> blasts = plant.Run(8);

    Assert.Equal(0f, blasts[^1]);
  }

  [Fact]
  // Fails with the stalled drive not saved: the wheel hunts again.
  public void A_reloaded_blower_takes_its_load_up_where_it_stood() {
    var plant = new Plant();
    plant.Run(SettleSeconds);
    float load = plant.Port.Resistance;
    Assert.True(load > 0.2f, $"load {load}");

    plant.Reload();
    List<float> blasts = plant.Run(30);

    Assert.Equal(load, plant.Port.Resistance, 0.02f);
    Assert.InRange(blasts.Max() - blasts.Min(), 0f, 4f * SteadyBlast);
  }
}

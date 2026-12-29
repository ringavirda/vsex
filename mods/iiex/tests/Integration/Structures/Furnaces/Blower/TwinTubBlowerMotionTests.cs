using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The twin-tub blower's bellows, lid and needles as the motion layer draws them on a client.</summary>
public class TwinTubBlowerMotionTests {
  private const float Dt = 1f / 60f;

  private sealed class PortHost : BlockEntity;

  // Fails when the needle paths are not Sourced, when the lid's bit does not play its clip on a sync, or when the
  // needles follow the count with the lid shut.
  [Fact]
  public void The_lid_swings_and_the_needles_read_while_it_stands_open() {
    using var world = new TestWorld();
    var (server, twin, _) = Stand(world);
    var layer = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    twin.Twin.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      world.ClientApi.Tesselator
    );
    twin.Frames(Dt, 5);
    Assert.Contains(
      "Counter/CounterNeedle0",
      layer.Shown!.Parts.Select(p => p.Path)
    );
    var shut = layer.PoseOf("CounterLid");
    var zero = layer.PoseOf("CounterNeedle0");
    Assert.Equal(zero, layer.PoseOf("CounterNeedle0"));

    Sync(server, twin, t => t.SetBool("strokeCounterLidOpen", true));
    twin.Frames(Dt, 30);
    var half = layer.PoseOf("CounterLid");
    twin.Frames(Dt, 60);
    var open = layer.PoseOf("CounterLid");
    var read = layer.PoseOf("CounterNeedle0");

    Assert.NotEqual(shut, half);
    Assert.NotEqual(half, open);
    Assert.NotEqual(zero, read);

    Sync(server, twin, t => t.SetBool("strokeCounterLidOpen", false));
    twin.Frames(Dt, 90);
    Sync(server, twin, t => t.SetInt("strokeCount", 2001));
    twin.Frames(Dt, 1);

    Assert.Equal(shut, layer.PoseOf("CounterLid"));
    Assert.Equal(read, layer.PoseOf("CounterNeedle0"));
  }

  // Fails when a lid clicked back mid swing jumps.
  [Fact]
  public void A_lid_clicked_back_mid_swing_goes_from_where_it_stands() {
    using var world = new TestWorld();
    var (server, twin, _) = Stand(world);
    var layer = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    twin.Twin.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      world.ClientApi.Tesselator
    );
    twin.Frames(Dt, 5);
    bool open = false;
    void Click() {
      open = !open;
      Sync(server, twin, t => t.SetBool("strokeCounterLidOpen", open));
    }
    Click();
    Vector3[] At() =>
      [
        .. PuddlingMotionTests.Points.Select(p =>
          Vector3.Transform(p, layer.PoseOf("CounterLid"))
        ),
      ];
    Vector3[] was = At();
    float swing = 0f;
    for (int i = 0; i < 90; i++) {
      twin.Frames(Dt, 1);
      Vector3[] now = At();
      swing = System.Math.Max(swing, was.Zip(now, Vector3.Distance).Max());
      was = now;
    }
    Click();
    twin.Frames(Dt, 25);

    PuddlingMotionTests.TurnsBack(twin, ["CounterLid"], Click, swing);
  }

  // Fails when the cycle follows the axle's angle while the port stands.
  [Fact]
  public void The_bellows_hold_where_the_port_stopped_them() {
    using var world = new TestWorld();
    var (_, twin, host) = Stand(world);
    var layer = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    var port = host.Twin.GetBehavior<BEBehaviorMPFillerPort>()!;
    twin.Twin.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      world.ClientApi.Tesselator
    );
    twin.Frames(Dt, 5);
    var rest = layer.PoseOf("Rocker");

    port.Network!.Speed = 1f;
    port.Network.AngleRad = 1f;
    twin.Frames(Dt, 5);
    var turned = layer.PoseOf("Rocker");
    port.Network.Speed = 0f;
    port.Network.AngleRad = 2.5f;
    twin.Frames(Dt, 5);

    Assert.NotEqual(rest, turned);
    Assert.Equal(turned, layer.PoseOf("Rocker"));
  }

  // Fails when a blower at rest makes a state or an offset list a frame, computes a pose again or uploads.
  [Theory]
  [InlineData(false, false)]
  [InlineData(true, true)]
  public void A_blower_at_rest_allocates_and_uploads_nothing(
    bool lidOpen,
    bool turned
  ) {
    using var world = new TestWorld();
    var rig = new MotionCostRig(world);
    // In front of the rig's camera, so its parts are asked for their poses.
    var (server, twin, host) = Stand(world, new BlockPos(0, 0, -12));
    var port = host.Twin.GetBehavior<BEBehaviorMPFillerPort>()!;
    twin.Twin.OnTesselation(
      Substitute.For<ITerrainMeshPool>(),
      world.ClientApi.Tesselator
    );
    if (turned) {
      port.Network!.Speed = 1f;
      port.Network.AngleRad = 1f;
      twin.Frames(Dt, 5);
      port.Network.Speed = 0f;
    }
    if (lidOpen)
      Sync(server, twin, t => t.SetBool("strokeCounterLidOpen", true));
    twin.Frames(Dt, 90);

    var blocks = new Quiet<IBlockAccessor>().Answer(
      "GetBlockEntity",
      host.Twin
    );
    rig.Take(world, twin.Twin, blocks);
    var beat = (System.Action<float>)
      System.Delegate.CreateDelegate(
        typeof(System.Action<float>),
        twin.Twin,
        "OnClientTick"
      );
    System.Action tick = () => beat(0.033f);
    // The first frames grow buffers and compile what a frame runs.
    for (int i = 0; i < 4; i++)
      rig.Frame(tick);

    long poses = PoseCounter.Count;
    int uploads = rig.Uploads;
    int draws = rig.Render.Calls(nameof(IRenderAPI.RenderMeshInstanced));
    long bytes = 0;
    for (int i = 0; i < 20; i++)
      bytes += rig.Frame(tick);

    Assert.True(blocks.Calls(nameof(IBlockAccessor.GetBlockEntity)) > 0);
    Assert.True(
      rig.Render.Calls(nameof(IRenderAPI.RenderMeshInstanced)) > draws
    );
    Assert.Equal(0, PoseCounter.Count - poses);
    Assert.Equal(0, rig.Uploads - uploads);
    Assert.Equal(0, bytes);
  }

  private static void Sync(
    BlockEntity server,
    ClientTwin twin,
    System.Action<TreeAttribute> change
  ) {
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    change(tree);
    server.FromTreeAttributes(tree, server.Api.World);
    server.MarkDirty();
    Assert.True(twin.Sync());
  }

  private static (BlockEntity Server, ClientTwin Twin, ClientTwin Port) Stand(
    TestWorld world,
    BlockPos? at = null
  ) {
    ChargeDoorClipTests.Watch(world);
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    ExBlockDef def = BlockTwinTubMPBlower.Definitions("iiex").First();
    Block block = world.DefineBlock(def, DefinitionCodes.Expand(def).First());
    BlockPos pos = at ?? new BlockPos(0, 64, 0);
    world.Accessor.SetBlock(block.Id, pos);
    var server = (BlockEntityTwinTubMPBlower)world.GetBlockEntity(pos)!;
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        server.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.CurrentCompletedStage = rcc.Stages.Length - 1;
    BlockPos cell = ExOrientation.GlobalPos(
      pos,
      0,
      1,
      0,
      ((BlockTwinTubMPBlower)block).StructureAngle
    );
    var host = new PortHost();
    world.Place(
      cell,
      TestBlocks.Configure(new Block(), "iiex:porthost", 900),
      host
    );
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    tree.SetBool("strokeCounterFitted", true);
    tree.SetInt("strokeCount", 1234);
    server.FromTreeAttributes(tree, world.World);
    ClientTwin[] twins = ClientTwin.Stand(world, server, host);
    var port = new BEBehaviorMPFillerPort(twins[1].Twin);
    MechPower.Attach(twins[1].Twin, port, MechPower.Network(speed: 0f));
    port.ConfigureFromFiller(null, BlockFacing.WEST, null);
    port.SetOrientations();
    return (server, twins[0], twins[1]);
  }
}

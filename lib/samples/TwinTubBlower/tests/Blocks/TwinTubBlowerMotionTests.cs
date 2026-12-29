using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using NSubstitute;
using TwinTubBlower.BlockEntities;
using TwinTubBlower.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace TwinTubBlower.Tests;

/// <summary>The blower's bellows as the motion layer draws them on a client.</summary>
public class TwinTubBlowerMotionTests {
  private const float Dt = 1f / 60f;

  private sealed class PortHost : BlockEntity;

  [Theory]
  [InlineData(0f, false)]
  [InlineData(1.5f, true)]
  public void The_bellows_follow_the_axle_only_while_they_blow(
    float speed,
    bool follows
  ) {
    using var world = new TestWorld();
    var (twin, port) = Stand(world, speed);
    var layer = Tesselate(world, twin, out _);
    var network = port.Twin.GetBehavior<BEBehaviorMPFillerPort>()!.Network!;
    twin.Frames(Dt, 5);
    var rest = layer.PoseOf("Beam");

    network.AngleRad = 1f;
    twin.Frames(Dt, 5);
    var first = layer.PoseOf("Beam");
    network.AngleRad = 2.5f;
    twin.Frames(Dt, 5);
    var second = layer.PoseOf("Beam");

    Assert.Equal(follows, rest != first);
    Assert.Equal(follows, first != second);
  }

  [Fact]
  public void An_exchanged_blower_draws_its_body_turned_as_the_new_block() {
    using var world = new TestWorld { ClientTesselates = true };
    var (twin, _) = Stand(world, 0f);
    Tesselate(world, twin, out float[] north);
    twin.Frames(Dt, 5);

    twin.Twin.OnExchanged(Variant(world, "e"));
    twin.Frames(Dt, 5);
    Tesselate(world, twin, out float[] east);

    Assert.NotEmpty(north);
    Assert.NotEqual(north, east);
  }

  private static BEBehaviorMotion Tesselate(
    TestWorld world,
    ClientTwin twin,
    out float[] body
  ) {
    var layer = twin.Twin.GetBehavior<BEBehaviorMotion>()!;
    var mesher = Substitute.For<ITerrainMeshPool>();
    twin.Twin.OnTesselation(mesher, world.ClientApi.Tesselator);
    body =
    [
      .. mesher
        .ReceivedCalls()
        .Select(c => (MeshData)c.GetArguments()[0]!)
        .SelectMany(m => m.xyz.Take(m.VerticesCount * 3)),
    ];
    return layer;
  }

  private static Block Variant(TestWorld world, string orientation) {
    ExBlockDef def = BlockTwinTubBlower.Definitions("twintubblower").First();
    return world.DefineBlock(
      def,
      DefinitionCodes.Expand(def).First(v => v.Code.EndsWith($"-{orientation}"))
    );
  }

  private static (ClientTwin Twin, ClientTwin Port) Stand(
    TestWorld world,
    float speed
  ) {
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(BlockTwinTubBlower).Assembly
    );
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    Block block = Variant(world, "n");
    var pos = new BlockPos(0, 64, 0);
    world.Accessor.SetBlock(block.Id, pos);
    var server = (BlockEntityTwinTubBlower)world.GetBlockEntity(pos)!;
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        server.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.CurrentCompletedStage = rcc.Stages.Length - 1;
    var host = new PortHost();
    world.Place(
      pos.UpCopy(),
      TestBlocks.Configure(new Block(), "twintubblower:porthost", 900),
      host
    );
    var tree = new TreeAttribute();
    server.ToTreeAttributes(tree);
    tree.SetFloat("blowerSpeed", speed);
    server.FromTreeAttributes(tree, world.World);
    ClientTwin[] twins = ClientTwin.Stand(world, server, host);
    var port = new BEBehaviorMPFillerPort(twins[1].Twin);
    MechPower.Attach(twins[1].Twin, port, MechPower.Network(speed));
    port.ConfigureFromFiller(null, BlockFacing.WEST, null);
    port.SetOrientations();
    return (twins[0], twins[1]);
  }
}

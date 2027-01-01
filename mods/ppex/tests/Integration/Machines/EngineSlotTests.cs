using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.BlockNetworkPipe.BlockEntities;
using PipesAndPowerExpanded.BlockNetworkPipe.Blocks;
using PipesAndPowerExpanded.BlockStructures.Engine.BlockEntities;
using PipesAndPowerExpanded.BlockStructures.Engine.Blocks;
using Vintagestory.API.MathTools;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>An engine drives the machine in its slot and no other, and a machine left standing takes
/// up the engine built for it later.</summary>
public class EngineSlotTests {
  private static readonly BlockPos EnginePos = new(0, 8, 0);

  private static BlockEntityEngineFluidPump PumpAt(
    Scene scene,
    BlockPos pos,
    string side
  ) {
    var block = TestBlocks.Configure(
      new BlockEngineFluidPump(),
      "ppex:enginefluidpump-" + side,
      30,
      ("side", side)
    );
    var pump = new BlockEntityEngineFluidPump {
      Pos = pos.Copy(),
      Block = block,
    };
    scene.Machine(pos, block, pump);
    return pump;
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_engines_pump_gives_no_water_to_a_line_that_holds_gas(bool gas) {
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var fixture = new EngineFixture(scene, EnginePos);
    var pump = fixture.Pump;

    var intakeBlock = TestBlocks.Configure(
      new BlockFluidIntake(),
      "ppex:fluidintake",
      60,
      ("orientation", "u")
    );
    ReflectionHelpers.SetProperty(intakeBlock, "Orientation", "u");
    BlockPos intakePos = pump.Pos.DownCopy();
    var intake = new BlockEntityFluidIntake {
      Pos = intakePos,
      Block = intakeBlock,
    };
    scene.Node(intakePos, intakeBlock, intake, "pipe");

    var left = (BlockFacing)ReflectionHelpers.GetProperty(pump, "LeftFace")!;
    var outPipe = PipeTestWorld.MakePipe(
      orientation: left.Axis == EnumAxis.X ? "we" : "ns",
      id: 61
    );
    BlockPos outPos = pump.Pos.AddCopy(left);
    scene.Node(
      outPos,
      outPipe,
      new BlockEntityPipe { Pos = outPos.Copy(), Block = outPipe },
      "pipe"
    );
    scene.Build();
    ReflectionHelpers.SetProperty(intake, nameof(intake.HasWater), true);

    var source = scene.NetworkAt<PipeNetwork>(intakePos)!;
    var delivery = scene.NetworkAt<PipeNetwork>(outPos)!;
    source.TryProduceLiquid(30f, 20f, 1f, scene.World.Accessor);
    if (gas)
      delivery.TryProduceGas(10f, 150f, "Steam", scene.World.Accessor);

    ReflectionHelpers.Invoke(pump, "DoWork", 0.1f, 1f);

    float moved = gas ? 0f : PpexValues.PumpWaterPerSecond * 0.1f;
    Assert.Equal(gas ? 10f : moved, delivery.State!.Volume, 2);
    Assert.Equal(gas, !delivery.State!.IsLiquid);
    Assert.Equal(30f - moved, source.State!.Volume, 2);
  }

  [Theory]
  [InlineData(2, 0)]
  [InlineData(-2, 0)]
  [InlineData(0, 2)]
  public void A_machine_beside_the_slot_has_no_engine(int dx, int dz) {
    foreach (string side in new[] { "north", "east", "south", "west" }) {
      var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
      var fixture = new EngineFixture(scene, EnginePos);
      var beside = PumpAt(scene, EnginePos.AddCopy(dx, 0, dz), side);
      scene.Build();

      Assert.Same(fixture.Engine, fixture.Pump.Engine);
      Assert.Null(beside.Engine);
    }
  }

  [Fact]
  public void A_machine_finds_the_engine_built_anew_on_another_side() {
    var scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var fixture = new EngineFixture(scene, EnginePos);
    scene.Build();
    Assert.Same(fixture.Engine, fixture.Pump.Engine);

    scene.World.Accessor.SetBlock(0, EnginePos);
    Assert.Null(fixture.Pump.Engine);

    var turned = TestBlocks.Configure(
      new BlockEngineWatt(),
      "ppex:enginewatt-east",
      31,
      ("side", "east")
    );
    BlockPos slot = fixture.Pump.Pos;
    BlockPos off = turned.SubmachinePos(new BlockPos(0, 0, 0));
    BlockPos pos = slot.AddCopy(-off.X, -off.Y, -off.Z);
    var engine = new BlockEntityEngineWatt { Pos = pos, Block = turned };
    scene.World.Place(pos, turned, engine);

    Assert.Same(engine, fixture.Pump.Engine);
  }
}

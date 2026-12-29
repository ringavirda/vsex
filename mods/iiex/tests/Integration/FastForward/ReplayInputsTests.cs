using System.Linq;
using ExpandedLib;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockNetworkPipe;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using IronIndustryExpanded.BlockStructures.ManualPump.BlockEntities;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Xunit;
using BoilerState = IronIndustryExpanded.BlockStructures.Boiler.BlockEntityBoiler.BoilerState;

namespace IronIndustryExpanded.Tests;

/// <summary>Hand inputs and effects inside a replay: nobody pumps, pours, stands in a puddle or hears a sound.</summary>
public class ReplayInputsTests {
  private const string Iron = "game:ingot-iron";

  #region The manual pump

  private static (
    TestWorld World,
    BlockEntityManualFluidPump Pump,
    PipeNetwork Out
  ) PumpPlant() {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var pump = new BlockEntityManualFluidPump {
      Pos = new BlockPos(0, 8, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:manualfluidpump-n",
        70,
        ("side", "north")
      ),
    };
    world.Place(pump.Pos, pump.Block, pump);
    world.Initialize(pump);

    var inFace = BlockFacing.SOUTH;
    var outFace = BlockFacing.NORTH;
    var intakePos = pump.Pos.AddCopy(inFace);
    var intakeBlock = TestBlocks.Configure(
      new BlockFluidIntake(),
      "iiex:fluidintake",
      60,
      ("orientation", "n")
    );
    ReflectionHelpers.SetProperty(intakeBlock, "Orientation", "n");
    var intake = new BlockEntityFluidIntake {
      Pos = intakePos,
      Block = intakeBlock,
    };
    world.Place(intakePos, intakeBlock, intake);
    world.Attach(intake);
    ReflectionHelpers.SetProperty(intake, nameof(intake.HasWater), true);
    var outPos = pump.Pos.AddCopy(outFace);
    world.Place(outPos, PipeTestWorld.MakePipe(orientation: "ns"));
    world.AddNode(intakePos, "pipe");
    world.AddNode(outPos, "pipe");
    var inNet = (PipeNetwork)world.NetworkAt(intakePos)!;
    inNet.TryProduceLiquid(500f, 20f, 1f, world.Accessor);
    return (world, pump, (PipeNetwork)world.NetworkAt(outPos)!);
  }

  // Fails when the pump's replay step runs as a live one, so the crank held at the gap's start pumps through the whole gap.
  [Fact]
  public void A_manual_pump_adds_nothing_in_a_replay() {
    var (world, pump, output) = PumpPlant();
    pump.OnPumpStart();
    world.FireBlockEntityTicks();
    float pumped = output.State?.Volume ?? 0f;
    Assert.True(pumped > 0f);

    world.AdvanceHours(0.5);
    world.Tick();

    Assert.False((bool)ReflectionHelpers.GetField(pump, "_pumping")!);
    Assert.False((bool)ReflectionHelpers.GetField(pump, "_drawingWater")!);
  }

  #endregion

  #region The pour tally

  // Fails when the tally keeps its count through a replay, whose frame does not move the real clock the tally times out on.
  [Fact]
  public void The_pour_tally_expires_at_a_replay() {
    var world = new TestWorld();
    world.RegisterNetwork("molten", sys => new MoltenNetwork(sys));
    world.RegisterItem(Iron, 1500f);
    var start = new BlockEntityMoltenCanalStart {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "smex:moltencanalstart-ns",
        2,
        ("type", "start"),
        ("orientation", "ns")
      ),
    };
    world.Place(start.Pos, start.Block, start);
    world.Initialize(start);
    int amount = 25;
    start.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, Iron, 1400f)!,
      ref amount,
      1400f
    );
    world.FireBlockEntityTicks();
    Assert.Equal(25, Tally(start));

    world.AdvanceHours(0.5);
    world.Tick();

    Assert.Equal(0, Tally(start));
  }

  private static int Tally(BlockEntityMoltenCanalStart start) =>
    (int)ReflectionHelpers.GetField(start, "_pourTally")!;

  #endregion

  #region The puddle

  // Fails when the puddle's replay step burns the player standing in it as a live one does.
  [Fact]
  public void A_puddle_burns_nobody_in_a_replay() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    var puddleBlock = TestBlocks.Configure(
      new BlockMoltenPuddle(),
      BlockMoltenPuddle.PuddleCode.ToString(),
      960
    );
    puddleBlock.EntityClass = "iiex.BlockEntityMoltenPuddle";
    world.Register(puddleBlock);
    var spot = new BlockPos(16, 16, 16, 0);
    var puddle = new BlockEntityMoltenPuddle {
      Pos = spot,
      Block = puddleBlock,
    };
    var cell = new BEBehaviorMoltenCell(puddle);
    puddle.Behaviors.Add(cell);
    cell.ConfigureFromFiller(
      null,
      null,
      new Vintagestory.API.Datastructures.JsonObject(
        Newtonsoft.Json.Linq.JToken.Parse(
          $$"""{ "capacity": {{BlockMoltenPuddle.CellCapacity}} }"""
        )
      )
    );
    world.Place(spot, puddleBlock, puddle);
    world.Initialize(puddle);
    cell.PushMetalRaw(40, Iron, 1450f, world.World);

    var entity = Substitute.For<Entity>();
    entity.Alive.Returns(true);
    entity.OnGround = true;
    entity.World = world.World;
    entity.Pos.SetPos(spot.X + 0.5, spot.Y, spot.Z + 0.5);
    world
      .World.GetEntitiesAround(
        Arg.Any<Vec3d>(),
        Arg.Any<float>(),
        Arg.Any<float>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns([entity]);

    world.FireBlockEntityTicks();
    entity.Received(1).ReceiveDamage(Arg.Any<DamageSource>(), 1f);

    world.AdvanceHours(0.05);
    world.Tick();

    entity.Received(1).ReceiveDamage(Arg.Any<DamageSource>(), 1f);
  }

  #endregion

  #region Effects

  private static int Effects(TestWorld w) =>
    w
      .World.ReceivedCalls()
      .Count(c => c.GetMethodInfo().Name is "PlaySoundAt" or "SpawnParticles");

  // Fails when a member plays its sound past ExSounds, which the replay does not gate.
  [Fact]
  public void A_plant_replay_makes_no_sound() {
    var rig = new BoilerRig(flue: false);
    rig.SetState(BoilerState.Boiling).SetWater(1000f).SetSteam(500f);
    rig.World.FireBlockEntityTicks();
    int live = Effects(rig.World);

    rig.World.AdvanceHours(1);
    rig.World.Tick();

    Assert.False(rig.Lit);
    Assert.Equal(live, Effects(rig.World));
  }

  #endregion
}

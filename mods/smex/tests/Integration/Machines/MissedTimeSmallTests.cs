using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using PipesAndPowerExpanded.Tests;
using SteelmakingExpanded.BlockNetworkMolten.BlockEntities;
using SteelmakingExpanded.BlockStructures.BlastFurnace.BlockEntities;
using SteelmakingExpanded.BlockStructures.SmokeStack.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// The converter, the smoke stack and the small machines of smex, left for a night mid-run or slept beside. The
/// metal of the canal machines does not cool here, so a night can be told from a cold cell.
/// </summary>
public sealed class MissedTimeSmallTests : IDisposable {
  private readonly float _canal = SmexValues.MoltenCooldownSpeed;
  private readonly float _tapMold = SmexValues.TapMoldCooldownCoefficient;
  private readonly float _pedestal = SmexValues.MoldPedestalCooldownCoefficient;

  private static void Cooling(float canal, float tapMold, float pedestal) =>
    SmexValues.Edit(c => {
      c.MoltenCooldownSpeed = canal;
      c.TapMoldCooldownCoefficient = tapMold;
      c.MoldPedestalCooldownCoefficient = pedestal;
    });

  public MissedTimeSmallTests() => Cooling(0f, 0f, 0f);

  public void Dispose() => Cooling(_canal, _tapMold, _pedestal);

  #region Production machines

  private static LeftPlant Converter() =>
    new ConverterRig().WithVessel().Charge(1000, 1700f).Left();

  private static LeftPlant Stack() {
    var (world, _) = PipeTestWorld.Run(4, capEnds: true);
    var at = new BlockPos(0, 0, 0);
    BlockEntitySmokeStack stack = SmokeStackTests.Stack(world, at);
    world.Place(at, stack.Block, stack);
    SmokeStackTests.Commission(stack, world.Networks);
    float drawn = 0f;
    return new LeftPlant {
      World = world,
      Machines = [at],
      Returned = () =>
        SmokeStackTests.Commission(
          (BlockEntitySmokeStack)world.GetBlockEntity(at)!,
          world.Networks
        ),
      Step = () => {
        var net = (PipeNetwork)world.NetworkAt(at)!;
        net.TryProduceGas(
          200f,
          400f,
          "Exhaust",
          world.Accessor,
          maxOutputPressure: 10f
        );
        float before = net.State?.Volume ?? 0f;
        Second(world);
        drawn += before - (net.State?.Volume ?? 0f);
      },
      Figure = () => drawn,
    };
  }

  internal static LeftPlant Production(string machine) =>
    machine switch {
      "convertercontrol" => Converter(),
      "smokestack" => Stack(),
      _ => throw new ArgumentOutOfRangeException(nameof(machine)),
    };

  // Fails when the fastForward "loaded" of the machine's blocktype is taken out.
  [Theory]
  [InlineData("convertercontrol", true)]
  [InlineData("convertercontrol", false)]
  [InlineData("smokestack", true)]
  [InlineData("smokestack", false)]
  public void A_production_machine_works_no_missed_hour(
    string machine,
    bool away
  ) => MissedTime.NightChangesNothing(() => Production(machine), away);

  #endregion

  #region Machines with a tick of their own

  private static void Second(TestWorld world) {
    world.Tick(1);
    world.AdvanceBlockEntityTime(1000);
  }

  /// <summary>A blower on a shaft at <paramref name="speed"/> whose main gives up to <paramref name="drawn"/>
  /// litres a second.</summary>
  internal static LeftPlant Blower(
    float speed = 1f,
    float drawn = float.MaxValue
  ) {
    var (scene, blower, port, main) = MachinePinTests.Blower();
    ReflectionHelpers.SetField(
      port,
      "network",
      new MechanicalNetwork { Speed = speed }
    );
    var net = scene.NetworkAt<PipeNetwork>(main)!;
    float blown = 0f;
    return new LeftPlant {
      World = scene.World,
      Machines = [blower.Pos],
      Returned = () =>
        RccFake.Complete(scene.World.GetBlockEntity(blower.Pos)!),
      Step = () => {
        Second(scene.World);
        float held = Math.Min(net.State?.Volume ?? 0f, drawn);
        blown += held;
        net.TryConsumeGas(held, scene.World.Accessor);
      },
      Figure = () => blown,
    };
  }

  private const int BellStock = 100;

  // The bell drops a fixed share of its magazine a tick onto the bed under it.
  private static LeftPlant Bell() {
    var world = new TestWorld();
    var at = new BlockPos(0, 16, 0);
    var bell = BellHopperTests.Bell(world, at);
    var hopper = BellHopperTests.HopperAbove(world, at);
    ReflectionHelpers.SetField(bell, "_burdenMagazine", BellStock);
    world.Register(new Item { Code = new("smex:burden"), ItemId = 4242 });
    world.Register(
      TestBlocks.Configure(
        new Block { EntityClass = "CoalPile" },
        "game:coalpile",
        96
      )
    );
    world.RegisterBlockEntityFactory(
      "CoalPile",
      () => new BlockEntityCoalPile()
    );
    var floor = TestBlocks.Configure(new Block(), "game:rock", 95);
    var air = new Block { Replaceable = 9999, Code = new("air") };
    for (int dx = -1; dx <= 1; dx++)
      for (int dz = -1; dz <= 1; dz++) {
        world.Place(at.AddCopy(dx, -2, dz), floor);
        world.Place(at.AddCopy(dx, -1, dz), air);
      }
    return new LeftPlant {
      World = world,
      Machines = [at],
      Step = () => {
        BellHopperTests.Put(hopper.Inventory, 0, "smex:burden", 1);
        Second(world);
      },
      Figure = () =>
        ((BlockEntityHopperBell)world.GetBlockEntity(at)!).BurdenMagazine,
    };
  }

  /// <summary>A run of a start, a straight and a <paramref name="fitting"/>, fed 5 units a second until metal
  /// falls from it, and on.</summary>
  private static LeftPlant Fitting(
    string fitting,
    Action<BlockEntityMoltenCanal> prime,
    System.Func<BlockEntityMoltenCanal, int> cast
  ) {
    var line = new CanalLine("start", "straight", fitting);
    prime(line[2]);
    TestWorld world = line.Scene.World;
    BlockPos at = line[2].Pos.Copy();
    void Step() {
      line.Pour(0, 5);
      line.Scene.Step(1);
    }
    for (int i = 0; i < 20 && cast(line[2]) == 0; i++)
      Step();
    Assert.NotEqual(0, cast(line[2]));
    return new LeftPlant {
      World = world,
      Machines = [at],
      Step = Step,
      Figure = () => cast((BlockEntityMoltenCanal)world.GetBlockEntity(at)!),
    };
  }

  private static LeftPlant Pedestal() =>
    Fitting(
      "pedestal",
      be => {
        var pedestal = (BlockEntityMoltenCanalMoldPedestal)be;
        pedestal.IsMold = true;
        ReflectionHelpers.SetProperty(
          pedestal,
          nameof(pedestal.MoldMaxUnits),
          200
        );
      },
      be => ((BlockEntityMoltenCanalMoldPedestal)be).MoldCurrentUnits
    );

  private static LeftPlant Tap() =>
    Fitting(
      "tap",
      be => {
        var tap = (BlockEntityMoltenCanalTap)be;
        tap.IsBarrel = true;
        if (!tap.IsPouring)
          tap.TryTogglePouring();
      },
      be => ((BlockEntityMoltenCanalTap)be).BarrelCurrentUnits
    );

  // The tally of a pour that has ended, which the start clears by its own seconds.
  private static LeftPlant Start() {
    var line = new CanalLine("start", "straight");
    TestWorld world = line.Scene.World;
    int units = 20;
    ((BlockEntityMoltenCanalStart)line[0]).ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, MoltenClock.Iron, 1700f)!,
      ref units,
      1700f
    );
    BlockPos at = line[0].Pos.Copy();
    return new LeftPlant {
      World = world,
      Machines = [at],
      Step = () => Second(world),
      Figure = () =>
        (int)
          ReflectionHelpers.GetField(world.GetBlockEntity(at)!, "_pourTally")!,
    };
  }

  internal static LeftPlant OwnTick(string machine) =>
    machine switch {
      "mpblower" => Blower(),
      "hopperbell" => Bell(),
      "moltencanalmoldpedestal" => Pedestal(),
      "moltencanaltap" => Tap(),
      "moltencanalstart" => Start(),
      _ => throw new ArgumentOutOfRangeException(nameof(machine)),
    };

  // Fails when the machine's tick is given the calendar's hours for its seconds, or is run again for each of them;
  // a pedestal and a tap empty their cell in one tick, and fail when that is paid again for each.
  [Theory]
  [InlineData("mpblower", true)]
  [InlineData("mpblower", false)]
  [InlineData("hopperbell", true)]
  [InlineData("hopperbell", false)]
  [InlineData("moltencanalmoldpedestal", true)]
  [InlineData("moltencanalmoldpedestal", false)]
  [InlineData("moltencanaltap", true)]
  [InlineData("moltencanaltap", false)]
  [InlineData("moltencanalstart", true)]
  [InlineData("moltencanalstart", false)]
  public void A_small_machine_works_no_missed_hour(string machine, bool away) =>
    MissedTime.NightOfOwnTicksChangesNothing(() => OwnTick(machine), away);

  #endregion

  #region Cooling

  // The game cools a stack above 200 C faster by a two-hundredth of its temperature, taken at its last update.
  // Fails when a barrel's metal keeps its heat over the hours, or loses units to them.
  [Theory]
  [InlineData("moltenbarrel", true)]
  [InlineData("moltenbarrel", false)]
  public void A_barrel_cools_by_the_hours_and_keeps_its_units(
    string _,
    bool away
  ) {
    Cooling(_canal, _tapMold, _pedestal);
    var world = new TestWorld();
    MoltenClock.RegisterMetals(world);
    var at = new BlockPos(0, 0, 0);
    var barrel = new BlockEntityMoltenBarrel();
    world.Place(
      at,
      TestBlocks.Configure(new Block(), "smex:moltenbarrel", 50),
      barrel
    );
    world.Attach(barrel);
    int units = 100;
    barrel.ReceiveLiquidMetal(
      MoltenMetal.CreateStack(world.World, MoltenClock.Iron, 1700f)!,
      ref units,
      1700f
    );
    var plant = new LeftPlant {
      World = world,
      Machines = [at],
      Step = () => Second(world),
      Figure = () =>
        ((BlockEntityMoltenBarrel)world.GetBlockEntity(at)!).Temperature,
    };

    float night = plant.Run(MissedTime.Night, away).Figure;

    Assert.Equal(
      1700f
        - (float)MissedTime.Night
          * SmexValues.MoltenCooldownSpeed
          * SmexValues.BarrelCooldownCoefficient
          * (1700f / 200f),
      night,
      0
    );
    Assert.Equal(
      100,
      plant.Machine<BlockEntityMoltenBarrel>().CurrentUnitAmount
    );
  }

  #endregion

  /// <summary>The timekeepers whose missed time another class tests, and the ones that miss none.</summary>
  private static readonly Dictionary<string, string> Elsewhere = new() {
    ["BlockEntityBlastFurnace"] = nameof(FullReservoirTests),
    ["BlockEntityCowperStove"] = nameof(MissedTimeTests),
    ["CoalPileBurdenPatches"] = nameof(UnmanagedBurdenTests),
    ["SteelmakingExpandedModSystem"] =
      "looks through the slots of players online, and has no block to leave",
  };

  // Fails when a source file of smex takes a tick or reads the calendar with no row here and no entry above.
  [Fact]
  public void Every_timekeeper_of_smex_has_a_row_or_a_reason() =>
    MissedTime.EveryTimekeeper(
      "smex",
      typeof(MissedTimeSmallTests),
      Elsewhere.Keys
    );
}

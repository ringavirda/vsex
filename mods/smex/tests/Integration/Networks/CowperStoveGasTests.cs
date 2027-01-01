using System.Linq;
using ExpandedLib;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using SteelmakingExpanded.BlockStructures.CowperStove.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// What the cowper stove takes and passes on at its four ports, what it reads, and how it cools when
/// its structure is broken.
/// </summary>
public class CowperStoveGasTests {
  private const string Idle = "smex:cowperstove-status-idle";
  private const string Mixing = "smex:cowperstove-status-exhaustmix";
  private const string HeatingUp = "smex:cowperstove-status-heatingup";
  private const string HeatingGas = "smex:cowperstove-status-heating";
  private const string NoOutlet = "smex:cowperstove-status-nooutlet";

  #region Exhaust intake

  [Theory]
  [InlineData("Air")]
  [InlineData("Steam")]
  public void A_gas_that_is_not_exhaust_stays_in_the_intake_pipe(string gas) {
    var rig = new CowperRig();
    Hold(rig, rig.Exhaust, gas, 40f, 900f);

    rig.Tick();

    Assert.Equal(40f, rig.Exhaust.State!.Volume, 3);
    Assert.Equal(20f, rig.CoreTemperature, 3);
    Assert.Equal(0f, Litres(rig.SpentOut));
    Assert.Equal(Idle, Status(rig.Stove));
  }

  [Fact]
  public void A_stove_whose_outlet_is_full_takes_no_exhaust_and_says_so() {
    var rig = new CowperRig { SpentVented = false };
    Hold(rig, rig.SpentOut, "Exhaust", 30f);
    Hold(rig, rig.Exhaust, "Exhaust", 60f, 900f);

    rig.Tick();

    Assert.Equal(60f, rig.Exhaust.State!.Volume, 3);
    Assert.Equal(20f, rig.CoreTemperature, 3);
    Assert.False((bool)ReflectionHelpers.GetField(rig.Stove, "_soaking")!);
    Assert.Equal(NoOutlet, Status(rig.Stove));
  }

  [Fact]
  public void The_stove_takes_the_exhaust_its_outlet_takes() {
    var rig = new CowperRig { SpentVented = false };
    Hold(rig, rig.SpentOut, "Exhaust", 20f);
    Hold(rig, rig.Exhaust, "Exhaust", 60f, 900f);

    rig.Tick();

    Assert.Equal(30f, rig.SpentOut.State!.Volume, 3);
    Assert.Equal(50f, rig.Exhaust.State!.Volume, 3);
    Assert.Equal(HeatingUp, Status(rig.Stove));
  }

  [Fact]
  public void The_outlet_gains_no_more_than_a_narrow_intake_pipe_gives() {
    var rig = new CowperRig();
    foreach (BlockPos node in rig.Exhaust.Nodes.ToArray())
      rig.World.Place(node, Narrow());
    rig.Exhaust.OnTopologyChanged();
    Hold(rig, rig.Exhaust, "Exhaust", 60f, 900f);

    rig.Tick();

    Assert.Equal(50f, rig.Exhaust.State!.Volume, 3);
    Assert.Equal(10f, rig.SpentOut.State!.Volume, 3);
  }

  [Fact]
  public void Exhaust_that_mixes_with_air_leaves_by_the_outlet() {
    var rig = new CowperRig();
    Hold(rig, rig.AirIn, "Air", 60f);
    Hold(rig, rig.Exhaust, "Exhaust", 60f, 900f);

    rig.Tick();

    Assert.Equal(
      60f - SmexValues.CowperIntakeVolume,
      rig.Exhaust.State!.Volume,
      3
    );
    Assert.Equal(60f - rig.Exhaust.State!.Volume, Litres(rig.SpentOut), 3);
    Assert.Equal(20f, rig.CoreTemperature, 3);
    Assert.Equal(0f, rig.AirInVolume, 3);
    Assert.Equal(Mixing, Status(rig.Stove));
  }

  // The exhaust valve is shut with 40 L behind it, and the air is on.
  [Fact]
  public void Exhaust_left_at_the_intake_clears_and_the_stove_blows() {
    var rig = new CowperRig();
    ReflectionHelpers.SetField(rig.Stove, "_internalTemperature", 1000f);
    Hold(rig, rig.Exhaust, "Exhaust", 40f, 900f);

    for (int i = 0; i < 3; i++) {
      Hold(rig, rig.AirIn, "Air", 60f);
      rig.Tick();
    }

    Assert.Equal(0f, rig.Exhaust.State!.Volume, 3);
    Assert.Equal(60f, rig.HotBlastVolume, 3);
    Assert.Equal(HeatingGas, Status(rig.Stove));
  }

  [Fact]
  public void A_stove_whose_outlet_is_full_keeps_the_air_in_its_pipe() {
    var rig = new CowperRig { SpentVented = false };
    ReflectionHelpers.SetField(rig.Stove, "_internalTemperature", 1000f);
    Hold(rig, rig.SpentOut, "Exhaust", 30f);
    Hold(rig, rig.Exhaust, "Exhaust", 60f, 900f);
    Hold(rig, rig.AirIn, "Air", 60f);

    rig.Tick();

    Assert.Equal(60f, rig.AirInVolume, 3);
    Assert.Equal(0f, rig.HotBlastVolume);
    Assert.Equal(NoOutlet, Status(rig.Stove));
  }

  // An open end lets out 8 L/s at 1 atm.
  [Fact]
  public void A_stove_whose_outlet_is_open_to_the_air_takes_what_the_end_lets_out() {
    var rig = new CowperRig { SpentVented = false };
    for (int i = 0; i < 10; i++)
      Second();
    float core = rig.CoreTemperature;
    float before = rig.Exhaust.State!.Volume;

    rig.Tick();

    Assert.Equal(16f, before - rig.Exhaust.State!.Volume, 1);
    float gained =
      (900f - core)
      * SmexValues.CowperHeatingSpeedDefault
      * 16f
      / SmexValues.CowperIntakeVolume;
    float lost = (core + gained - 20f) * SmexValues.CowperIdleCoolingSpeed;
    Assert.Equal(core + gained - lost, rig.CoreTemperature, 2);
    Assert.Equal(HeatingUp, Status(rig.Stove));

    void Second() {
      Hold(rig, rig.Exhaust, "Exhaust", 60f, 900f);
      rig.Tick();
      rig.World.Tick(1);
      Hold(rig, rig.Exhaust, "Exhaust", 60f, 900f);
    }
  }

  [Theory]
  [InlineData(1f)]
  [InlineData(12f)]
  public void The_charge_follows_the_exhaust_taken(float litres) {
    float full = GainOver(SmexValues.CowperIntakeVolume);

    Assert.Equal(
      full * litres / SmexValues.CowperIntakeVolume,
      GainOver(litres),
      4
    );
  }

  private static float GainOver(float litres) =>
    new CowperRig().ChargeFromExhaust(1200f, litres).CoreTemperature - 20f;

  #endregion

  #region Passthrough

  [Fact]
  public void Water_in_the_passthrough_does_not_leave_by_the_hot_outlet() {
    var rig = new CowperRig();
    ReflectionHelpers.SetField(rig.Stove, "_internalTemperature", 1000f);
    Hold(rig, rig.AirIn, "Water", 25f);

    rig.Tick();

    Assert.Equal(0f, rig.HotBlastVolume);
    Assert.Equal(25f, rig.AirInVolume, 3);
    Assert.Equal(Idle, Status(rig.Stove));
  }

  [Fact]
  public void A_stove_with_water_in_the_passthrough_charges() {
    var rig = new CowperRig();
    Hold(rig, rig.AirIn, "Water", 60f);

    rig.ChargeFromExhaust(1200f);

    Assert.True(rig.CoreTemperature > 21f, $"was {rig.CoreTemperature} C");
    Assert.Equal(HeatingUp, Status(rig.Stove));
  }

  #endregion

  #region Coal pile

  [Fact]
  public void A_coal_pile_that_is_not_lit_does_not_speed_the_charge() {
    Assert.Equal(GainOver(24f), GainWith("ore-anthracite", lit: false), 4);
  }

  [Theory]
  [InlineData("ore-anthracite")]
  [InlineData("coke")]
  public void A_burning_coal_pile_speeds_the_charge(string fuel) {
    float rate =
      fuel == "coke"
        ? SmexValues.CowperHeatingSpeedOtherCoal
        : SmexValues.CowperHeatingSpeedAnthracite;

    Assert.Equal(
      GainOver(24f) * rate / SmexValues.CowperHeatingSpeedDefault,
      GainWith(fuel, lit: true),
      3
    );
  }

  private static float GainWith(string fuel, bool lit) {
    var rig = new CowperRig();
    BlockPos below = rig.Stove.Pos.DownCopy();
    var pile = new BlockEntityCoalPile();
    rig.World.Place(
      below,
      TestBlocks.Configure(new Block(), "game:coalpile", 60),
      pile
    );
    rig.World.Attach(pile);
    pile.inventory[0].Itemstack = new ItemStack(
      new Item(61) { Code = new AssetLocation("game", fuel) },
      16
    );
    ReflectionHelpers.SetField(pile, "burning", lit);
    return rig.ChargeFromExhaust(1200f, 24f).CoreTemperature - 20f;
  }

  #endregion

  #region Broken open

  [Fact]
  public void A_broken_stove_cools_to_the_room_and_its_sinks_follow() {
    var rig = new CowperRig();
    BlockEntityHeatSink[] sinks = Sinks(rig);
    Heat(rig, sinks, 1000f);
    ReflectionHelpers.SetProperty(rig.Stove, "StructureComplete", false);

    for (int i = 0; i < 10; i++)
      ReflectionHelpers.Invoke(rig.Stove, "DriveProductionTick", 1f);

    float lost = 980f * (1f - (float)System.Math.Pow(0.9994, 10));
    Assert.Equal(1000f - lost, rig.CoreTemperature, 1);
    Assert.All(
      sinks,
      s => Assert.InRange(s.Temperature, rig.CoreTemperature, 996f)
    );
  }

  [Fact]
  public void A_stove_loaded_broken_ticks_and_one_that_breaks_goes_on_ticking() {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));
    var stove = new BlockEntityCowperStove();
    world.Place(
      new BlockPos(0, 4, 0),
      TestBlocks.Configure(
        new Block(),
        "smex:cowperstove-north",
        85,
        ("side", "north")
      ),
      stove
    );
    ReflectionHelpers.SetField(stove, "_internalTemperature", 1000f);
    world.Initialize(stove);

    world.FireBlockEntityTicks();

    Assert.True(
      (float)ReflectionHelpers.GetField(stove, "_internalTemperature")! < 1000f,
      "a stove loaded broken should cool"
    );
    Assert.False(
      ((BlockEntityMultiblockStructure)stove).StopsProductionWhenNotReady
    );
  }

  [Fact]
  public void The_sinks_of_a_removed_intake_are_cold() {
    var rig = new CowperRig();
    BlockEntityHeatSink[] sinks = Sinks(rig);
    Heat(rig, sinks, 1000f);

    rig.Stove.OnBlockRemoved();

    Assert.All(sinks, s => Assert.Equal(20f, s.Temperature));
  }

  [Fact]
  public void The_sinks_of_an_unloaded_intake_keep_their_heat() {
    var rig = new CowperRig();
    BlockEntityHeatSink[] sinks = Sinks(rig);
    Heat(rig, sinks, 1000f);

    rig.Stove.OnBlockUnloaded();

    Assert.All(sinks, s => Assert.Equal(1000f, s.Temperature));
  }

  private static BlockEntityHeatSink[] Sinks(CowperRig rig) =>
    Enumerable
      .Range(0, 4)
      .Select(y => {
        var pos = (BlockPos)
          ReflectionHelpers.Invoke(rig.Stove, "GetGlobalPos", 0, y, 1)!;
        var sink = new BlockEntityHeatSink();
        rig.World.Place(
          pos,
          TestBlocks.Configure(new Block(), "smex:heatsink", 80),
          sink
        );
        rig.World.Attach(sink);
        return sink;
      })
      .ToArray();

  private static void Heat(
    CowperRig rig,
    BlockEntityHeatSink[] sinks,
    float temperature
  ) {
    ReflectionHelpers.SetField(rig.Stove, "_internalTemperature", temperature);
    foreach (BlockEntityHeatSink sink in sinks)
      sink.Temperature = temperature;
  }

  #endregion

  #region Look-at line

  [Fact]
  public void The_state_is_sent_and_the_line_is_made_by_the_reader() {
    var rig = new CowperRig { SpentVented = false };
    Hold(rig, rig.SpentOut, "Exhaust", 30f);
    Hold(rig, rig.Exhaust, "Exhaust", 60f, 900f);
    rig.Tick();
    var sent = new TreeAttribute();
    rig.Stove.ToTreeAttributes(sent);

    Assert.DoesNotContain(
      sent,
      a => a.Value.GetValue() is string s && s.Contains("cowperstove-status")
    );
    var reader = new CowperRig();
    reader.Stove.FromTreeAttributes(sent, reader.World.World);
    Assert.Equal(NoOutlet, Status(reader.Stove));
  }

  [Fact]
  public void The_gas_being_heated_is_sent() {
    var rig = new CowperRig();
    Hold(rig, rig.AirIn, "Steam", 25f);
    rig.Tick();
    var sent = new TreeAttribute();
    rig.Stove.ToTreeAttributes(sent);

    Assert.Equal("Steam", sent.GetString("stoveMedium"));
  }

  #endregion

  private static string Status(BlockEntityCowperStove stove) =>
    (string)ReflectionHelpers.Invoke(stove, "StatusText")!;

  private static float Litres(PipeNetwork net) => net.State?.Volume ?? 0f;

  private static void Hold(
    CowperRig rig,
    PipeNetwork net,
    string medium,
    float litres,
    float temperature = 20f
  ) {
    float max = net.Nodes.Count * ExlibValues.LitresPerPipe;
    net.RestoreState(
      new PipeNetworkState {
        MediumType = medium,
        Volume = litres,
        MaxVolume = max,
        Pressure = litres / max,
        Temperature = temperature,
      }
    );
    net.BroadcastUpdate(rig.World.Accessor);
  }

  private static Block Narrow() {
    var pipe = new NarrowPipe();
    TestBlocks.Configure(
      pipe,
      "ppex:pipe-straight-iron-ns",
      70,
      ("material", "iron"),
      ("type", "straight"),
      ("orientation", "ns")
    );
    ReflectionHelpers.SetProperty(pipe, "Type", "straight");
    ReflectionHelpers.SetProperty(pipe, "Orientation", "ns");
    return pipe;
  }

  private sealed class NarrowPipe : BlockPipe {
    public override float ThroughputFor(string? medium) => 10f;
  }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using PipesAndPowerExpanded.BlockStructures.Engine;
using PipesAndPowerExpanded.BlockStructures.Engine.Blocks;
using PipesAndPowerExpanded.Tests;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace SteelmakingExpanded.Tests;

/// <summary>
/// The production machines of ppex and smex run by the seconds they tick, never by the calendar. A boiler or a stove
/// loaded mid-run from its save golden onto its shipped block, with the hours of a night away from it or beside it,
/// stands as it would have without them.
/// </summary>
public class MissedTimeTests {
  private const double Night = 8;

  private const string Cornish = "ppex-boilercornish-boiling";
  private const string Lancashire = "ppex-boilerlancashire-heating";
  private const string Stove = "smex-cowperstove-heating";

  /// <summary>Loads <paramref name="golden"/>, runs a second, lets <paramref name="hours"/> pass, runs another and
  /// returns the saved tree by key. <paramref name="away"/> saves and unloads the machine for the hours;
  /// <paramref name="replay"/> strips the block of its attributes, so it declares no <c>fastForward</c>.</summary>
  private static Dictionary<string, string> Run(
    string golden,
    double hours,
    bool away,
    bool replay = false
  ) {
    SaveGolden saved = SaveGoldens.Read(golden);
    TestWorld world = SaveRegistry.Instance.Wire(new TestWorld());
    var block = (Block)
      ReflectionHelpers.Invoke(
        OrientedPartsScene.Loaded(saved.BlockCode),
        "MemberwiseClone"
      )!;
    if (replay)
      block.Attributes = new JsonObject(new JObject());
    BlockEntity be = SaveGoldens.Load(saved, world, block);
    BlockPos at = be.Pos.Copy();
    Second(world);
    if (away) {
      SaveGolden left = SaveGoldens.Capture(be);
      world.Unload(at);
      world.AdvanceHours(hours);
      SaveGoldens.Load(left, world, block);
    } else
      world.AdvanceHours(hours);
    Second(world);
    var tree = new TreeAttribute();
    world.GetBlockEntity(at)!.ToTreeAttributes(tree);
    return tree.Where(e => e.Key != "pm_lastHours")
      .ToDictionary(e => e.Key, e => e.Value.ToJsonToken());
  }

  // Under the 3 s the structure monitor waits, so a machine loaded without its walls still produces.
  private static void Second(TestWorld world) {
    world.Tick(1);
    world.AdvanceBlockEntityTime(1000);
  }

  // Fails when the blocktype's fastForward "loaded" is taken out. The last assertion holds the run to one that a
  // replayed night changes.
  [Theory]
  [InlineData(Cornish)]
  [InlineData(Lancashire)]
  [InlineData(Stove)]
  public void A_machine_takes_nothing_for_the_hours_it_was_away(string golden) {
    Assert.Equal(Run(golden, 0, away: true), Run(golden, Night, away: true));
    Assert.NotEqual(
      Run(golden, 0, away: true, replay: true),
      Run(golden, Night, away: true, replay: true)
    );
  }

  // Fails when the stove's fastForward "loaded" is taken out.
  [Fact]
  public void A_stove_takes_nothing_for_a_night_slept_beside_it() =>
    Assert.Equal(Run(Stove, 0, away: false), Run(Stove, Night, away: false));

  internal static LeftPlant AirBlower() {
    Scene scene = new Scene().Network("pipe", s => new PipeNetwork(s));
    var plant = new AirBlowerPlant(scene, new(0, 8, 0));
    scene.Build();
    plant.Steam(7f);
    BlockPos inlet = plant.Engine.Pos.AddCopy(
      ((BlockEngineCornish)plant.Engine.Block).SteamInletFace
    );
    return new LeftPlant {
      World = scene.World,
      Machines = [plant.Engine.Pos, plant.Blower.Pos],
      Step = () => scene.Step(1),
      Returned = () =>
        RccFake.Complete(
          (BlockEntityEngine)scene.World.GetBlockEntity(plant.Engine.Pos)!
        ),
      Figure = () =>
        plant.BlastVolume + scene.NetworkAt<PipeNetwork>(inlet)!.State!.Volume,
    };
  }

  // Fails when the fastForward "loaded" of the air blower and its engine is taken out.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void An_air_blower_blows_no_missed_hour(bool away) =>
    MissedTime.NightChangesNothing(AirBlower, away);

  // Fails when BlockEntityBoiler.ApplyEvaporation takes nothing.
  [Theory]
  [InlineData(Cornish)]
  [InlineData(Lancashire)]
  public void A_boiler_loses_a_nights_evaporation_and_nothing_else(
    string golden
  ) {
    Dictionary<string, string> none = Run(golden, 0, away: false);
    Dictionary<string, string> night = Run(golden, Night, away: false);

    Assert.Equal(
      IndustryValues.EvaporationLitresPerDay * Night / 24,
      Water(none) - Water(night),
      2
    );
    none.Remove("waterVolume");
    night.Remove("waterVolume");
    Assert.Equal(none, night);
  }

  private static double Water(Dictionary<string, string> tree) =>
    double.Parse(tree["waterVolume"], CultureInfo.InvariantCulture);

  // Fails when a production machine's blocktype declares no fastForward.
  [Fact]
  public void Every_production_machine_of_ppex_and_smex_runs_only_while_loaded() {
    Dictionary<string, Type> entities = SaveRegistry
      .Instance.Registrations.GroupBy(r => r.Name)
      .ToDictionary(g => g.Key, g => g.Last().Type);
    List<Block> machines =
    [
      .. LoadedLine.Blocks.Where(b =>
        b.EntityClass != null
        && entities.TryGetValue(b.EntityClass, out Type? type)
        && (
          type.IsAssignableTo(typeof(BlockEntityProductionMachine))
          || type.IsAssignableTo(typeof(BlockEntityMultiblockMachine))
        )
      ),
    ];

    Assert.Equal(11, machines.Select(b => b.EntityClass).Distinct().Count());
    Assert.Empty(
      machines
        .Where(b => b.Attributes?["fastForward"].AsString() != "loaded")
        .Select(LoadedLine.Blocktype)
        .Distinct()
    );
  }
}

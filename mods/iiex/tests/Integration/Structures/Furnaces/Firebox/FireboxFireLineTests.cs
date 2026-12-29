using System.Linq;
using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Heating;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the firebox's fire line: burning while the furnace fires, unlit while fuel waits, nothing when
/// the bed is empty and the fire is out.</summary>
public class FireboxFireLineTests {
  private static (
    BlockEntityHeatingFurnace furnace,
    BlockEntityFirebox part
  ) Rig(int units) {
    var furnace = new BlockEntityHeatingFurnace {
      Pos = new BlockPos(0, 16, 0),
    };
    StructureRig rig = Stand(
      furnace,
      BlockHeatingFurnaceCore.Definitions("iiex").Single(),
      furnace.Pos,
      "iiex:furnace-heatingcore-tier1",
      "north"
    );
    LoadFireboxes(rig, furnace, units, lit: false);
    BlockPos cell = furnace.FireboxCells.First();
    return (furnace, (BlockEntityFirebox)rig.World.GetBlockEntity(cell)!);
  }

  private static string Info(BlockEntityFirebox part) {
    var sb = new StringBuilder();
    part.GetBlockInfo(null!, sb);
    return sb.ToString();
  }

  // Fails when a fired furnace's firebox stops saying the fire burns.
  [Fact]
  public void A_firing_furnace_says_the_fire_burns() {
    var (furnace, part) = Rig(2);
    ReflectionHelpers.SetField(furnace, "_state", FurnaceState.Firing);

    string info = Info(part);

    Assert.Contains("iiex:firebox-fire-burning", info);
    Assert.DoesNotContain("iiex:firebox-fire-unlit", info);
  }

  // Fails when fuel in an idle furnace's firebox stops reading unlit.
  [Fact]
  public void Fuel_in_an_idle_furnace_reads_unlit() {
    var (_, part) = Rig(2);

    string info = Info(part);

    Assert.Contains("iiex:firebox-fire-unlit", info);
    Assert.DoesNotContain("iiex:firebox-fire-burning", info);
  }

  // Fails when an empty bed in an idle furnace prints a fire line.
  [Fact]
  public void An_empty_bed_in_an_idle_furnace_prints_no_fire_line() {
    var (_, part) = Rig(0);

    Assert.DoesNotContain("firebox-fire", Info(part));
  }

  // Fails when a retort furnace's melting state shows as melting instead of firing.
  [Fact]
  public void A_retort_furnace_shows_melting_as_firing() {
    var retort = new BlockEntityCokeOven();
    ReflectionHelpers.SetField(retort, "_state", FurnaceState.Melting);

    Assert.Equal(
      FurnaceState.Firing,
      ReflectionHelpers.GetProperty(retort, "StateShown")
    );

    ReflectionHelpers.SetField(retort, "_state", FurnaceState.Idle);
    Assert.Equal(
      FurnaceState.Idle,
      ReflectionHelpers.GetProperty(retort, "StateShown")
    );
  }
}

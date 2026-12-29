using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola's one tap: the slag leaves by it after the iron, and the hearth and board lines about
/// it.</summary>
public class CupolaOneTapTests {
  private const string SlagLine =
    "Slag is running: plug the tap, or set a ladle for it";
  private const string TuyeresLine =
    "The iron is close to the tuyeres: tap it, or the cupola goes out";

  private static void Drain(CupolaRig rig) =>
    ReflectionHelpers.Invoke(rig.Furnace, "DrainOpenTaps");

  private static CupolaRig Open(PoolMaterial material) {
    var rig = new CupolaRig(charge: -1);
    SpillRig.Register(rig.World);
    ShaftOutTests.Floor(rig.World, rig.Furnace.IronHole.SpoutPos()!);
    rig.Furnace.Pool.AddLiquid(material, 300, 1600f);
    rig.Furnace.IronHole.SetPlugged(false);
    return rig;
  }

  // Fails when the slag waits for a canal or ladle (mutant: DrainIronTap asks HasSinkBelow alone) or cannot fall
  // (mutant: the hole spills only as a slag tap).
  [Fact]
  public void Slag_runs_to_the_floor_from_the_open_iron_tap() {
    CupolaRig rig = Open(PoolMaterial.Slag);

    Drain(rig);

    Assert.True(rig.Furnace.PooledSlagUnits < 300);
  }

  // Fails when iron spills from a tap with nothing under it (mutant: SlagRunsAtIronTap without its liquid iron
  // test).
  [Fact]
  public void Iron_stays_behind_an_open_tap_with_nothing_under_it() {
    CupolaRig rig = Open(PoolMaterial.Iron);
    rig.Furnace.Pool.AddLiquid(PoolMaterial.Slag, 100, 1600f);

    Drain(rig);

    Assert.Equal(300, rig.Furnace.PooledMetalUnits);
    Assert.Equal(100, rig.Furnace.PooledSlagUnits);
  }

  // Fails when the hearth says nothing of running slag (mutant: SlagRunningLine null), says it over iron (mutant:
  // the liquid iron test dropped) or at a stopped tap (mutant: the IsPlugged test dropped).
  [Fact]
  public void The_hearth_names_running_slag_only_at_an_open_tap_with_no_iron() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    CupolaRig slag = Open(PoolMaterial.Slag);
    Assert.Contains(SlagLine, FurnaceInfo.Read(slag.Furnace, null, false));

    slag.Furnace.IronHole.SetPlugged(true);
    Assert.DoesNotContain(
      SlagLine,
      FurnaceInfo.Read(slag.Furnace, null, false)
    );

    CupolaRig iron = Open(PoolMaterial.Iron);
    iron.Furnace.Pool.AddLiquid(PoolMaterial.Slag, 100, 1600f);
    Assert.DoesNotContain(
      SlagLine,
      FurnaceInfo.Read(iron.Furnace, null, false)
    );
  }

  // Fails when the warning is gone (mutant: PoolWarningLine null) or comes at a full band free (mutant: <= for <).
  [Theory]
  [InlineData(8960 - 640, false)]
  [InlineData(8960 - 639, true)]
  public void A_lit_cupola_warns_under_one_band_below_the_tuyeres(
    int iron,
    bool warns
  ) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = new CupolaRig().FeedBlast().BlowIn().Tick(2);
    rig.SetMoltenCastIron(iron);

    Assert.Equal(
      warns,
      FurnaceInfo.Read(rig.Furnace, null, false).Contains(TuyeresLine)
    );
    Assert.Equal(
      warns,
      FurnaceInfo.Read(rig.Furnace, null, true).Contains(TuyeresLine)
    );
  }

  // Fails when the board is silent on charge the hearth has no room for (mutant: ChargeOverLine null) or names
  // charge that fits (mutant: its comparison dropped).
  [Fact]
  public void The_board_names_charged_iron_that_will_not_fit() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = new CupolaRig().FeedBlast().BlowIn().Tick(2);
    int charged = rig.Furnace.ChargedProductUnits;
    Assert.True(charged > 0);
    // SetMoltenCastIron adds to the pool.
    rig.SetMoltenCastIron(
      rig.Furnace.IronCapacityUnits - charged - rig.Furnace.PooledMetalUnits
    );
    Assert.DoesNotContain(
      "more than the hearth has room for",
      FurnaceInfo.Read(rig.Furnace, null, true)
    );

    rig.SetMoltenCastIron(1);

    Assert.Contains(
      $"Charged, not yet melted: {charged} u, more than the hearth has room for",
      FurnaceInfo.Read(rig.Furnace, null, true)
    );
  }
}

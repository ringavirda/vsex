using System.Text;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaft furnaces' not-lit line, read in the shipped English lang.</summary>
[Collection(LangCollection.Name)]
public class ShaftNotLitInfoTests {
  private static string Info(BlockEntityShaftFurnace furnace, TestWorld world) {
    var sb = new StringBuilder();
    furnace.GetBlockInfo(world.Player().Player, sb);
    return sb.ToString();
  }

  // Fails when the not-lit line reads the shaft's fill again (mutant: the shaft override calls the base's
  // `_cachedIsFull` branch), which the board never fills.
  [Fact]
  public void A_cupola_charged_as_its_board_asks_reads_ready_when_unlit() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = new CupolaRig(charge: 3000).FeedBlast().Tick(2);

    string info = Info(rig.Furnace, rig.World);

    Assert.True(rig.Furnace.CanBlowIn);
    Assert.Contains("Charged: hold a flame at an open tap", info);
    Assert.DoesNotContain("full charge", info);
  }

  // Fails when the cold blast furnace's not-lit line reads the shaft's fill (same mutant as the cupola's).
  [Fact]
  public void A_part_charged_cold_blast_furnace_reads_ready_when_unlit() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = ColdBlastFurnaceScenes.CompleteUnlit(2 * 320);
    rig.RunLive(2);

    string info = Info(rig.Core, rig.World);

    Assert.True(rig.Core.CanBlowIn);
    Assert.Contains("Charged: hold a flame at an open tap", info);
    Assert.DoesNotContain("full charge", info);
  }

  // Fails when an empty shaft reads ready or a full-charge wait instead of the lacking-coke line.
  [Fact]
  public void An_empty_cold_blast_furnace_reads_the_lacking_coke_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    var rig = ColdBlastFurnaceScenes.CompleteUnlit(-1);

    string info = Info(rig.Core, rig.World);

    Assert.False(rig.Core.CanBlowIn);
    Assert.Contains("No coke at the tuyeres", info);
    Assert.DoesNotContain("Charged, not lit", info);
    Assert.DoesNotContain("full charge", info);
  }
}

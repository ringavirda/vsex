using ExpandedLib.Industry.Molten;
using ExpandedLib.Testing;
using IronIndustryExpanded.Patches;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins <see cref="ToolMoldHeatGatePatch"/>, the prefix on vanilla's tool-mold <c>CanReceive</c>:
/// above the clay ceiling it refuses a pour into a <c>game</c> or <c>iiex</c> mold and leaves any other
/// domain's mold to vanilla.</summary>
public class ToolMoldHeatGatePatchTests {
  private const string Iron = "game:ingot-iron";
  private const string Copper = "game:ingot-copper";
  private const string PigIron = "iiex:ingot-pigiron";
  private const float HotIron = 1640f;

  /// <summary>Runs the prefix for a pour of <paramref name="metalCode"/> at <paramref name="temperature"/> C into a
  /// small tool mold coded <paramref name="code"/>; returns whether the original runs and the result the prefix left.</summary>
  private static (bool runsOriginal, bool result) HotPourInto(
    string code,
    float temperature = HotIron,
    string metalCode = Iron
  ) {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    world.RegisterItem(Copper, 1084f);
    world.RegisterItem(PigIron, 1150f);
    var block = TestBlocks.Configure(
      new BlockToolMold(),
      code,
      900,
      ("materialtype", "fired"),
      ("tooltype", "ingot")
    );
    var mold = new BlockEntityToolMold();
    world.Place(new BlockPos(0, 0, 0), block, mold);
    world.Initialize(mold);
    var metal = MoltenMetal.CreateStack(world.World, metalCode, temperature)!;

    bool result = true;
    bool runsOriginal = ToolMoldHeatGatePatch.CanReceivePrefix(
      mold,
      metal,
      ref result
    );
    return (runsOriginal, result);
  }

  [Theory]
  [InlineData("game:toolmold-burned-ingot-north")]
  [InlineData("iiex:toolmold-burned-ingot-north")]
  public void A_hot_pour_into_a_vanilla_or_iiex_mold_is_refused(string code) {
    var (runsOriginal, result) = HotPourInto(code);

    Assert.False(runsOriginal);
    Assert.False(result);
  }

  // Fails when the domain check is dropped: the smex mold is refused like vanilla's.
  [Fact]
  public void A_hot_pour_into_another_domains_mold_is_left_to_vanilla() {
    var (runsOriginal, result) = HotPourInto(
      "smex:toolmold-burned-fired-plate"
    );

    Assert.True(runsOriginal);
    Assert.True(result);
  }

  // Fails when the ceiling drops below 1340 (the copper pour at 1340 is refused) or the comparison turns non-strict (1340 refused).
  [Fact]
  public void A_copper_pour_at_the_ceiling_is_taken_and_one_degree_over_is_refused() {
    var (runsAtCeiling, _) = HotPourInto(
      "game:toolmold-burned-ingot-north",
      1340f,
      Copper
    );
    var (runsOver, resultOver) = HotPourInto(
      "game:toolmold-burned-ingot-north",
      1341f,
      Copper
    );

    Assert.True(runsAtCeiling);
    Assert.False(runsOver);
    Assert.False(resultOver);
  }

  // Fails when the iron check is removed from the gate: the 1200 C pour below the ceiling is taken.
  [Fact]
  public void An_iiex_iron_pour_below_the_ceiling_is_refused() {
    var (runsOriginal, result) = HotPourInto(
      "game:toolmold-burned-ingot-north",
      1200f,
      PigIron
    );

    Assert.False(runsOriginal);
    Assert.False(result);
  }
}

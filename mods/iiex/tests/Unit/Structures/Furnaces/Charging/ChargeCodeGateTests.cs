using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Kilns;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the code-string charge gates, <c>Burden.IsCode</c> and <c>IsChargeCode</c>, against their stack-based counterparts.</summary>
public class ChargeCodeGateTests {
  #region Harness

  private const string OreCode = "iiex:burden";
  private const string RemeltCode = "iiex:remeltburden";
  private const string Coke = "game:coke";

  /// <summary>What a cupola melts: metal, through the <c>scrap</c> material role.</summary>
  private const string PigCode = "iiex:metalchunk-pigiron";

  /// <summary>The shaft's second fuel.</summary>
  private const string Charcoal = "game:charcoal";

  /// <summary>A stack of <paramref name="code"/>.</summary>
  private static ItemStack Stack(string code) {
    var loc = new AssetLocation(code);
    return new ItemStack(new Item { Code = loc, ItemId = 8100 }, 1);
  }

  private static BlockEntityBlastFurnaceCold Blast() => new();

  private static BlockEntityCupolaFurnace Cupola() => new();

  private static bool IsCharge(BlockEntityFurnaceCore be, string code) =>
    (bool)ReflectionHelpers.Invoke(be, "IsChargeCode", code)!;

  // `IsChargeCode` and `IsChargeItem` are one seam, two routes, asserted as a pair.

  #endregion

  #region Burden reads the same from a code as from a stack

  [Theory]
  [InlineData(OreCode, true)]
  // `iiex:remeltburden` is retired and must keep reading as "not burden".
  [InlineData(RemeltCode, false)]
  [InlineData(Coke, false)]
  [InlineData("game:coalpile", false)]
  [InlineData("", false)]
  public void A_code_is_burden_exactly_when_a_stack_of_it_is(
    string code,
    bool expected
  ) {
    Assert.Equal(expected, Burden.IsCode(code));
    // The literal above states the answer; this states that the two routes cannot come apart.
    if (code.Length > 0)
      Assert.Equal(Burden.Is(Stack(code)), Burden.IsCode(code));
  }

  [Fact]
  public void Null_is_not_burden_and_answers_rather_than_throws() {
    // Runs on the tick path; must answer, not throw, on a defaulted segment.
    Assert.False(Burden.IsCode(null));
    Assert.False(Burden.Is(null));
  }

  [Fact]
  public void Fuel_is_not_burden_which_is_how_the_raceway_is_recognised() {
    // TryIgniteCharge finds coke under the column by testing that the lowest band is not burden.
    Assert.False(Burden.IsCode(Coke));
    Assert.False(Burden.IsCode("game:charcoal"));
  }

  #endregion

  #region The furnace gate reads the same from a code as from a stack

  [Fact]
  public void A_blast_furnace_takes_burden_and_refuses_a_retired_code_through_both_routes() {
    BlockEntityBlastFurnaceCold be = Blast();

    Assert.True(IsCharge(be, OreCode));
    Assert.True(IsCharge(be, Coke)); // fuel is charge on a shaft - the two-stream split

    Assert.False(IsCharge(be, RemeltCode));
    Assert.False(IsCharge(be, "game:rock-granite"));

    // The code route and the stack route must return the same answer for the same material.
    foreach (
      string code in new[] { OreCode, Coke, RemeltCode, "game:rock-granite" }
    )
      Assert.Equal(be.IsChargeItem(Stack(code)), IsCharge(be, code));
  }

  [Fact]
  public void A_cupola_takes_scrap_and_refuses_burden_through_both_routes() {
    // The cupola takes no burden at all: it charges metal directly.
    BlockEntityCupolaFurnace be = Cupola();

    Assert.True(IsCharge(be, PigCode));
    Assert.False(IsCharge(be, OreCode));
    Assert.False(IsCharge(be, RemeltCode)); // retired code

    // Both routes must return the same answer.
    foreach (string code in new[] { PigCode, OreCode, RemeltCode })
      Assert.Equal(be.IsChargeItem(Stack(code)), IsCharge(be, code));
  }

  [Fact]
  public void A_cupola_still_counts_its_coke_as_charge() {
    // The cupola's override must keep the inherited `|| IsFuelCode` half.
    BlockEntityCupolaFurnace be = Cupola();

    foreach (string fuel in new[] { Coke, Charcoal }) {
      Assert.True(IsCharge(be, fuel));
      Assert.True(be.IsChargeItem(Stack(fuel)));
    }
    // The metal it melts, not only its fuel.
    Assert.True(IsCharge(be, PigCode));
    Assert.True(be.IsChargeItem(Stack(PigCode)));
  }

  [Fact]
  public void Fuel_is_charge_on_a_shaft_and_burden_is_not_fuel() {
    // A shaft furnace burns fuel as its own bands, not as a fraction stamped on the burden.
    foreach (
      BlockEntityFurnaceCore be in new BlockEntityFurnaceCore[] { Blast() }
    ) {
      Assert.True(IsCharge(be, OreCode));

      // `IsFuelCode` is a `Roles.Fuel` lookup, not a string compare against a single fuel.
      foreach (string fuel in new[] { Coke, Charcoal }) {
        Assert.True(IsCharge(be, fuel));
        Assert.True(BlockEntityFurnaceCore.IsFuelCode(fuel));
        Assert.False(Burden.IsCode(fuel));
      }
    }

    // Coke reaches the shaft as its own layers, not stamped into the burden.
  }

  #endregion

  #region The kiln takes what it makes

  private const string KilnChargeCode = "iiex:kilncharge";
  private const string RoastedCode = "iiex:roasted-ironstone";
  private const string ClinkerCode = "iiex:oreclinker";

  // Fails when the column gate takes only the kiln charge: the first roasted band then stalls the kiln.
  [Theory]
  [InlineData(KilnChargeCode, true)]
  [InlineData(RoastedCode, true)]
  [InlineData(ClinkerCode, true)]
  [InlineData("game:crushed-iron", true)]
  [InlineData("iiex:crushed-ironstone", true)]
  [InlineData(Coke, false)]
  [InlineData("game:ore-bituminouscoal", false)]
  [InlineData(OreCode, false)]
  [InlineData("", false)]
  public void A_kiln_column_takes_its_charge_its_products_and_every_ore(
    string code,
    bool expected
  ) => Assert.Equal(expected, IsCharge(new BlockEntityCalciningKiln(), code));

  // Fails when the stack gate widens to the column gate: the hopper then takes ore and clinker.
  [Theory]
  [InlineData(KilnChargeCode, true)]
  [InlineData(RoastedCode, false)]
  [InlineData(ClinkerCode, false)]
  [InlineData("game:crushed-iron", false)]
  public void A_kiln_hopper_takes_only_the_charge(string code, bool expected) =>
    Assert.Equal(
      expected,
      new BlockEntityCalciningKiln().IsChargeItem(Stack(code))
    );

  #endregion
}

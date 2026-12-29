using ExpandedLib.Testing;
using IronIndustryExpanded;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins <see cref="ClayHeatGate.WouldShatter"/>, the ceramic-tier heat ceiling and its exemptions.</summary>
public class ClayHeatGateTests {
  private static Block SmallClayMold() =>
    TestBlocks.Configure(
      new BlockToolMold(),
      "game:toolmold-ingot",
      2001,
      ("tooltype", "ingot")
    );

  private static Block LargeClayMold() =>
    TestBlocks.Configure(
      new BlockToolMold(),
      "game:toolmold-anvil",
      2002,
      ("tooltype", "anvil")
    );

  private static Block CastIronMold() =>
    TestBlocks.Configure(
      new BlockCastMold(),
      "iiex:casting-mold-ingot",
      2003,
      ("tooltype", "plate")
    );

  private static float Ceiling => IiexValues.ClayMoldHeatCeiling;

  #region Small clay molds are gated

  [Fact]
  public void An_iron_hot_pour_shatters_a_small_clay_mold() {
    Assert.True(ClayHeatGate.WouldShatter(SmallClayMold(), 1400f));
  }

  [Fact]
  public void A_bronze_pour_leaves_a_small_clay_mold_intact() {
    // Copper (1084) is the hottest vanilla casting metal and still sits below the ceiling.
    Assert.False(ClayHeatGate.WouldShatter(SmallClayMold(), 1084f));
  }

  [Fact]
  public void Metal_exactly_at_the_ceiling_still_casts() {
    // Strict comparison: at the ceiling the clay holds, one degree over it cracks.
    Assert.False(ClayHeatGate.WouldShatter(SmallClayMold(), Ceiling));
    Assert.True(ClayHeatGate.WouldShatter(SmallClayMold(), Ceiling + 1f));
  }

  // Fails when the ceiling drops below 1340 (a copper pour of 1305 from a coke firepit shatters the mold) or rises past it.
  [Fact]
  public void The_ceiling_is_what_a_vanilla_crucible_pours() {
    Assert.False(ClayHeatGate.WouldShatter(SmallClayMold(), 1305f));
    Assert.False(ClayHeatGate.WouldShatter(SmallClayMold(), 1340f));
    Assert.True(ClayHeatGate.WouldShatter(SmallClayMold(), 1341f));
  }

  // Fails when the iron check is removed (iron at 1200 passes) or applied to every metal (copper at 1340 shatters).
  [Fact]
  public void Iiex_iron_shatters_at_any_heat_and_other_metal_only_above_the_ceiling() {
    Assert.True(
      ClayHeatGate.WouldShatter(SmallClayMold(), 1200f, "iiex:ingot-castiron")
    );
    Assert.True(
      ClayHeatGate.WouldShatter(SmallClayMold(), 1200f, "iiex:ingot-pigiron")
    );
    Assert.False(
      ClayHeatGate.WouldShatter(SmallClayMold(), 1340f, "game:ingot-copper")
    );
  }

  #endregion

  #region Exemptions

  [Fact]
  public void A_large_tool_mold_is_exempt_even_when_glowing_hot() {
    // Anvil and helve-hammer molds are cast from molten iron in the canal tap.
    Assert.False(ClayHeatGate.WouldShatter(LargeClayMold(), 1500f));
  }

  [Fact]
  public void Our_own_cast_iron_mold_never_shatters() {
    Assert.False(ClayHeatGate.WouldShatter(CastIronMold(), 1500f));
  }

  [Fact]
  public void A_non_mold_block_and_null_are_ignored() {
    Assert.False(ClayHeatGate.WouldShatter(new Block(), 1500f));
    Assert.False(ClayHeatGate.WouldShatter(null, 1500f));
  }

  #endregion
}

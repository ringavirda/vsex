using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Rendering;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The sand flasks' block light: the principal's cell glows from the liquid metal in the cavity, in the
/// canal's steps and with the glow hold.</summary>
public class SandFlaskGlowTests {
  private static readonly BlockPos At = new(32, 8, 32, 0);

  private static CastingCellScenes Stand(string station) {
    CastingCellScenes rig = station switch {
      "small" => CastingCellScenes.RammedFull(),
      "long" => CastingCellScenes.RammedFullLongFlask(),
      "floor" => CastingCellScenes.RammedFullFloorFlask(),
      _ => CastingCellScenes.RammedFullPitFlask(),
    };
    rig.World.World.Side.Returns(EnumAppSide.Server);
    return rig;
  }

  private static byte LightAt(CastingCellScenes rig) =>
    rig.World.GetBlock(At).GetLightHsv(rig.World.Accessor, At)[2];

  [Theory]
  [InlineData("small")]
  [InlineData("long")]
  [InlineData("floor")]
  [InlineData("pit")]
  // Fails when the station gives no light of its own, or reads a fixed level.
  public void Liquid_metal_in_the_cavity_lights_the_principal_in_its_step(
    string station
  ) {
    CastingCellScenes rig = Stand(station);
    Assert.Equal(0, LightAt(rig));

    rig.Pour(100, 1300f).Tick();

    byte want = HeatGlow.Light(1300f);
    Assert.True(want > 0);
    Assert.Equal(want, rig.Cell.LitGlow);
    Assert.Equal(want, LightAt(rig));
  }

  [Theory]
  [InlineData("small")]
  [InlineData("pit")]
  // Fails when a set cast keeps the light past the hold, or the hold is gone and the light drops at once.
  public void A_set_cast_goes_dark_after_the_hold(string station) {
    CastingCellScenes rig = Stand(station);
    rig.Pour(100, 1300f).Tick();
    byte glow = rig.Cell.LitGlow;
    Assert.True(glow > 0);

    rig.CoolToHardened();
    Assert.Equal(glow, LightAt(rig));

    rig.World.AdvanceHours(GlowHold.Hours * 2);
    rig.Tick();
    Assert.Equal(0, rig.Cell.LitGlow);
    Assert.Equal(0, LightAt(rig));
  }

  [Theory]
  [InlineData("small")]
  [InlineData("floor")]
  // Fails when a cast that has set but is still above the first light step keeps lighting the cell.
  public void A_cast_set_above_the_first_step_gives_no_light(string station) {
    CastingCellScenes rig = Stand(station);
    rig.Pour(100, 900f);
    BEBehaviorMoltenCell cell = rig.Cell.GetBehavior<BEBehaviorMoltenCell>()!;
    cell.UpdateThermal(rig.World.World);
    Assert.True(cell.Solidified);
    Assert.True(HeatGlow.Light(cell.CellTemperature) > 0);

    rig.Tick();

    Assert.Equal(0, rig.Cell.LitGlow);
    Assert.Equal(0, LightAt(rig));
  }

  [Theory]
  [InlineData("small")]
  [InlineData("long")]
  [InlineData("floor")]
  [InlineData("pit")]
  // Fails when a broken flask leaves its light (mutant: the GlowRelight.Clear call of
  // BlockEntitySandCastingCell.OnBlockRemoved removed).
  public void A_broken_flask_takes_its_light_out(string station) {
    CastingCellScenes rig = Stand(station);
    rig.Pour(100, 1300f).Tick();
    byte glow = rig.Cell.LitGlow;
    Assert.True(glow > 0);
    rig.World.Accessor.ClearReceivedCalls();

    rig.Cell.OnBlockRemoved();

    GlowRelightTests.ReceivedRemoval(rig.World.Accessor, glow, rig.Cell.Pos);
    Assert.Equal(0, rig.Cell.LitGlow);
  }
}

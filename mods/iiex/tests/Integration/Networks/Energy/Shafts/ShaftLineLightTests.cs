using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Block light read through a bare line of shafts with the game's chunk illuminator.</summary>
public class ShaftLineLightTests {
  private const string ShaftPath = "iiex/blocktypes/mpenergy/shaft.json";
  private const int ShaftId = 1;
  private const int LampId = 2;
  private const int WallId = 3;
  private const int Glow = 24;
  private static readonly BlockPos Lamp = new(40, 40, 40);

  private const int GameDefaultAbsorption = 99;
  private const int Sky = 24;

  private static int ShaftAbsorption() =>
    DefinitionGoldens
      .Collect(
        "iiex",
        typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly
      )
      .OfType<ExBlockDef>()
      .Single(d => DefinitionGoldens.RelativePath(d) == ShaftPath)
      .ToJson()["lightAbsorption"]
      ?.Value<int>()
    ?? GameDefaultAbsorption;

  /// <summary>Lights a sunlit world with a bare line of five shaft cells of the given absorption, open on every
  /// side, and reads the sunlight in the cell directly under the line's middle.</summary>
  private static int SunUnderLine(int absorption) {
    var rig = new LightRig(
      Substitute.For<IBlockAccessor>(),
      new List<Block>
      {
        new() { BlockId = 0 },
        new() { BlockId = ShaftId, LightAbsorption = absorption },
      }
    );
    for (int i = 1; i <= 5; i++)
      rig.SetBlock(new BlockPos(Lamp.X + i, Lamp.Y, Lamp.Z), ShaftId);
    rig.LightSky();
    return rig.Sunlight(new BlockPos(Lamp.X + 3, Lamp.Y - 1, Lamp.Z));
  }

  /// <summary>Lights <see cref="Lamp"/> at the mouth of a tunnel of five shaft cells of the given absorption, walled
  /// in by absorbing cells, and reads the light in the tunnel's middle cell.</summary>
  private static int Read(int absorption) {
    var rig = new LightRig(
      Substitute.For<IBlockAccessor>(),
      new List<Block>
      {
        new() { BlockId = 0 },
        new() { BlockId = ShaftId, LightAbsorption = absorption },
        new() { BlockId = LampId, LightHsv = new byte[] { 8, 7, Glow } },
        new() { BlockId = WallId, LightAbsorption = 99 },
      }
    );
    for (int i = 1; i <= 5; i++)
      for (int dy = -1; dy <= 1; dy++)
        for (int dz = -1; dz <= 1; dz++)
          rig.SetBlock(
            new BlockPos(Lamp.X + i, Lamp.Y + dy, Lamp.Z + dz),
            dy == 0 && dz == 0 ? ShaftId : WallId
          );
    rig.SetBlock(Lamp, LampId);
    return rig.Light(new BlockPos(Lamp.X + 3, Lamp.Y, Lamp.Z));
  }

  // Fails when the shaft loads at the game's default absorption: the lamp's light does not enter the line's cells.
  [Fact]
  public void A_bare_shaft_line_passes_light_through_its_cells() {
    Assert.Equal(Glow - 3, Read(ShaftAbsorption()));
  }

  // Fails when the shaft loads at the game's default absorption: the sunlight coming down through the line is
  // stopped and the cell under it is lit only from the side.
  [Fact]
  public void A_bare_shaft_line_lets_the_sun_through_to_the_cell_under_it() {
    Assert.Equal(Sky, SunUnderLine(ShaftAbsorption()));
  }

  // Fails when the rig stops reading absorption: a line of 99 would then pass the sun straight down too.
  [Fact]
  public void A_line_at_the_default_absorption_leaves_the_cell_under_it_lit_from_the_side_only() {
    Assert.Equal(Sky - 1, SunUnderLine(GameDefaultAbsorption));
  }

  // Fails when the rig stops reading absorption: a tunnel of 99 would then pass light too.
  [Fact]
  public void A_line_at_the_default_absorption_blocks_the_light_in_its_cells() {
    Assert.Equal(0, Read(99));
  }
}

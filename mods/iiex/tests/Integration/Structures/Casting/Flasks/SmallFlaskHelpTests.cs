using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The small flask's placed help: each line shows only in the state its click needs.</summary>
public class SmallFlaskHelpTests {
  private const string Ram = "iiex:smallflask-help-ram";
  private const string Imprint = "iiex:smallflask-help-imprint";
  private const string Shakeout = "iiex:smallflask-help-shakeout";

  private static string[] HelpOf(CastingCellScenes rig) {
    var sel = new BlockSelection { Position = rig.Cell.Pos.Copy() };
    return
    [
      .. rig
        .Cell.Block.GetPlacedBlockInteractionHelp(
          rig.World.World,
          sel,
          rig.Player
        )
        .Select(w => w.ActionLangCode)
        .Where(code => code.StartsWith("iiex:smallflask-help-")),
    ];
  }

  // Fails when the small flask offers no help, or ram and imprint ignore the sand level.
  [Theory]
  [InlineData(SandStationLevel.Empty, new[] { Ram })]
  [InlineData(SandStationLevel.Full, new[] { Imprint })]
  public void Sand_and_imprint_follow_the_sand_level(
    SandStationLevel sand,
    string[] expected
  ) {
    var rig = CastingCellScenes.RammedFull();
    ReflectionHelpers.SetField(rig.Cell, "_sand", sand);

    Assert.Equal(expected, HelpOf(rig));
  }

  // Fails when the shake-out line shows over liquid metal, or is lost once the casting hardens.
  [Fact]
  public void Shakeout_waits_for_the_casting_to_harden() {
    var rig = CastingCellScenes.RammedFull();
    rig.Interact(
      rig.PatternStack(
        "castchequerplates",
        size: "smallflask",
        capacity: 100,
        outputQuantity: 1,
        outputCode: "iiex:castplate-chequer"
      )
    );
    rig.Pour(100, 1500f);
    Assert.DoesNotContain(Shakeout, HelpOf(rig));

    rig.CoolToHardened();

    Assert.Equal([Shakeout], HelpOf(rig));
  }
}

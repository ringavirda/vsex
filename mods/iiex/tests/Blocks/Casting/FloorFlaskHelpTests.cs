using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The floor flask's placed help: each line shows only in the state its click needs, and the wrong
/// core's refusal names the core the flask takes.</summary>
public class FloorFlaskHelpTests {
  private const string Ram = "iiex:floorflask-help-ram";
  private const string Imprint = "iiex:floorflask-help-imprint";
  private const string Press = "iiex:floorflask-help-press";
  private const string Shakeout = "iiex:floorflask-help-shakeout";
  private const string Straight = "iiex:drysandcore-castpipestraight";
  private const string Bend = "iiex:drysandcore-castpipebend";

  private static ItemStack Pattern(CastingCellScenes rig) =>
    rig.PatternStack(
      "castchequerplates",
      size: "floorflask",
      capacity: 3 * StructuralCastItemDefinitions.ChequerPlateUnits,
      outputQuantity: 3,
      outputCode: "iiex:castplate-chequer"
    );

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
        .Where(code => code.StartsWith("iiex:floorflask-help-")),
    ];
  }

  // Fails when the ram line is offered to a flask that already holds full sand, or never to an empty one.
  [Theory]
  [InlineData(SandStationLevel.Empty, new[] { Ram })]
  [InlineData(SandStationLevel.Full, new[] { Imprint })]
  public void Sand_and_imprint_follow_the_sand_level(
    SandStationLevel sand,
    string[] expected
  ) {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    ReflectionHelpers.SetField(rig.Cell, "_sand", sand);

    Assert.Equal(expected, HelpOf(rig));
  }

  // Fails when the press line is offered before an impression exists, or after the last piece is bedded.
  [Fact]
  public void Press_shows_between_the_first_piece_and_the_last() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    Assert.DoesNotContain(Press, HelpOf(rig));

    rig.Interact(Pattern(rig));
    Assert.Equal([Press], HelpOf(rig));

    rig.Interact(Pattern(rig));
    rig.Interact(Pattern(rig));
    Assert.Equal(3, rig.Cell.Pressed);
    Assert.Empty(HelpOf(rig));
  }

  // Fails when the shake-out line shows over liquid metal, where the click only refuses, or is lost once it hardens.
  [Fact]
  public void Shakeout_waits_for_the_casting_to_harden() {
    var rig = CastingCellScenes.RammedFullFloorFlask();
    rig.Interact(Pattern(rig));
    rig.Pour(100, 1500f);
    Assert.DoesNotContain(Shakeout, HelpOf(rig));

    rig.CoolToHardened();

    Assert.Equal([Shakeout], HelpOf(rig));
  }

  // Fails when the core line is never offered, or stays once the piece has its core.
  [Fact]
  public void The_core_is_offered_until_the_piece_holds_it() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    rig.CoreStack(Straight);
    rig.Interact(
      rig.PatternStack("castpipestraight", size: "pitflask", core: Straight)
    );
    Assert.Equal(["iiex:floorflask-help-core"], HelpOf(rig));

    rig.Interact(rig.CoreStack(Straight));

    Assert.Empty(HelpOf(rig));
  }

  // Fails when the refusal names the core held, or none, and not the core the pattern takes.
  [Fact]
  public void The_wrong_core_refusal_names_the_core_the_flask_takes() {
    var rig = CastingCellScenes.RammedFullPitFlask();
    rig.CoreStack(Straight);
    rig.Interact(
      rig.PatternStack(
        "castpipestraight",
        size: "pitflask",
        capacity: 300,
        outputQuantity: 3,
        share: 40,
        core: Straight
      )
    );

    rig.Interact(rig.CoreStack(Bend));

    string needed = new ItemStack(
      rig.World.GetItem(new AssetLocation(Straight))
    ).GetName();
    string held = new ItemStack(
      rig.World.GetItem(new AssetLocation(Bend))
    ).GetName();
    Assert.Equal("iiex-flask-wrongcore", rig.LastError);
    Assert.Equal([needed], rig.LastErrorParams);
    Assert.NotEqual(needed, held);
  }
}

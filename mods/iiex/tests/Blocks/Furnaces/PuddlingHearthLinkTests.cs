using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling furnace standing on its hearth part: the bed it carries and the cell that bed works
/// in.</summary>
public class PuddlingHearthLinkTests {
  #region Harness

  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>A puddling furnace stood complete at <paramref name="side"/> on its hearth layout.</summary>
  private static (
    BlockEntityPuddlingFurnace Furnace,
    PuddlingHearth Bed,
    StructureRig Rig
  ) Stood(string side) {
    var furnace = new BlockEntityPuddlingFurnace();
    StructureRig rig = Stand(
      furnace,
      BlockPuddlingHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-puddlinghearth",
      side
    );
    return (furnace, furnace.Hearth, rig);
  }

  #endregion

  #region The anchor carries its bed

  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_furnace_completes_and_carries_its_bed(string side) {
    var (furnace, bed, _) = Stood(side);

    // Never forced: Stand's Complete runs the machine's own monitor tick.
    Assert.True(
      furnace.StructureComplete,
      $"the furnace did not complete at {side}"
    );
    Assert.Same(furnace, bed.Furnace);
  }

  // Fails when a bed cell in a furnace stops offering the rabble or the paddle over a bath with a ball on the bed
  // through the open door, or the tap cell offers anything over a bed with no worked-out bath.
  [Fact]
  public void A_bed_in_a_furnace_offers_the_rabble_and_the_paddle() {
    var (furnace, bed, rig) = Stood("north");
    Assert.True(bed.TryFettle());
    for (int row = 0; row < PuddlingHearthLayout.Rows; row++)
      for (int i = 0; i < PuddlingHearthLayout.PigsPerRow; i++)
        Assert.True(bed.TryChargePig(row));
    Assert.True(bed.MeltDown(1f));
    PuddlingBoil.ToNature(bed);
    ReflectionHelpers.SetProperty(furnace, "_internalTemp", 1450f);
    Assert.True(bed.TryRabble());
    furnace.ToggleMain();
    Block hearth = TestBlocks.Configure(
      new BlockPuddlingHearth(),
      "iiex:furnace-puddlinghearth-n",
      901,
      ("side", "north")
    );
    ReflectionHelpers.SetField(hearth, "api", rig.World.Api);
    var principal = new BlockSelection {
      Position = furnace.Pos.Copy(),
      SelectionBoxId = BlockPuddlingHearth.BedControl,
    };

    string[] help =
    [
      .. ((IFillerInteractionTarget)hearth)
        .GetFillerInteractionHelp(
          rig.World.World,
          principal,
          null!,
          rig.Cell(0, 1, -1)
        )
        .Select(wi => wi.ActionLangCode),
    ];

    Assert.Contains(IiexLang.HearthHelpRabble, help);
    Assert.Contains(IiexLang.HearthHelpDraw, help);
    Assert.Empty(
      hearth.GetPlacedBlockInteractionHelp(
        rig.World.World,
        new BlockSelection { Position = furnace.Pos.Copy() },
        null!
      )
    );
  }

  /// <summary>The bed cell is the one <c>ShaftCentre</c> names, and it turns with the
  /// structure.</summary>
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_bed_cell_is_the_rotated_shaft_centre(string side) {
    var (furnace, _, rig) = Stood(side);

    Assert.Equal(
      rig.Cell(0, 0, -1),
      (BlockPos)ReflectionHelpers.GetProperty(furnace, "ShaftCentrePos")!
    );
  }

  /// <summary>The HUD prints the pigs and chunks the bed holds, then its capacity.</summary>
  // Fails when the HUD counts charge units in whole pigs instead of the pigs and chunks charged.
  [Fact]
  public void The_hud_counts_the_pigs_and_chunks_the_bed_holds() {
    var (furnace, bed, rig) = Stood("north");
    Vec3i cell = PuddlingCasingLayout.FirePrincipal;
    var fire = new BlockEntityPuddlingFirebox {
      Pos = rig.Cell(cell.X, cell.Y, cell.Z),
      Block = TestBlocks.Configure(
        new BlockPuddlingFirebox(),
        "iiex:furnace-puddlingfirebox-n",
        2,
        ("type", "puddlingfirebox"),
        ("side", "north")
      ),
    };
    rig.World.Place(fire.Pos, fire.Block, fire);
    rig.World.Attach(fire);
    CasingRig.Complete(rig.World, furnace, fire);
    Assert.True(bed.TryFettle());
    Assert.True(bed.TryChargePig(0));
    Assert.True(bed.TryChargeChunk(1));
    Assert.True(bed.TryChargeChunk(1));

    const string key = IiexLang.PuddlinghearthCharge;
    TestLang
      .Service.Get(key, Arg.Any<object[]>())
      .Returns(ci => key + "|" + string.Join("|", ci.Arg<object[]>()));
    string info;
    try {
      var sb = new StringBuilder();
      furnace.GetBlockInfo(null!, sb);
      info = sb.ToString();
    } finally {
      TestLang
        .Service.Get(key, Arg.Any<object[]>())
        .Returns(ci => ci.Arg<string>());
    }

    Assert.Contains($"{key}|1|2|{PuddlingHearthLayout.PigCapacity}", info);
  }

  #endregion
}

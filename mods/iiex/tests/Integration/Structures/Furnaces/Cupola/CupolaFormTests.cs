using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cupola forms only from finished parts: the hearth part at its last stage, the top part's cell
/// likewise, and the tuyeres read off the hearth's cells when it completes.</summary>
public class CupolaFormTests {
  private const int MonitorMs = 3000;

  private static ExRightClickConstruction Build(BlockEntity be, int completed) {
    var construction = new ExRightClickConstruction {
      Stages =
      [
        new ExConstructionStage { Name = "north-tuyere" },
        new ExConstructionStage { Name = "south-tuyere" },
      ],
      CurrentCompletedStage = completed,
    };
    var rcc = new ExRightClickConstructable(be);
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    ReflectionHelpers.SetField(rcc, "Api", be.Api);
    be.Behaviors.Add(rcc);
    return construction;
  }

  private static void Monitor(CupolaRig rig) =>
    rig.World.AdvanceBlockEntityTime(MonitorMs);

  private static IReadOnlyList<BlockPos> Tuyeres(CupolaRig rig) =>
    (IReadOnlyList<BlockPos>)
      ReflectionHelpers.GetField(rig.Furnace, "_tuyeres")!;

  // Fails when a hearth part below its last stage still counts as the furnace's core cell.
  [Fact]
  public void UnfinishedHearth_DoesNotForm() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false);
    ExRightClickConstruction hearth = Build(rig.Furnace, completed: 0);

    Monitor(rig);

    Assert.False(rig.Furnace.StructureComplete);
    Assert.True(rig.Structure.Missing == 1, rig.Structure.MissingReport);
    Assert.Contains("is at stage 0", rig.Structure.MissingReport);

    hearth.CurrentCompletedStage = 1;
    Monitor(rig);

    Assert.True(rig.Furnace.StructureComplete, rig.Structure.MissingReport);
    Assert.Equal(0, rig.Structure.Missing);
  }

  // Fails when a part standing on the door cell below its last stage still counts as the top part.
  [Fact]
  public void UnfinishedTop_DoesNotForm() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    ExRightClickConstruction top = Build(rig.Door!, completed: 0);

    Monitor(rig);

    Assert.False(rig.Furnace.StructureComplete);
    Assert.True(rig.Structure.Missing == 1, rig.Structure.MissingReport);
    Assert.Contains(
      rig.Structure.Cell(1, 5, 0).ToString(),
      rig.Structure.MissingReport
    );

    top.CurrentCompletedStage = 1;
    Monitor(rig);

    Assert.True(rig.Furnace.StructureComplete, rig.Structure.MissingReport);
  }

  // Fails when completing does not rescan the tuyeres: they stay empty after a hearth is finished.
  [Fact]
  public void Formed_FromParts() {
    var rig = new CupolaRig(charge: -1, tuyereBlocks: false).WithTunnelDoor();
    ExRightClickConstruction hearth = Build(rig.Furnace, completed: 1);
    ExRightClickConstruction top = Build(rig.Door!, completed: 1);
    Monitor(rig);
    ReflectionHelpers.SetField(rig.Furnace, "_tuyeres", new List<BlockPos>());
    hearth.CurrentCompletedStage = 0;
    top.CurrentCompletedStage = 0;
    Monitor(rig);
    Assert.False(rig.Furnace.StructureComplete);
    Assert.Empty(Tuyeres(rig));

    hearth.CurrentCompletedStage = 1;
    top.CurrentCompletedStage = 1;
    Monitor(rig);

    Assert.True(rig.Furnace.StructureComplete, rig.Structure.MissingReport);
    Assert.Equal(0, rig.Structure.Missing);
    Assert.Equal(
      [rig.Structure.Cell(0, 2, -1), rig.Structure.Cell(0, 2, 1)],
      Tuyeres(rig).OrderBy(p => p.Z).ToArray()
    );
  }

  private static bool Takes(string glyph, string code) =>
    WildcardUtil.Match(new AssetLocation(glyph), new AssetLocation(code));

  // Fails when a middle cell stops taking a lined face of either family or takes a brick still to be lined or a
  // common face (mutants: the linedface alternative dropped from CupolaLining, "lined" added to it).
  [Theory]
  [InlineData("iiex:bandedbrick-linedface-tan-w", true)]
  [InlineData("iiex:hoopedbrick-linedface-gray-s", true)]
  [InlineData("iiex:hoopedbrick-face-tier2-e", true)]
  [InlineData("iiex:bandedbrick-plain-tier3", true)]
  [InlineData("iiex:bandedbrick-lined-red-e", false)]
  [InlineData("iiex:bandedbrick-face-red-n", false)]
  [InlineData("iiex:hoopedbrick-face-red-n", false)]
  [InlineData("game:refractorybricks-good-tier1", false)]
  public void A_middle_cell_takes_a_lined_or_refractory_bound_brick(
    string code,
    bool taken
  ) => Assert.Equal(taken, Takes(IiexCodes.CupolaLining, code));

  // Fails when a corner stops taking a bound brick of some kind or takes a plain one (mutant: Hooped narrowed to
  // hooped tier 1 to 3).
  [Theory]
  [InlineData("iiex:hoopedbrick-corner-red-e", true)]
  [InlineData("iiex:hoopedbrick-plain-black-n", true)]
  [InlineData("iiex:bandedbrick-face-cream-w", true)]
  [InlineData("iiex:bandedbrick-plain-tan", true)]
  [InlineData("game:claybricks-good-red", false)]
  [InlineData("game:refractorybricks-good-tier1", false)]
  public void A_corner_takes_any_bound_brick(string code, bool taken) =>
    Assert.Equal(taken, Takes(IiexCodes.Hooped, code));

  // Fails when the layout holds a cell beside the shaft at y8 or above (mutant: the ring back in layer 8).
  [Fact]
  public void Only_the_shaft_cell_is_wanted_from_the_chimney_up() {
    var rig = new CupolaRig(charge: -1);
    BlockPos axis = rig.Structure.Cell(0, 8, 0);

    var high = rig.Structure.Cells.Where(c => c.Pos.Y >= axis.Y).ToList();

    Assert.NotEmpty(high);
    Assert.All(high, c => Assert.Equal((axis.X, axis.Z), (c.Pos.X, c.Pos.Z)));
  }
}

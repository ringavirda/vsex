using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The shaper's block on its layout plan: the cells, the shaft port on the body cell, the boxes of the ram's
/// travel and the refusal of an occupied footprint.
/// </summary>
public class ShaperTests {
  private static JObject Attributes() =>
    (JObject)
      DefinitionLayouts.Resolved(IiexFileDefs.Block("forming/shaper"))[
        "attributes"
      ]!;

  private static JArray FillerOffsetsJson() =>
    (JArray)Attributes()["fillerOffsets"]!;

  private static JToken Cell(int x, int y, int z) =>
    FillerOffsetsJson()
      .Single(o => (int)o["x"]! == x && (int)o["y"]! == y && (int)o["z"]! == z);

  // Fails when the footprint drops a cell of the plan, or claims (1,0,-1) or (1,0,0) again.
  [Fact]
  public void Footprint_is_the_plan() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (0, 0, -1),
      (0, 1, -2),
      (0, 1, -1),
      (0, 1, 0),
      (0, 1, 1),
      (0, 2, -1),
      (0, 2, 0),
    };

    Assert.Equal(expected, cells);
  }

  // Fails when a cell the plan claims with no box is dropped from the footprint or takes a host (mutant: the
  // footprint's (0,1,-2) left unclaimed).
  [Fact]
  public void The_four_former_host_cells_are_claimed_and_boxless() {
    foreach (
      (int x, int y, int z) in new[]
      {
        (0, 1, -2),
        (0, 1, 1),
        (0, 2, -1),
        (0, 2, 0),
      }
    ) {
      JToken cell = Cell(x, y, z);
      Assert.Null(cell["behaviors"]);
      Assert.Equal(0, (cell["collisionBoxes"] as JArray)?.Count ?? 0);
      Assert.Equal(0, (cell["selectionBoxes"] as JArray)?.Count ?? 0);
    }
  }

  // Fails when the shaft host leaves the body cell (0,0,-1) or takes another face than east (mutant: ShaftEast on
  // the west face).
  [Fact]
  public void Port_on_the_body_cell() {
    JToken host = Cell(0, 0, -1);

    JToken port = Assert.Single(host["behaviors"]!);
    Assert.Equal("east", (string)port["face"]!);
    Assert.Equal("mpshaft", (string)port["properties"]!["networkType"]!);
    Assert.Empty(
      FillerOffsetsJson()
        .Where(o => o["behaviors"] is JArray { Count: > 0 })
        .Where(o => (int)o["x"]! != 0 || (int)o["z"]! != -1)
    );
  }

  // Fails when the tool cell carries a control of its own (mutant: the window box added to the plan's cell), or the
  // cutter is not clicked on the moving clapper (mutant: its control dropped from the moving part).
  [Fact]
  public void The_cutter_is_clicked_on_the_moving_clapper() {
    Assert.Null(Cell(0, 1, 0)["controls"]);
    Assert.Equal(
      "cutter",
      (string?)
        JObject
          .Parse(
            File.ReadAllText(
              Path.Combine(
                RepoPaths.Assets("iiex"),
                "layouts",
                "forming",
                "shaper.json"
              )
            )
          )["moving"]
          ?["cutter"]?["control"]
    );
  }

  private static TestWorld WorldWithShaper(out Block shaper) {
    var world = new TestWorld();
    world.Filler.EntityClass = "StructureFiller";
    world.RegisterBlockEntityFactory(
      "StructureFiller",
      () => new BlockEntityStructureFiller()
    );
    world.Register(world.Filler);
    shaper = TestBlocks.Configure(
      new BlockShaper { Attributes = new JsonObject(Attributes()) },
      "iiex:forming-shaper-n",
      100,
      ("type", "shaper"),
      ("side", "n")
    );
    world.Register(shaper);
    return world;
  }

  // Fails when a reserved cell is skipped by the room check: the former host cell (0,1,-2) is blocked here.
  [Fact]
  public void Occupied_cell_refuses() {
    var world = WorldWithShaper(out Block shaper);
    var at = new BlockPos(10, 10, 10);
    var sel = new BlockSelection {
      Position = at.Copy(),
      Face = BlockFacing.UP,
    };
    string failure = "";

    Assert.True(shaper.CanPlaceBlock(world.World, null!, sel, ref failure));

    var stone = TestBlocks.Configure(new Block(), "game:rock-granite", 70);
    stone.SideSolid = new SmallBoolArray(0x3F);
    world.Register(stone);
    world.Place(at.AddCopy(0, 1, -2), stone);

    Assert.False(shaper.CanPlaceBlock(world.World, null!, sel, ref failure));
    Assert.Equal("notenoughspace", failure);
  }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The drilling press's block on its layout plan: eight fillers around the window, the shaft port on the body cell
/// north of it and the plan's controls.
/// </summary>
public class DrillingPressTests {
  private static readonly BlockPos Origin = new(10, 1, 10);

  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockDrillingPress.Definitions("iiex").Single();
    return (JArray)
      DefinitionLayouts.Resolved(def)["attributes"]!["fillerOffsets"]!;
  }

  private static string ShapeFile() =>
    MegablockFrames.ShapeFile(
      (string)
        BlockDrillingPress.Definitions("iiex").Single().ToJson()["shape"]![
          "base"
        ]!
    );

  private static BlockDrillingPress Press() {
    var block = (BlockDrillingPress)
      TestBlocks.Configure(
        new BlockDrillingPress(),
        "iiex:forming-drillingpress-n",
        1,
        ("type", "drillingpress"),
        ("side", "n")
      );
    block.Attributes = new JsonObject(
      DefinitionLayouts.Resolved(
        BlockDrillingPress.Definitions("iiex").Single()
      )["attributes"]!
    );
    return block;
  }

  private static JToken CellJson(int x, int y, int z) =>
    FillerOffsetsJson()
      .Single(o => (int)o["x"]! == x && (int)o["y"]! == y && (int)o["z"]! == z);

  // Fails when a cell the plan dropped, (0,0,-2) or (0,3,0), is declared again, or any plan cell is left out.
  [Fact]
  public void Footprint_is_the_plan() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (0, 0, -1),
      (0, 0, 1),
      (0, 1, -1),
      (0, 1, 0),
      (0, 1, 1),
      (0, 2, -1),
      (0, 2, 0),
      (0, 2, 1),
    };

    Assert.Equal(8, FillerOffsetsJson().Count);
    Assert.Equal(expected, cells);
  }

  // Fails when the shaft port is hosted on the principal or any cell but the body cell north of it (mutant: the host
  // moved to (0,0,-2)).
  [Fact]
  public void Port_on_the_body_cell() {
    Block block = Press();

    List<FillerCell> hosts = StructureFillers
      .FootprintCells(((BlockFilledMegastructure)block), Origin, 0)
      .Where(c => c.Behaviors is { Length: > 0 })
      .ToList();

    FillerCell host = Assert.Single(hosts);
    Assert.Equal(Origin.AddCopy(0, 0, -1), host.Pos);
    Assert.Equal(
      new HashSet<string> { "north" },
      host.Behaviors!.Select(b => b.ConnectorFace!.Code).ToHashSet()
    );
  }

  // Fails when (0,0,-2) is claimed again, or (0,1,-1) or (0,1,0) carries a collision box or a port, or is left out of the
  // footprint, or the port leaves the north face of (0,0,-1).
  [Fact]
  public void The_lip_cell_is_released_and_the_emptied_cells_stay_claimed() {
    JArray offsets = FillerOffsetsJson();

    Assert.DoesNotContain(
      offsets,
      o => (int)o["x"]! == 0 && (int)o["y"]! == 0 && (int)o["z"]! == -2
    );
    foreach (int z in new[] { -1, 0 }) {
      JToken cell = CellJson(0, 1, z);
      Assert.Null(cell["behaviors"]);
      Assert.Empty((JArray)cell["collisionBoxes"]!);
    }
    JToken port = CellJson(0, 0, -1);
    Assert.Equal("north", (string)port["behaviors"]!.Single()["face"]!);
  }

  private sealed class PortMember : BEBehaviorNetworkMember {
    public PortMember(BlockEntity be, BlockPos principal, FillerBehavior spec)
      : base(be) {
      NetworkType = "mpshaft";
      ConfigureFromFiller(principal, spec.ConnectorFace, spec.Properties);
    }
  }

  private sealed class LineMember : BEBehaviorNetworkMember {
    public LineMember(BlockEntity be)
      : base(be) {
      NetworkType = "mpshaft";
      DeclareConnectors("ns");
    }
  }

  private sealed class Cell : BlockEntity;

  // Fails when the cell the port faces is a filler of the press itself, so that no shaft block can stand there (mutant:
  // (0,0,-2) declared again): the shaft north of the port cell must be outside the footprint and join the port's run.
  [Fact]
  public void A_shaft_north_of_the_port_joins_the_press() {
    using var world = new TestWorld();
    world.RegisterNetwork("mpshaft", n => new MpShaftNetwork(n));
    BlockDrillingPress block = Press();
    List<FillerCell> cells = StructureFillers
      .FootprintCells(block, Origin, 0)
      .ToList();
    FillerCell port = Assert.Single(cells, c => c.Behaviors is { Length: > 0 });
    var host = new BlockEntityStructureFiller { Principal = Origin };
    host.Behaviors.Add(new PortMember(host, Origin, port.Behaviors![0]));
    world.Place(
      port.Pos,
      TestBlocks.Configure(new Block(), "test:drillport", 9701),
      host
    );
    world.Initialize(host);
    BlockPos north = port.Pos.AddCopy(port.Behaviors![0].ConnectorFace!);
    var shaft = new Cell();
    shaft.Behaviors.Add(new LineMember(shaft));
    world.Place(
      north,
      TestBlocks.Configure(new Block(), "test:drillshaft", 9702),
      shaft
    );
    world.Initialize(shaft);

    Assert.DoesNotContain(cells, c => c.Pos.Equals(north));
    Assert.NotNull(world.NetworkAt(port.Pos));
    Assert.Same(world.NetworkAt(port.Pos), world.NetworkAt(north));
  }

  // Fails when a body box is drawn on the spindle: the bit control's box is then not the only selection box over the
  // spindle column.
  [Fact]
  public void No_box_on_the_spindle_but_the_bit() {
    JToken cell = CellJson(0, 1, 1);
    JToken bit = ((JArray)cell["controls"]!).Single(c =>
      (string)c["id"]! == "bit"
    )["box"]!;
    float[] column =
    [
      (float)bit["x1"]!,
      (float)bit["z1"]!,
      (float)bit["x2"]!,
      (float)bit["z2"]!,
      (float)bit["y1"]!,
      (float)bit["y2"]!,
    ];

    List<JToken> over = ((JArray)cell["selectionBoxes"]!)
      .Where(b =>
        (float)b["x1"]! < column[2]
        && (float)b["x2"]! > column[0]
        && (float)b["z1"]! < column[3]
        && (float)b["z2"]! > column[1]
        && (float)b["y1"]! < column[5]
        && (float)b["y2"]! > column[4]
      )
      .ToList();

    Assert.Equal(0.125f, column[2] - column[0]);
    Assert.Equal(
      [bit.ToString(Newtonsoft.Json.Formatting.None)],
      over.Select(b => b.ToString(Newtonsoft.Json.Formatting.None))
    );
  }

  // Fails when a reserved cell is skipped by the room check: a block in that cell alone no longer refuses the place.
  [Fact]
  public void Occupied_cell_refuses() {
    BlockDrillingPress block = Press();
    var world = new TestWorld();
    world.Register(world.Filler);
    Assert.True(block.HasRoomAt(world.World, Origin));

    foreach (
      FillerCell cell in StructureFillers.FootprintCells(block, Origin, 0)
    ) {
      var occupied = new TestWorld();
      occupied.Register(occupied.Filler);
      occupied.Place(
        cell.Pos,
        TestBlocks.Configure(new Block(), "test:stone", 9100)
      );

      Assert.False(
        block.HasRoomAt(occupied.World, Origin),
        $"cell {cell.Pos} accepts a placement over a block"
      );
    }
  }

  // Fails when a reserved cell holds no drawn volume at rest, as the empty (0,3,-1) did.
  [Fact]
  public void Every_reserved_cell_holds_drawn_volume() {
    List<string> empty = DrawnFootprint.Underfilled(
      ShapeFile(),
      FillerOffsetsJson()
    );

    Assert.True(
      empty.Count == 0,
      $"Reserved cells with under {DrawnFootprint.MinDrawnVolume} cubic voxels drawn: {string.Join("; ", empty)}"
    );
  }

  // Fails when the runtime copy drops drilldown or feed-d6 from its held clips: the shape then repeats them and
  // the quill returns to the top at the end of its stroke.
  [Theory]
  [InlineData("drilldown")]
  [InlineData("feed-d6")]
  public void Stroke_clips_hold_their_last_frame(string code) {
    JToken clip = JObject.Parse(File.ReadAllText(ShapeFile()))[
      "animations"
    ]!.Single(a => (string)a["code"]! == code);

    Assert.Equal("Hold", (string)clip["onAnimationEnd"]!);
  }
}

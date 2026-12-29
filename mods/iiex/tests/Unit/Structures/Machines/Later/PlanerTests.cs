using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// The planer's footprint: placement only, no process yet.
/// </summary>
public class PlanerTests {
  /// <summary>Voxels a port face may sit off the drawn shaft's axis or end.</summary>
  private const float ShaftTolerance = 0.5f;

  private static JArray FillerOffsetsJson() {
    ExBlockDef def = BlockPlaner.Definitions("iiex").Single();
    return (JArray)def.ToJson()["attributes"]!["fillerOffsets"]!;
  }

  private static string ShapeFile() =>
    MegablockFrames.ShapeFile(
      (string)
        BlockPlaner.Definitions("iiex").Single().ToJson()["shape"]!["base"]!
    );

  [Fact]
  public void The_footprint_reserves_seventeen_fillers() {
    Assert.Equal(17, FillerOffsetsJson().Count);
  }

  [Fact]
  public void The_footprint_is_the_bed_column_and_drive_row() {
    var cells = FillerOffsetsJson()
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .ToHashSet();

    var expected = new HashSet<(int, int, int)>
    {
      (-2, 0, 0),
      (-1, 0, -1),
      (-1, 0, 0),
      (-1, 0, 1),
      (-1, 1, -1),
      (-1, 1, 0),
      (-1, 1, 1),
      (-1, 2, -1),
      (-1, 2, 0),
      (-1, 2, 1),
      (0, 0, 1),
      (0, 1, -1),
      (0, 1, 0),
      (0, 1, 1),
      (1, 0, 0),
      (1, 0, 1),
      (2, 0, 0),
    };

    Assert.Equal(expected, cells);
  }

  [Fact]
  public void The_hold_slabs_are_the_west_halves_of_the_tool_column() {
    foreach (int z in new[] { -1, 0, 1 }) {
      JToken cell = FillerOffsetsJson()
        .Single(o =>
          (int)o["x"]! == 0 && (int)o["y"]! == 1 && (int)o["z"]! == z
        );
      JToken box = cell["collisionBox"]!;
      Assert.Equal(0f, (float)box["x1"]!);
      Assert.Equal(0.5f, (float)box["x2"]!);
    }
  }

  [Fact]
  public void The_drive_cell_carries_a_north_and_south_mp_port() {
    JToken driveCell = FillerOffsetsJson()
      .Single(o =>
        (int)o["x"]! == -1 && (int)o["y"]! == 0 && (int)o["z"]! == 1
      );

    var faces = driveCell["behaviors"]!
      .Select(b => (string)b["face"]!)
      .ToHashSet();
    Assert.Equal(new HashSet<string> { "north", "south" }, faces);
  }

  /// <summary>
  /// Every reserved cell, or slab half, holds drawn volume at rest. Fails with east hold slabs
  /// ((0,1,-1) and (0,1,1) hold none).
  /// </summary>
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

  /// <summary>
  /// Each drive port sits on the drawn shaft, and the one opening outside the footprint at its end.
  /// Fails with the drive row mirrored north, east/west ports, (-1,0,0) unreserved (the shaft runs
  /// on to z6) and a filler south of the drive cell.
  /// </summary>
  [Fact]
  public void The_drive_ports_meet_the_drawn_drive_shaft() {
    (float[] min, float[] max) = DrawnFootprint.SubtreeBox(
      ShapeFile(),
      "ShaftMain"
    );
    JArray fillers = FillerOffsetsJson();
    var reserved = fillers
      .Select(o => ((int)o["x"]!, (int)o["y"]!, (int)o["z"]!))
      .Append((0, 0, 0))
      .ToHashSet();
    JToken driveCell = fillers.Single(o => o["behaviors"] != null);
    int[] cell =
    [
      (int)driveCell["x"]!,
      (int)driveCell["y"]!,
      (int)driveCell["z"]!,
    ];

    int outer = 0;
    foreach (JToken port in driveCell["behaviors"]!) {
      BlockFacing face = BlockFacing.FromCode((string)port["face"]!);
      int[] normal = [face.Normali.X, face.Normali.Y, face.Normali.Z];
      int axis = System.Array.FindIndex(normal, n => n != 0);
      float plane = (cell[axis] + (normal[axis] > 0 ? 1 : 0)) * 16f;

      for (int i = 0; i < 3; i++) {
        if (i == axis)
          continue;
        float centre = (min[i] + max[i]) / 2f;
        Assert.True(
          System.Math.Abs(centre - (cell[i] * 16f + 8f)) <= ShaftTolerance,
          $"The {face.Code} port's face centre is off the shaft's axis ({centre:0.##} on axis {i})"
        );
      }
      Assert.True(
        min[axis] - ShaftTolerance <= plane
          && plane <= max[axis] + ShaftTolerance,
        $"The shaft, drawn over [{min[axis]:0.##}, {max[axis]:0.##}], never reaches the {face.Code} port at {plane}"
      );

      var beyond = (
        cell[0] + normal[0],
        cell[1] + normal[1],
        cell[2] + normal[2]
      );
      if (reserved.Contains(beyond))
        continue;
      outer++;
      float end = normal[axis] > 0 ? max[axis] : min[axis];
      Assert.True(
        System.Math.Abs(end - plane) <= ShaftTolerance,
        $"The shaft ends at {end:0.##}, not at the outer {face.Code} port's face {plane}"
      );
    }
    Assert.Equal(1, outer);
  }
}

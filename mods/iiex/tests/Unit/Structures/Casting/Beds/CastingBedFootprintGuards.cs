using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Ties each slot of the sand casting bed to the cell that holds its metal, at every orientation.
/// </summary>
public class CastingBedFootprintGuards {
  // Fails when a row's home cell is not the one its sow channel is drawn in (rows 3 to 5 one cell on, at z 3, 4, 5).
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void Every_sow_is_drawn_in_its_home_cell(string side) {
    (BlockSandCastingBed block, string file, int spin) = Setup(side);

    foreach (BedSlot slot in SandBedLayout.RowSlots) {
      Vec3i cell = Home(block, slot);
      string element = $"SowChannel{slot.Row}Full";
      (float x, float z) = DrawnCentre(file, element);
      (double rx, double rz) = ExOrientation.RotateXZ(x, z, spin);

      Assert.True(
        Math.Abs(rx - cell.X) < 0.5 && Math.Abs(rz - cell.Z) < 0.5,
        $"A '{side}' bed draws {slot}'s sow with '{element}', "
          + $"centred ({rx:0.##}, {rz:0.##}) blocks from the principal, but "
          + $"holds its metal in cell ({cell.X}, {cell.Z}). The shape spins "
          + $"by {spin}deg and the footprint by {block.StructureAngle}deg."
      );
    }
  }

  // Fails when the main channel's home cell is a cell its channel does not run through.
  [Theory]
  [InlineData("north")]
  [InlineData("east")]
  [InlineData("south")]
  [InlineData("west")]
  public void The_main_channel_runs_through_its_home_cell(string side) {
    (BlockSandCastingBed block, string file, int spin) = Setup(side);
    Vec3i cell = Home(block, new BedSlot(BedSlot.MainRow));

    (float[] min, float[] max) = ShapeExtents.Bounds(file, "MainChannelFull");
    (float gx, float gz) = GroupOffset(file, "MainChannelFull");
    (double ax, double az) = ExOrientation.RotateXZ(
      (min[0] + gx - 8f) / 16f,
      (min[2] + gz - 8f) / 16f,
      spin
    );
    (double bx, double bz) = ExOrientation.RotateXZ(
      (max[0] + gx - 8f) / 16f,
      (max[2] + gz - 8f) / 16f,
      spin
    );

    Assert.True(
      cell.X >= Math.Min(ax, bx)
        && cell.X <= Math.Max(ax, bx)
        && cell.Z >= Math.Min(az, bz)
        && cell.Z <= Math.Max(az, bz),
      $"A '{side}' bed holds the main channel's metal in cell ({cell.X}, {cell.Z}), "
        + $"outside the channel drawn from ({ax:0.##}, {az:0.##}) to ({bx:0.##}, {bz:0.##})."
    );
  }

  private static (BlockSandCastingBed Block, string File, int Spin) Setup(
    string side
  ) {
    JObject json = BlockSandCastingBed.Definitions("iiex").Single().ToJson();
    JToken shape = json["shape"]!;
    return (
      Bed(json, side),
      MegablockFrames.ShapeFile((string)shape["base"]!),
      (int)shape["rotateYByType"]![$"*-{side[0]}"]!
    );
  }

  private static Vec3i Home(BlockSandCastingBed block, BedSlot slot) {
    (int dx, int dz) = SandBedLayout.HomeOf(slot);
    return ExOrientation.RotateOffset(dx, 0, dz, block.StructureAngle);
  }

  private static BlockSandCastingBed Bed(JObject json, string side) {
    var block = TestBlocks.Configure(
      new BlockSandCastingBed(),
      $"iiex:casting-sandbed-cream-{side[0]}",
      220,
      ("brick", "cream"),
      ("side", side)
    );
    block.Attributes = new JsonObject((JObject)json["attributes"]!);
    return block;
  }

  /// <summary>
  /// Where <paramref name="element"/> is drawn, in blocks from the principal cell's centre, before the
  /// block's own spin; adds back the offset of every group it hangs under.
  /// </summary>
  private static (float X, float Z) DrawnCentre(
    string shapeFile,
    string element
  ) {
    (float[] min, float[] max) = ShapeExtents.Bounds(shapeFile, element);
    (float gx, float gz) = GroupOffset(shapeFile, element);
    return (
      ((min[0] + max[0]) / 2f + gx - 8f) / 16f,
      ((min[2] + max[2]) / 2f + gz - 8f) / 16f
    );
  }

  /// <summary>
  /// The summed <c>from</c> of every group <paramref name="element"/> hangs under, in voxels. No
  /// group in the chain may carry a rotation.
  /// </summary>
  private static (float X, float Z) GroupOffset(
    string shapeFile,
    string element
  ) {
    var groups = new List<JToken>();
    Assert.True(
      Chain(
        JObject.Parse(File.ReadAllText(shapeFile))["elements"],
        element,
        groups
      ),
      $"{shapeFile} has no element '{element}'"
    );

    float x = 0f;
    float z = 0f;
    foreach (JToken group in groups) {
      foreach (string axis in new[] { "rotationX", "rotationY", "rotationZ" })
        Assert.True(
          (float?)group[axis] is null or 0f,
          $"group '{(string?)group["name"]}' above '{element}' is turned on "
            + $"{axis}, so its children cannot be placed by offset alone"
        );
      x += (float?)group["from"]?[0] ?? 0f;
      z += (float?)group["from"]?[2] ?? 0f;
    }
    return (x, z);
  }

  /// <summary>
  /// Fills <paramref name="groups"/> with the ancestors of <paramref name="element"/>, outermost first,
  /// and reports whether it was found at all.
  /// </summary>
  private static bool Chain(
    JToken? elements,
    string element,
    List<JToken> groups
  ) {
    foreach (JToken el in elements ?? new JArray()) {
      if ((string?)el["name"] == element)
        return true;
      groups.Add(el);
      if (Chain(el["children"], element, groups))
        return true;
      groups.RemoveAt(groups.Count - 1);
    }
    return false;
  }
}

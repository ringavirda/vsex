using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Castings;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The patterns of the long flask drag's six castings, each pressed and poured at the floor flask.</summary>
public class LongFlaskDragPatternTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  /// <summary>The drag's parts with the units of one casting and the pieces one pour yields at the floor flask.</summary>
  public static TheoryData<string, int, int> Parts() =>
    new()
    {
      { "side", DragCastItemDefinitions.SideUnits, 1 },
      { "cornerl", DragCastItemDefinitions.CornerUnits, 1 },
      { "cornerr", DragCastItemDefinitions.CornerUnits, 1 },
      { "endnorth", DragCastItemDefinitions.EndNorthUnits, 1 },
      { "endsouth", DragCastItemDefinitions.EndSouthUnits, 1 },
      { "bar", DragCastItemDefinitions.BarUnits, 4 },
    };

  private static MoldSpec SpecAt(string type, string size) {
    Assert.True(
      CastingJobSeeds.TryFor(type, size, out MoldSpec? spec, out string? error),
      $"{type} at {size}: {error}"
    );
    return spec!;
  }

  [Fact]
  // Fails when a drag pattern is dropped, gains the long flask as a station, is left off the floor flask, or gains or loses its pit copy.
  public void The_drag_set_is_six_patterns_all_cast_at_the_floor_flask_and_four_of_them_at_the_pit() {
    string[] types =
    [
      .. Parts().Select(r => $"castlongflaskdrag{(string)r[0]}"),
    ];

    Assert.Equal(
      types,
      PatternItemDefinitions.PatternTypes.Where(t =>
        t.StartsWith("castlongflaskdrag")
      )
    );
    Assert.Equal(
      types,
      CastingJobSpecs
        .PatternTypesAt("floorflask")
        .Where(t => t.StartsWith("castlongflaskdrag"))
    );
    Assert.Equal(
      [
        "castlongflaskdragside",
        "castlongflaskdragendnorth",
        "castlongflaskdragendsouth",
        "castlongflaskdragbar",
      ],
      CastingJobSpecs
        .PatternTypesAt("pitflask")
        .Where(t => t.StartsWith("castlongflaskdrag"))
    );
    Assert.DoesNotContain(
      CastingJobSpecs.PatternTypesAt("longflask"),
      t => t.StartsWith("castlongflaskdrag")
    );
  }

  [Theory]
  [InlineData("endnorth", 367)]
  [InlineData("endsouth", 367)]
  // Fails when an end's units leave its drawn volume at 2.5 u a voxel cubed (the north end at the 482 u its page once gave).
  public void Each_end_holds_the_units_its_shape_draws(string part, int units) {
    int declared = part switch {
      "endnorth" => DragCastItemDefinitions.EndNorthUnits,
      _ => DragCastItemDefinitions.EndSouthUnits,
    };
    var shape = Newtonsoft.Json.Linq.JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "castiron",
          "item",
          $"cast-longflask-drag{part}.json"
        )
      )
    );
    double voxels = Volume(shape["elements"]!);

    Assert.Equal(units, declared);
    Assert.Equal(declared, (int)System.Math.Round(voxels * 2.5));
  }

  private static double Volume(Newtonsoft.Json.Linq.JToken elements) =>
    elements.Sum(e =>
      System.Math.Abs((double)e["to"]![0]! - (double)e["from"]![0]!)
        * System.Math.Abs((double)e["to"]![1]! - (double)e["from"]![1]!)
        * System.Math.Abs((double)e["to"]![2]! - (double)e["from"]![2]!)
      + (e["children"] is { } kids ? Volume(kids) : 0)
    );

  [Theory]
  [MemberData(nameof(Parts))]
  // Fails when a drag pattern casts another item than its part's (an item code swapped for a neighbour's), another mass, or names a filling the mod does not ship.
  public void A_drag_pattern_casts_its_piece_at_the_floor_flask(
    string part,
    int units,
    int pieces
  ) {
    MoldSpec spec = SpecAt($"castlongflaskdrag{part}", "floorflask");

    Assert.Equal(
      $"iiex:cast-longflask-drag{part}",
      spec.Output.Code.ToString()
    );
    Assert.Equal(pieces, spec.Pieces);
    Assert.Equal(units * pieces, spec.Capacity);
    Assert.Equal(
      $"iiex:casting/floorflask-filling-castlongflaskdrag{part}",
      spec.Shape
    );
    Assert.True(
      File.Exists(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "casting",
          $"floorflask-filling-castlongflaskdrag{part}.json"
        )
      )
    );
  }
}

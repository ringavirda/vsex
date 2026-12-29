using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the cast pipe parts' pour at the pit flask: pieces, the head's share and the cavity boxes read off the filling drawings.</summary>
public class PitPipePourTests {
  private static readonly System.Reflection.Assembly Iiex =
    typeof(PatternItemDefinitions).Assembly;

  private static string Shapes =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes");

  private static MoldSpec SpecOf(string shape) {
    Assert.True(
      CastingJobSeeds.TryFor(
        $"castpipe{shape}",
        "pitflask",
        out MoldSpec? spec,
        out string? error
      ),
      $"castpipe{shape}: {error}"
    );
    return spec!;
  }

  private static JObject Filling(string shape) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          Shapes,
          "casting",
          $"pitflask-filling-castpipe{shape}.json"
        )
      )
    );

  private static IEnumerable<JToken> Leaves(JToken group) =>
    group["children"] is JArray { Count: > 0 } kids
      ? kids.SelectMany(Leaves)
      : [group];

  /// <summary>The bounds of the level sand over piece <paramref name="k"/> of a filling, in flask voxels.</summary>
  private static Cuboidf LevelOf(JObject filling, int k) {
    JToken level = filling["elements"]!.Single(e =>
      (string?)e["name"] == $"Piece{k}"
    )["children"]!.Single(c => (string?)c["name"] == "Level");
    JToken[] leaves = [.. Leaves(level)];
    float Low(int axis) => leaves.Min(l => (float)l["from"]![axis]!);
    float High(int axis) => leaves.Max(l => (float)l["to"]![axis]!);
    return new Cuboidf(Low(0), Low(1), Low(2), High(0), High(1), High(2));
  }

  // Fails when a pipe pattern's pieces, units or output drift from the drawing: straight at 3 pieces leaves its fourth drawn piece unpoured.
  [Theory]
  [InlineData("straight", 4, 750)]
  [InlineData("bend", 2, 650)]
  [InlineData("tjunction", 2, 1250)]
  [InlineData("xjunction", 2, 1450)]
  [InlineData("junction", 1, 1800)]
  [InlineData("corner", 1, 1250)]
  public void Each_pipe_pattern_pours_its_drawn_pieces(
    string shape,
    int pieces,
    int units
  ) {
    MoldSpec spec = SpecOf(shape);

    Assert.Equal(pieces, spec.Pieces);
    Assert.Equal(pieces, spec.Cavity.Length);
    Assert.Equal(pieces * units, spec.Capacity);
    Assert.Equal($"iiex:castpipe-{shape}", spec.Output.Code.ToString());
    Assert.Equal($"iiex:casting/pitflask-filling-castpipe{shape}", spec.Shape);
    Assert.Equal(
      pieces,
      Filling(shape)["elements"]!.Count(e =>
        ((string?)e["name"])!.StartsWith("Piece")
      )
    );
    Assert.True(
      File.Exists(Path.Combine(Shapes, "item", $"pattern-castpipe{shape}.json"))
    );
  }

  // Fails when a pipe pour loses its head share: with share 0 nothing is scrap at shake-out and no head stands.
  [Theory]
  [InlineData("straight", 800)]
  [InlineData("bend", 100)]
  [InlineData("tjunction", 200)]
  [InlineData("xjunction", 240)]
  [InlineData("junction", 191)]
  [InlineData("corner", 191)]
  public void A_pipe_pour_holds_its_head_share(string shape, int share) {
    MoldSpec spec = SpecOf(shape);

    Assert.Equal(share, spec.Share);
    Assert.True(
      SandStationLogic.HeadStands(spec, spec.Pieces, spec.Capacity + 1)
    );
    Assert.False(SandStationLogic.HeadStands(spec, spec.Pieces, spec.Capacity));
  }

  // Fails when the cavity boxes leave pressing order: each box must lie inside the plan its Piece<k> level sand covers.
  [Theory]
  [InlineData("straight")]
  [InlineData("bend")]
  [InlineData("tjunction")]
  [InlineData("xjunction")]
  [InlineData("junction")]
  [InlineData("corner")]
  public void Pit_pipe_pieces_fill_in_pressing_order(string shape) {
    MoldSpec spec = SpecOf(shape);
    JObject filling = Filling(shape);

    for (int k = 1; k <= spec.Pieces; k++) {
      Cuboidf box = spec.Cavity[k - 1];
      Cuboidf level = LevelOf(filling, k);
      Assert.True(
        box.X1 >= level.X1
          && box.X2 <= level.X2
          && box.Z1 >= level.Z1
          && box.Z2 <= level.Z2
          && box.Y1 >= level.Y1
          && box.Y2 <= level.Y2,
        $"{shape} piece {k}: {box} outside the drawn {level}"
      );
    }
  }

  // Fails when the head's share stays in the mould: the shake-out then returns none of it as scrap.
  [Theory]
  [InlineData("straight")]
  [InlineData("bend")]
  [InlineData("tjunction")]
  [InlineData("xjunction")]
  [InlineData("junction")]
  [InlineData("corner")]
  public void Shake_out_yields_the_parts_and_returns_the_share(string shape) {
    MoldSpec spec = SpecOf(shape);
    IReadOnlyList<int[]> batches = SandStationLogic.FillBatches(
      spec.Fill,
      spec.Pieces,
      spec.Pieces
    );

    SandStationYield result = SandStationLogic.YieldOf(
      false,
      spec.Capacity + spec.Share,
      spec.UnitsPerPiece,
      batches
    );

    Assert.Equal(new SandStationYield(spec.Pieces, spec.Share), result);
    Assert.True(spec.Share > 0);
  }
}

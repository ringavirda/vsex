using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The frame half casting, its pattern and fillings as the game loads them.</summary>
public class FrameHalfCastingTests : LoadedTest {
  // Fails when the pattern is not a closed long flask pour of two halves, its metal or head share differs from the
  // cast item's, a filling or its right twin is not shipped, or the right twin does not hold two pieces of metal.
  [Fact]
  public void The_frame_half_pattern_pours_two_closed_in_the_long_flask() {
    TestWorld world = World;
    Item pattern = world.Api.World.GetItem(
      new AssetLocation("bbm:pattern-cast-blower-framehalf")
    );
    Item casting = world.Api.World.GetItem(
      new AssetLocation("bbm:cast-blower-framehalf")
    );

    MoldSpec spec = CastingDump.Spec(
      world,
      pattern.Code.ToString(),
      "longflask"
    );

    Assert.Equal(casting.Code, spec.Output.Code);
    Assert.Equal(MouldKind.Closed, spec.Mould);
    Assert.Equal(2, spec.Pieces);
    Assert.Equal(2, spec.PieceBoxes!.Length);
    Assert.Equal(60, spec.Share);
    Assert.Equal(
      casting.Attributes["materialUnits"].AsInt(),
      spec.UnitsPerPiece
    );
    foreach (string tail in new[] { "", "-right" })
      Assert.NotNull(
        world.Api.Assets.TryGet(
          new AssetLocation(
            $"bbm:shapes/casting/longflask-cope-filling-cast-blower-framehalf{tail}.json"
          )
        )
      );
    FillingShape? right = FillingShapes.For(
      FillingShapes.RightOf(
        "bbm:casting/longflask-filling-cast-blower-framehalf"
      ),
      out _
    );
    Assert.Equal(2, right?.Pieces.Count);
    Assert.Empty(world.Log.Errors.Where(e => e.Contains("bbm")));
  }

  // Fails when the casting's units leave the metal its item shape draws by more than 3 percent at 2.5 units a voxel.
  [Fact]
  public void The_frame_half_units_follow_the_drawn_volume() {
    TestWorld world = World;
    int units = world
      .Api.World.GetItem(new AssetLocation("bbm:cast-blower-framehalf"))
      .Attributes["materialUnits"]
      .AsInt();
    double drawn =
      DrawnFootprint.UnionVolume(
        Path.Combine(
          RepoPaths.Assets("bbm"),
          "shapes",
          "item",
          "cast-blower-framehalf.json"
        ),
        0.05f
      ) * 2.5;

    Assert.InRange(units, drawn * 0.97, drawn * 1.03);
  }

  // Fails when a side's filling lacks its tap, its sprue or the gate into the second half, or a cut breaks between the
  // tap and either half.
  [Theory]
  [InlineData("")]
  [InlineData("-right")]
  public void The_frame_half_mould_is_fed_from_the_tap_to_both_halves(
    string side
  ) {
    FillingShape? filling = FillingShapes.For(
      "bbm:casting/longflask-filling-cast-blower-framehalf" + side,
      out string? error
    );
    Assert.True(filling != null, error);
    IReadOnlyList<MoldFeed> Feeds = filling!.Feeds;
    Assert.Single(Feeds, f => f.Kind == MoldFeedKind.Sprue);
    Assert.Single(Feeds, f => f.Kind == MoldFeedKind.Gate && f.Into == 2);

    var wet = new List<Cuboidf>(
      Feeds.Single(f => f.Kind == MoldFeedKind.Tap).Boxes
    );
    var dry = Feeds
      .Where(f => f.Kind != MoldFeedKind.Tap)
      .SelectMany(f => f.Boxes)
      .Concat(filling.Pieces.SelectMany(p => p))
      .ToList();
    for (int i = 0; i < wet.Count; i++) {
      List<Cuboidf> met = [.. dry.Where(b => Touch(wet[i], b))];
      wet.AddRange(met);
      dry.RemoveAll(met.Contains);
    }

    Assert.All(
      filling.Pieces,
      piece => Assert.Contains(piece, b => wet.Contains(b))
    );
  }

  internal static bool Touch(Cuboidf a, Cuboidf b) =>
    a.X1 <= b.X2
    && b.X1 <= a.X2
    && a.Y1 <= b.Y2
    && b.Y1 <= a.Y2
    && a.Z1 <= b.Z2
    && b.Z1 <= a.Z2;
}

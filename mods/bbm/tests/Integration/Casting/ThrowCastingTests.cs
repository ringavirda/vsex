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

/// <summary>The crank throw casting, its pattern and fillings as the game loads them.</summary>
public class ThrowCastingTests : LoadedTest {
  // Fails when the pattern is not a closed long flask pour of three throws, its metal differs from the cast item's,
  // or a cope or right twin filling is not shipped.
  [Fact]
  public void The_throw_pattern_pours_three_closed_in_the_long_flask() {
    TestWorld world = World;
    Item pattern = world.Api.World.GetItem(
      new AssetLocation("bbm:pattern-cast-blower-throw")
    );
    Item casting = world.Api.World.GetItem(
      new AssetLocation("bbm:cast-blower-throw")
    );

    MoldSpec spec = CastingDump.Spec(
      world,
      pattern.Code.ToString(),
      "longflask"
    );

    Assert.Equal(casting.Code, spec.Output.Code);
    Assert.Equal(MouldKind.Closed, spec.Mould);
    Assert.Equal(3, spec.Pieces);
    Assert.Equal(
      casting.Attributes["materialUnits"].AsInt(),
      spec.UnitsPerPiece
    );
    foreach (string tail in new[] { "", "-right" })
      Assert.NotNull(
        world.Api.Assets.TryGet(
          new AssetLocation(
            $"bbm:shapes/casting/longflask-cope-filling-cast-blower-throw{tail}.json"
          )
        )
      );
    Assert.Empty(world.Log.Errors.Where(e => e.Contains("bbm")));
  }

  // Fails when the casting's units leave the metal its item shape draws by more than 3 percent at 2.5 units a voxel.
  [Fact]
  public void The_throw_units_follow_the_drawn_volume() {
    TestWorld world = World;
    int units = world
      .Api.World.GetItem(new AssetLocation("bbm:cast-blower-throw"))
      .Attributes["materialUnits"]
      .AsInt();
    double drawn =
      DrawnFootprint.UnionVolume(Shape("cast-blower-throw"), 0.05f) * 2.5;

    Assert.InRange(units, drawn * 0.97, drawn * 1.03);
  }

  // Fails when the casting stops short of the laps' outer ends, 2 voxels past each end of the drawn throw's 20.
  [Fact]
  public void The_throw_has_a_full_end_at_both_laps() {
    var box = DrawnFootprint.ElementsBox(
      Shape("cast-blower-throw"),
      "Neck0ECore",
      "Neck0ECore_3"
    );

    Assert.Equal(24f, box.Max[0] - box.Min[0], 1);
  }

  // Fails when a side's filling lacks its tap, or a cut breaks between the tap and any throw.
  [Theory]
  [InlineData("")]
  [InlineData("-right")]
  public void The_throw_mould_is_fed_from_the_tap_to_every_piece(string side) {
    FillingShape? filling = FillingShapes.For(
      "bbm:casting/longflask-filling-cast-blower-throw" + side,
      out string? error
    );
    Assert.True(filling != null, error);
    IReadOnlyList<MoldFeed> Feeds = filling!.Feeds;
    Assert.Equal(3, filling.Pieces.Count);

    var wet = new List<Cuboidf>(
      Feeds.Single(f => f.Kind == MoldFeedKind.Tap).Boxes
    );
    var dry = Feeds
      .Where(f => f.Kind != MoldFeedKind.Tap)
      .SelectMany(f => f.Boxes)
      .Concat(filling.Pieces.SelectMany(p => p))
      .ToList();
    for (int i = 0; i < wet.Count; i++) {
      List<Cuboidf> met =
      [
        .. dry.Where(b => FrameHalfCastingTests.Touch(wet[i], b)),
      ];
      wet.AddRange(met);
      dry.RemoveAll(met.Contains);
    }

    Assert.All(
      filling.Pieces,
      piece => Assert.Contains(piece, b => wet.Contains(b))
    );
  }

  private static string Shape(string item) =>
    Path.Combine(RepoPaths.Assets("bbm"), "shapes", "item", item + ".json");
}

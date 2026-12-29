using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Tests;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>The castings poured open, their patterns and fillings as the game loads them.</summary>
public class OpenCastingTests : LoadedTest {
  // Fails when the pattern is not an open pour of the pieces named in that flask, its metal differs from the cast
  // item's, or either filling does not hold that many pieces.
  [Theory]
  [InlineData("cast-blower-soleplate", "longflask", 2)]
  [InlineData("cast-blower-crosssole", "longflask", 4)]
  [InlineData("cast-blower-guide", "longflask", 3)]
  [InlineData("cast-blower-rod", "longflask", 3)]
  [InlineData("cast-blower-crankwheel", "floorflask", 1)]
  [InlineData("cast-blower-crosshead", "floorflask", 3)]
  [InlineData("cast-blower-piston", "floorflask", 1)]
  [InlineData("cast-blower-deck", "floorflask", 1)]
  [InlineData("cast-blower-cover", "floorflask", 1)]
  [InlineData("cast-blower-toprail", "floorflask", 3)]
  [InlineData("cast-blower-barrel", "pitflask", 1)]
  public void The_pattern_pours_open_in_its_flask(
    string code,
    string flask,
    int pieces
  ) {
    TestWorld world = World;
    Item pattern = world.Api.World.GetItem(
      new AssetLocation("bbm:pattern-" + code)
    );
    Item casting = world.Api.World.GetItem(new AssetLocation("bbm:" + code));

    MoldSpec spec = CastingDump.Spec(world, pattern.Code.ToString(), flask);

    Assert.Equal(casting.Code, spec.Output.Code);
    Assert.Equal(MouldKind.Open, spec.Mould);
    Assert.Equal(pieces, spec.Pieces);
    Assert.Equal(
      casting.Attributes["materialUnits"].AsInt(),
      spec.UnitsPerPiece
    );
    string filling = $"bbm:casting/{flask}-filling-{code}";
    Assert.All(
      new[] { filling, FillingShapes.RightOf(filling) },
      side => Assert.Equal(pieces, FillingShapes.For(side, out _)?.Pieces.Count)
    );
    Assert.Empty(world.Log.Errors.Where(e => e.Contains("bbm")));
  }

  // Fails when the barrel pattern loses its core, its head stands where the core does in either filling, or its share
  // leaves the head's metal by more than a unit.
  [Theory]
  [InlineData("")]
  [InlineData("-right")]
  public void The_barrel_head_stands_round_its_core(string side) {
    TestWorld world = World;
    Item pattern = world.Api.World.GetItem(
      new AssetLocation("bbm:pattern-cast-blower-barrel")
    );
    MoldSpec spec = CastingDump.Spec(
      world,
      pattern.Code.ToString(),
      "pitflask"
    );
    string name = "pitflask-filling-cast-blower-barrel" + side;
    Cuboidf[] head =
    [
      .. FillingShapes
        .For("bbm:casting/" + name, out _)!
        .Feeds.Where(f => f.Kind == MoldFeedKind.Riser)
        .SelectMany(f => f.Boxes),
    ];
    List<Cuboidf> core = CoreBoxes(name);

    Assert.Equal("bbm:drysandcore-cast-blower-barrel", spec.Core);
    Assert.DoesNotContain(head, h => core.Any(c => Overlap(h, c)));
    double held = head.Sum(b => b.XSize * b.YSize * b.ZSize) * 2.5;
    Assert.InRange(spec.Share, held - 1, held + 1);
  }

  // Fails when the casting's units leave the metal its item shape draws by more than 3 percent at 2.5 units a voxel.
  [Theory]
  [InlineData("cast-blower-soleplate", 0.025f)]
  [InlineData("cast-blower-crosssole", 0.025f)]
  [InlineData("cast-blower-guide", 0.025f)]
  [InlineData("cast-blower-rod", 0.025f)]
  [InlineData("cast-blower-crankwheel", 0.025f)]
  [InlineData("cast-blower-crosshead", 0.025f)]
  [InlineData("cast-blower-piston", 0.025f)]
  [InlineData("cast-blower-deck", 0.025f)]
  [InlineData("cast-blower-cover", 0.025f)]
  [InlineData("cast-blower-toprail", 0.025f)]
  [InlineData("cast-blower-barrel", 0.25f)]
  public void The_units_follow_the_drawn_volume(string code, float step) {
    TestWorld world = World;
    int units = world
      .Api.World.GetItem(new AssetLocation("bbm:" + code))
      .Attributes["materialUnits"]
      .AsInt();
    double drawn =
      DrawnFootprint.UnionVolume(
        Path.Combine(RepoPaths.Assets("bbm"), "shapes", "item", code + ".json"),
        step
      ) * 2.5;

    Assert.InRange(units, drawn * 0.97, drawn * 1.03);
  }

  // Fails when a filling lacks a tap, or a cut breaks between the first tap and any piece.
  [Theory]
  [InlineData("cast-blower-soleplate", "longflask", "", 2)]
  [InlineData("cast-blower-soleplate", "longflask", "-right", 2)]
  [InlineData("cast-blower-crosssole", "longflask", "", 2)]
  [InlineData("cast-blower-crosssole", "longflask", "-right", 2)]
  [InlineData("cast-blower-guide", "longflask", "", 2)]
  [InlineData("cast-blower-guide", "longflask", "-right", 2)]
  [InlineData("cast-blower-rod", "longflask", "", 2)]
  [InlineData("cast-blower-rod", "longflask", "-right", 2)]
  [InlineData("cast-blower-crankwheel", "floorflask", "", 1)]
  [InlineData("cast-blower-crankwheel", "floorflask", "-right", 1)]
  [InlineData("cast-blower-crosshead", "floorflask", "", 1)]
  [InlineData("cast-blower-crosshead", "floorflask", "-right", 1)]
  [InlineData("cast-blower-piston", "floorflask", "", 1)]
  [InlineData("cast-blower-piston", "floorflask", "-right", 1)]
  [InlineData("cast-blower-deck", "floorflask", "", 1)]
  [InlineData("cast-blower-deck", "floorflask", "-right", 1)]
  [InlineData("cast-blower-cover", "floorflask", "", 1)]
  [InlineData("cast-blower-cover", "floorflask", "-right", 1)]
  [InlineData("cast-blower-toprail", "floorflask", "", 1)]
  [InlineData("cast-blower-toprail", "floorflask", "-right", 1)]
  [InlineData("cast-blower-barrel", "pitflask", "", 1)]
  [InlineData("cast-blower-barrel", "pitflask", "-right", 1)]
  public void The_mould_is_fed_from_the_tap_to_every_piece(
    string code,
    string flask,
    string side,
    int taps
  ) {
    FillingShape? filling = FillingShapes.For(
      $"bbm:casting/{flask}-filling-{code}{side}",
      out string? error
    );
    Assert.True(filling != null, error);
    IReadOnlyList<MoldFeed> Feeds = filling!.Feeds;
    Assert.Equal(taps, Feeds.Count(f => f.Kind == MoldFeedKind.Tap));

    var wet = new List<Cuboidf>(
      Feeds.First(f => f.Kind == MoldFeedKind.Tap).Boxes
    );
    var dry = Feeds
      .SelectMany(f => f.Boxes)
      .Concat(filling.Pieces.SelectMany(p => p))
      .Except(wet)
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

  // Fails when the pattern's item shape leaves out an element of the casting, a loose piece included.
  [Theory]
  [InlineData("cast-blower-soleplate")]
  [InlineData("cast-blower-crosssole")]
  [InlineData("cast-blower-guide")]
  [InlineData("cast-blower-rod")]
  [InlineData("cast-blower-crankwheel")]
  [InlineData("cast-blower-crosshead")]
  [InlineData("cast-blower-piston")]
  [InlineData("cast-blower-deck")]
  [InlineData("cast-blower-cover")]
  [InlineData("cast-blower-toprail")]
  [InlineData("cast-blower-barrel")]
  public void The_pattern_in_hand_holds_every_element(string code) {
    Assert.Empty(Names(code).Except(Names("pattern-" + code)));
  }

  // Fails when the cap does not lie on the rod in the cast item's shape.
  [Fact]
  public void The_rod_lies_with_its_cap_on_it() {
    string shape = Path.Combine(
      RepoPaths.Assets("bbm"),
      "shapes",
      "item",
      "cast-blower-rod.json"
    );
    float under = DrawnFootprint.ElementsBox(shape, "Shank0", "Shank1").Max[1];

    Assert.Equal(under, DrawnFootprint.ElementsBox(shape, "Cap").Min[1], 3);
  }

  private static List<Cuboidf> CoreBoxes(string filling) =>
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("bbm"),
            "shapes",
            "casting",
            filling + ".json"
          )
        )
      )["elements"]!
        .Where(e => ((string)e["name"]!).StartsWith("Core"))
        .SelectMany(group => group["children"]!)
        .Select(e => new Cuboidf(
          (float)e["from"]![0]!,
          (float)e["from"]![1]!,
          (float)e["from"]![2]!,
          (float)e["to"]![0]!,
          (float)e["to"]![1]!,
          (float)e["to"]![2]!
        )),
    ];

  private static bool Overlap(Cuboidf a, Cuboidf b) =>
    a.X2 > b.X1
    && b.X2 > a.X1
    && a.Y2 > b.Y1
    && b.Y2 > a.Y1
    && a.Z2 > b.Z1
    && b.Z2 > a.Z1;

  private static List<JObject> Boxes(string shape) =>
    [
      .. JObject
        .Parse(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Assets("bbm"),
              "shapes",
              "item",
              shape + ".json"
            )
          )
        )
        .Descendants()
        .OfType<JObject>()
        .Where(e => e["name"] != null && e["faces"] is JObject { Count: > 0 }),
    ];

  private static IEnumerable<string> Names(string shape) =>
    Boxes(shape).Select(e => (string)e["name"]!);
}

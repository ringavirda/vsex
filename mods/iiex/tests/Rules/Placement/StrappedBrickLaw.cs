using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A cell of an iiex structure that takes a brick bare takes the same brick under every band and
/// hoop.</summary>
public class StrappedBrickLaw {
  private static bool Takes(string legend, string code) =>
    WildcardUtil.Match(new AssetLocation(legend), new AssetLocation(code));

  private static IEnumerable<string> Strapped(string brick) =>
    [
      BandedBrick.Code(BandedBrick.Plain, brick, "n"),
      .. BandedBrick.SidedKinds.SelectMany(k =>
        BandedBrick.Sides.Select(s => BandedBrick.Code(k, brick, s))
      ),
      .. HoopedBrick.Bricks.Contains(brick)
        ? HoopedBrick.Kinds.SelectMany(k =>
          BandedBrick.Sides.Select(s => HoopedBrick.Code(k, brick, s))
        )
        : [],
    ];

  private static IEnumerable<string> StrappedLined(string brick, string side) =>
    HoopedBrick.CommonBricks.Contains(brick)
      ?
      [
        BandedBrick.Code(BandedBrick.LinedFace, brick, side),
        HoopedBrick.Code(HoopedBrick.LinedFace, brick, side),
      ]
      : [BandedBrick.Code(BandedBrick.LinedFace, brick, side)];

  public static List<string> Refused(string legend) =>
    [
      .. BandedBrick
        .Bricks.Where(b => Takes(legend, BandedBrick.PlacedCode(b)))
        .SelectMany(Strapped)
        .Concat(
          BandedBrick.CommonBricks.SelectMany(b =>
            BandedBrick
              .Sides.Where(s =>
                Takes(legend, BandedBrick.Code(BandedBrick.Lined, b, s))
              )
              .SelectMany(s => StrappedLined(b, s))
          )
        )
        .Where(code => !Takes(legend, code))
        .Select(code => $"{legend} refuses {code}"),
    ];

  // Fails when a pattern of IiexCodes loses a kind of either family (mutant: "plain" out of HoopedKinds), or a
  // layout names the bare brick alone (mutant: the coke oven back on VanillaCodes.FireBricks).
  [Fact]
  public void A_cell_that_takes_a_brick_takes_it_strapped() {
    string[] legends =
    [
      .. DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExBlockDef>()
        .Select(d => d.ToJson()["attributes"]?["multiblockStructure"])
        .OfType<JObject>()
        .SelectMany(layout => ((JObject)layout["blockNumbers"]!).Properties())
        .Select(p => p.Name)
        .Distinct(),
    ];

    Assert.Empty(
      Premise
        .NotEmpty(
          legends.Where(l =>
            BandedBrick.Bricks.Any(b => Takes(l, BandedBrick.PlacedCode(b)))
          ),
          "legends that take a bare brick"
        )
        .SelectMany(Refused)
    );
  }

  // Fails when a legend that names a bare brick alone is not told the strapped codes it refuses.
  [Fact]
  [PlantedDefect(typeof(StrappedBrickLaw), nameof(Refused))]
  public void A_legend_of_the_bare_brick_alone_is_found() {
    string brick = BandedBrick.Bricks.First();
    string legend = BandedBrick.PlacedCode(brick);

    Assert.Contains(
      $"{legend} refuses {BandedBrick.Code(BandedBrick.Plain, brick, "n")}",
      Refused(legend)
    );
  }

  // Fails when a cell that asks for iron takes a brick with none (mutant: brickcourse-.* added to one of them).
  [Theory]
  [InlineData(IiexCodes.Stack)]
  [InlineData(IiexCodes.CupolaLining)]
  [InlineData(IiexCodes.Hooped)]
  [InlineData(IiexCodes.PuddlingRing)]
  [InlineData(IiexCodes.StackRing)]
  public void A_cell_that_asks_for_iron_refuses_every_bare_brick(
    string legend
  ) =>
    Assert.DoesNotContain(
      BandedBrick.Bricks,
      b => Takes(legend, BandedBrick.PlacedCode(b))
    );
}

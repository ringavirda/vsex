using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Compat;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A world saved while the riveted pipe family was called plated: each old code resolves to
/// the new block or item, variant and facing kept, and a saved tuyere kind reads as the new one.</summary>
public class PlatedToRivetedTests {
  private static readonly string[] BlockCodes =
  [
    "straight-ns",
    "straight-we",
    "bend-nw",
    "tjunction-uns",
    "xjunction-nswe",
    "junction-nsweud",
    "corner-unw",
    "valve-ns-d",
    "passthrough-fire-ns",
    "passthroughbend-brown-nw",
    "passthroughbanded-fire-ud-n",
  ];

  private static IEnumerable<(AssetLocation Old, AssetLocation New)> Pairs(
    TestWorld world,
    IEnumerable<string> registered,
    bool blocks
  ) {
    int id = 0;
    foreach (string code in registered)
      if (blocks)
        world.Register(TestBlocks.Configure(new Block(), code, 100 + id++));
      else
        world.RegisterItem(code);
    return blocks
      ? new PlatedToRivetedBlocks().GetRemaps(world.Api)
      : new PlatedToRivetedItems().GetRemaps(world.Api);
  }

  public static TheoryData<string> Blocks() => [.. BlockCodes];

  // Fails when a block kind or facing of the plated family has no remap to its riveted block.
  [Theory]
  [MemberData(nameof(Blocks))]
  public void A_plated_pipe_block_resolves_to_the_riveted_block_with_its_variant(
    string rest
  ) {
    var pairs = Pairs(
      new TestWorld(),
      BlockCodes.Select(c => $"iiex:pipe-riveted-{c}"),
      blocks: true
    );

    Assert.Contains(
      (
        new AssetLocation($"iiex:pipe-plated-{rest}"),
        new AssetLocation($"iiex:pipe-riveted-{rest}")
      ),
      pairs
    );
  }

  private static readonly string[] LadleRests =
  [
    .. new[] { "wet", "dried" }.SelectMany(d =>
      new[] { "n", "e", "s", "w" }.Select(side => $"{d}-{side}")
    ),
  ];

  public static TheoryData<string> Ladles() => [.. LadleRests];

  // Fails when a daub state or facing of the plated shank ladle has no remap to its riveted block.
  [Theory]
  [MemberData(nameof(Ladles))]
  public void A_plated_ladle_block_resolves_to_the_riveted_block_with_its_state(
    string rest
  ) {
    var pairs = Pairs(
      new TestWorld(),
      LadleRests.Select(r => $"iiex:molten-shankladle-riveted-{r}"),
      blocks: true
    );

    Assert.Contains(
      (
        new AssetLocation($"iiex:molten-shankladle-plated-{rest}"),
        new AssetLocation($"iiex:molten-shankladle-riveted-{rest}")
      ),
      pairs
    );
  }

  // Fails when a saved ladle code keeps its old name, loses its daub or facing, or a cast ladle is renamed.
  [Theory]
  [InlineData(
    "iiex:molten-shankladle-plated-dried-n",
    "iiex:molten-shankladle-riveted-dried-n"
  )]
  [InlineData(
    "iiex:molten-shankladle-plated-wet-w",
    "iiex:molten-shankladle-riveted-wet-w"
  )]
  [InlineData(
    "iiex:molten-shankladle-cast-dried-e",
    "iiex:molten-shankladle-cast-dried-e"
  )]
  [InlineData("", "")]
  [InlineData(null, null)]
  public void A_saved_ladle_code_reads_as_it_is_called_now(
    string? saved,
    string? expected
  ) => Assert.Equal(expected, PlatedToRiveted.Ladle(saved));

  // Fails when a plated item is not remapped to the riveted one.
  [Theory]
  [InlineData("iiex:pipecap-plated", "iiex:pipecap-riveted")]
  [InlineData("iiex:plated-tuyere", "iiex:riveted-tuyere")]
  [InlineData("iiex:diagram-pipe-plated", "iiex:diagram-pipe-riveted")]
  public void A_plated_item_resolves_to_the_riveted_item(string old, string now) {
    var pairs = Pairs(
      new TestWorld(),
      [
        "iiex:pipecap-riveted",
        "iiex:riveted-tuyere",
        "iiex:diagram-pipe-riveted",
      ],
      blocks: false
    );

    Assert.Contains((new AssetLocation(old), new AssetLocation(now)), pairs);
  }

  // Fails when a hearth's saved tuyere kind keeps its old name or an empty kind reads as set.
  [Theory]
  [InlineData("plated", "riveted")]
  [InlineData("cast", "cast")]
  [InlineData("", null)]
  [InlineData(null, null)]
  public void A_saved_tuyere_kind_reads_as_it_is_called_now(
    string? saved,
    string? expected
  ) => Assert.Equal(expected, PlatedToRiveted.Kind(saved));
}

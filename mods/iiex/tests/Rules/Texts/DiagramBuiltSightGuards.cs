using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The blocks a diagram lays in a dug pit are in no creative tab and no handbook list, the blocks the
/// vice bench makes stay listed, and no handbook text links a block the handbook does not list.</summary>
[Collection(IiexWorldCollection.Name)]
public class DiagramBuiltSightGuards(IiexWorld shared)
  : IClassFixture<IiexWorld> {
  private static readonly string[] Locales = ["en", "ru", "uk"];

  private readonly TestWorld _world = shared.World;

  // The block family of each pit form: its member code cut to the first two words, side and colour left open.
  private string[] PitPatterns =>
    [
      .. FlaskPits
        .Of(_world.World)
        .Select(f => Regex.Replace(f.Member, @"^([^-]+-[^-]+)-.*$", "$1-*")),
    ];

  private IEnumerable<Block> PitLaid() =>
    _world.World.Blocks.Where(b =>
      b is { Id: not 0 }
      && b.Code != null
      && PitPatterns.Any(p => WildcardUtil.Match(p, b.Code.ToString()))
    );

  private static bool Listed(Block block) =>
    block.Attributes?["handbook"]["exclude"].AsBool(false) != true
    && (
      block.CreativeInventoryTabs is { Length: > 0 }
      || block.CreativeInventoryStacks is { Length: > 0 }
      || block.Attributes?["handbook"]["include"].AsBool(false) == true
    );

  // Fails when a block a diagram lays in a pit has a creative tab or stack, or is not handbook-excluded (mutant: a
  // CreativeTab put back on the sand bed).
  [Fact]
  public void A_pit_laid_block_is_in_no_creative_tab_and_is_handbook_excluded() {
    Block[] laid = [.. PitLaid()];
    Assert.NotEmpty(laid);
    Assert.All(
      laid,
      b =>
        Assert.True(
          b.CreativeInventoryTabs is not { Length: > 0 }
            && b.CreativeInventoryStacks is not { Length: > 0 }
            && b.Attributes?["handbook"]["exclude"].AsBool(false) == true,
          b.Code.ToString()
        )
    );
  }

  // Fails when a block the vice bench makes and a diagram builds in stages is hidden from the lists, since the
  // handbook page of its recipe and stages is the player's only guide to it (mutant: HandbookExclude on the lathe).
  [Fact]
  public void A_grid_made_station_block_stays_listed() {
    var catalogue = IiexRecipeConfig.DefaultCatalogue().Values;
    string[] stations =
    [
      .. catalogue
        .Where(e => e.Type == "rcc")
        .Select(e => e.Match)
        .Intersect(catalogue.Where(e => e.Type == "grid").Select(e => e.Match)),
    ];
    Assert.NotEmpty(stations);
    var hidden = new List<string>();
    foreach (string pattern in stations) {
      Block[] blocks =
      [
        .. _world.World.Blocks.Where(b =>
          b is { Id: not 0 }
          && b.Code != null
          && WildcardUtil.Match(pattern, b.Code.ToString())
        ),
      ];
      if (blocks.Length == 0 || !blocks.Any(Listed))
        hidden.Add(pattern);
    }

    Assert.True(hidden.Count == 0, string.Join("\n", hidden));
  }

  // Fails when a handbook text in any locale links a block that the handbook does not list (mutant: one link put
  // back to handbook://block-iiex:casting-sandbed-n).
  [Fact]
  public void No_handbook_link_names_a_block_the_handbook_hides() {
    var found = new List<string>();
    foreach (string locale in Locales) {
      foreach (
        (string page, string text) in HandbookFiles.Texts("iiex", locale)
      )
        foreach (
          Match m in Regex.Matches(text, @"handbook://block-(iiex:[a-z0-9\-]+)")
        ) {
          Block block = _world.World.GetBlock(
            new AssetLocation(m.Groups[1].Value)
          );
          if (block == null || block.Id == 0 || !Listed(block))
            found.Add($"{locale}/{page}: {m.Groups[1].Value}");
        }
    }

    Assert.True(found.Count == 0, string.Join("\n", found));
  }
}

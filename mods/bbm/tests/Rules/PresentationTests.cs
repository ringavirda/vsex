using System;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace BaggeBlower.Tests;

/// <summary>Where a player finds the blower: its creative tab and its handbook page.</summary>
public class PresentationTests : LoadedTest {
  [Fact]
  public void Every_item_and_the_north_block_are_in_the_mods_tab() {
    CollectibleObject[] own =
    [
      .. World
        .World.Collectibles.Where(c => c.Code?.Domain == "bbm")
        .Where(c =>
          c is Item || c.Code.Path.EndsWith("-n", StringComparison.Ordinal)
        )
        // No player holds a mirrored hand: it drops and picks as the drawn one.
        .Where(c =>
          (c as Block)?.GetBehavior<BlockBehaviorExSideChoice>()
            is not { IsMirrored: true }
        ),
    ];

    Assert.Contains(own, c => c is Block);
    Assert.Contains(own, c => c is Item);
    Assert.Empty(
      own.Where(c => c.CreativeInventoryTabs?.Contains("bbm") != true)
        .Select(c => c.Code.ToString())
    );
  }

  [Fact]
  public void The_blocks_guide_names_a_page_that_ships() {
    Block block = World.World.GetBlock(new AssetLocation("bbm:blower-fire-n"))!;
    string? code = block.Attributes?["handbook"]?["page"]?.AsString();
    string assets = RepoPaths.Assets("bbm");

    JObject page = Directory
      .EnumerateFiles(Path.Combine(assets, "config", "handbook"), "*.json")
      .Select(f => JObject.Parse(File.ReadAllText(f)))
      .Single(d => (string?)d["pageCode"] == code);

    string title = ((string)page["title"]!).Split(':')[1];
    Assert.All(
      new[] { "en", "ru", "uk" },
      language =>
        Assert.NotNull(
          JObject.Parse(
            File.ReadAllText(Path.Combine(assets, "lang", language + ".json"))
          )[title]
        )
    );
  }

  [Fact]
  public void The_handbook_pages_are_whole_in_every_language() {
    Assert.Contains("bbm", HandbookFiles.Domains());
    Assert.Empty(HandbookFiles.Problems("bbm"));
  }
}

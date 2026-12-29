using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>No iiex block gives back a block a survival player cannot hold: one that is only made in place, by a click
/// or a machine, drops what it was made of.</summary>
[Collection(SharedIiex.Name)]
public class OwnDropLaw(SharedIiex shared) {
  /// <summary>Code wildcards of the dropped block, without the domain, and why it drops itself.</summary>
  private static readonly Dictionary<string, string> Excused = new() {
    ["castanvil-*"] =
      "a faced cast anvil is carried whole, as vanilla's anvil; its face is fitted in place",
    ["pipe-cast-pressurevalve-*"] =
      "withheld in the alpha with the machine gear that builds it",
  };

  private static bool IsExcused(string code) =>
    Excused
      .Keys.Concat(IiexReleases.LaterCodes)
      .Any(w => WildcardUtil.Match(w, code["iiex:".Length..]));

  // A block's census row reads "produced by" only when it is made in place and its own drop hands it out, and "kit"
  // when the craft walk is given it: a station laid in a pit, or a block of the ground.
  public static bool HeldOtherwise(Holdable.Entry entry) =>
    entry.State == Holdable.State.Yes
    && entry.Why != "kit"
    && !entry.Why.StartsWith("produced by ", StringComparison.Ordinal);

  // Fails when a block made only in place, or one the walk is merely given, reads as held.
  [Theory]
  [PlantedDefect(typeof(OwnDropLaw), nameof(HeldOtherwise))]
  [InlineData(Holdable.State.Yes, "crafted", true)]
  [InlineData(Holdable.State.Yes, "produced by iiex:planted", false)]
  [InlineData(Holdable.State.Yes, "kit", false)]
  [InlineData(Holdable.State.No, "not holdable", false)]
  public void A_block_only_its_own_drop_yields_is_told(
    Holdable.State state,
    string why,
    bool held
  ) =>
    Assert.Equal(
      held,
      HeldOtherwise(
        new Holdable.Entry(
          "iiex:planted",
          EnumItemClass.Block,
          state,
          why,
          false
        )
      )
    );

  // Fails when a banded passthrough drops itself: the plain one it was banded from is the item.
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void A_banded_passthrough_drops_the_plain_one(string tier) {
    Assert.Equal(
      [$"iiex:pipe-{tier}-passthrough-red-ns"],
      IiexHoldable.Census.Drops[$"iiex:pipe-{tier}-passthroughbanded-red-we-e"]
    );
  }

  // Fails when a block nothing else yields drops itself (the floor flask's GetDrops override out).
  [Fact]
  public void No_block_drops_a_block_only_that_drop_yields() {
    Holdable.Census read = IiexHoldable.Census;
    Dictionary<string, Holdable.Entry> census = read.Entries.ToDictionary(e =>
      e.Code
    );
    Premise.NotEmpty(read.Drops, "blocks with drops");
    Assert.Equal(
      [],
      shared
        .World.World.Blocks.Where(b =>
          b is { Id: not 0, Code.Domain: "iiex" }
          && !read.Drops.ContainsKey(b.Code.ToString())
        )
        .Select(b => b.Code.ToString())
    );

    var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
    var judged = new HashSet<string>(StringComparer.Ordinal);
    foreach ((string block, IReadOnlyList<string> drops) in read.Drops)
      foreach (string dropped in drops)
        if (
          census.TryGetValue(dropped, out Holdable.Entry? entry)
          && entry.Type == EnumItemClass.Block
          && !HeldOtherwise(entry)
        ) {
          judged.Add(dropped);
          if (!IsExcused(dropped))
            found[$"{block} -> {dropped}"] = entry.Why;
        }

    Assert.True(
      found.Count == 0,
      "\n" + string.Join("\n", found.Select(f => $"{f.Key}: {f.Value}"))
    );
    Assert.All(
      Excused.Keys,
      w => Assert.Contains(judged, d => WildcardUtil.Match("iiex:" + w, d))
    );
  }
}

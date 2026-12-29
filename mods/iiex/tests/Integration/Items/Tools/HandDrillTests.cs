using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Tools;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The ratchet brace: the drill's tiers and lives, the bench step pattern that only it matches, the
/// stroke default its steps play and the point each hole costs it.</summary>
[Collection(SharedIiex.Name)]
public class HandDrillTests(SharedIiex shared) {
  private const string Domain = "iiex";

  private static JObject Drill() =>
    HandDrillItemDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .Single(j =>
        (string?)j["code"] == HandDrillItemDefinitions.HandDrillCode
      );

  // Fails when the drill's tier or life moves off iron 1 and 120, steel 2 and 300.
  [Fact]
  public void The_drill_carries_the_files_tiers_and_lives() {
    JObject drill = Drill();
    var tiers = (JObject)drill["attributesByType"]!;
    var lives = (JObject)drill["durabilityByType"]!;

    Assert.Equal(2, tiers.Count);
    Assert.Equal(1, (int)tiers["*-iron"]!["machinetool"]!["tier"]!);
    Assert.Equal(2, (int)tiers["*-steel"]!["machinetool"]!["tier"]!);
    Assert.Equal(120, (int)lives["*-iron"]!);
    Assert.Equal(300, (int)lives["*-steel"]!);
  }

  // Fails when a part, or any other iiex item, takes a code the bench's drill pattern matches.
  [Fact]
  public void No_item_but_the_drills_variants_matches_the_bench_pattern() {
    string[] matched =
    [
      .. shared
        .World.World.Items.Where(i => i?.Code != null)
        .Select(i => i.Code.ToString())
        .Where(c => WildcardUtil.Match("iiex:handdrill-*", c))
        .Order(),
    ];

    Assert.Equal(["iiex:handdrill-iron", "iiex:handdrill-steel"], matched);
  }

  // Fails when the workbench catalogue loses the drill's default row, or its animation, sound or stroke moves.
  [Theory]
  [InlineData("iiex:handdrill-iron")]
  [InlineData("iiex:handdrill-steel")]
  public void The_catalogue_plays_the_firestarter_stroke_for_the_drill(
    string tool
  ) {
    CraftToolDefault row = CraftSequenceRegistry.Shared.ToolDefault(tool)!;

    Assert.Equal("startfire", row.Animation);
    Assert.Equal("game:sounds/player/handdrill", row.Sound);
    Assert.Equal(2f, row.Stroke);
    Assert.Equal(0f, row.Strike);
  }

  // Fails when a finished drill step costs the drill more or less than one point, e.g. a stepWear attribute on it.
  [Fact]
  public void A_finished_step_costs_the_drill_one_point() {
    TestWorld world = shared.World;
    Item drill = world.World.GetItem(new AssetLocation("iiex:handdrill-iron"));
    Item ingot = world.World.GetItem(new AssetLocation("game:ingot-iron"));
    ItemSlot[] slots = [new DummySlot(), new DummySlot(), new DummySlot()];
    slots[0].Itemstack = new ItemStack(ingot, 1);
    var order = new CraftOrder(
      "test:part",
      [
        new CraftInput(
          0,
          "blank",
          new CraftingRecipeIngredient
          {
            Type = EnumItemClass.Item,
            MatchingType = EnumRecipeMatchType.Wildcard,
            Code = ingot.Code,
            Quantity = 1,
          }
        ),
      ],
      null,
      null,
      [1, 2],
      new ItemStack(ingot, 1)
    );
    var run = new CraftSequenceRun(
      new CraftSequence(
        "test:part",
        [
          new CraftStep("iiex:handdrill-*", null, 4f, null, null, null),
          new CraftStep("iiex:handdrill-*", null, 4f, null, null, null),
        ],
        []
      ),
      order,
      slots,
      new Random(1)
    );
    var hands = new DummySlot(new ItemStack(drill));

    Assert.Equal(
      CraftSequenceProgress.StepDone,
      run.Hold(world.World, 4f, hands, null, false)
    );

    Assert.Equal(
      119,
      hands.Itemstack.Collectible.GetRemainingDurability(hands.Itemstack)
    );
  }
}

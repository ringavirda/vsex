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

/// <summary>The trowel: the life, the step pattern that only the tool matches, the stroke
/// defaults their steps play, the bench recipes that make them and the point each finished step costs.</summary>
[Collection(SharedIiex.Name)]
public class ConstructionToolTests(SharedIiex shared) {
  private const string Domain = "iiex";

  private static JObject Def(string code) =>
    ConstructionToolItemDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == code);

  // Fails when a tool's life moves off trowel iron 200, or a tool takes a tier or a step wear.
  [Theory]
  [InlineData("trowel", 200)]
  public void A_tool_carries_its_life_and_no_tier(string code, int life) {
    JObject tool = Def(code);
    var lives = (JObject)tool["durabilityByType"]!;

    Assert.Single(lives);
    Assert.Equal(life, (int)lives["*-iron"]!);
    Assert.Null(tool["attributesByType"]);
    Assert.Null(tool["attributes"]!["stepWear"]);
  }

  // Fails when a head or any other iiex item takes a code a tool's step pattern matches.
  [Theory]
  [InlineData("trowel")]
  public void No_item_but_the_tool_matches_its_step_pattern(string code) {
    string[] matched =
    [
      .. shared
        .World.World.Items.Where(i => i?.Code != null)
        .Select(i => i.Code.ToString())
        .Where(c => WildcardUtil.Match($"iiex:{code}-*", c))
        .Order(),
    ];

    Assert.Equal([$"iiex:{code}-iron"], matched);
  }

  // Fails when the catalogue loses a tool's default row, or its animation, sound or stroke moves.
  [Theory]
  [InlineData("iiex:trowel-iron", "game:sounds/block/loosestone", 1.05f)]
  public void The_catalogue_plays_the_swing_for_the_tool(
    string tool,
    string sound,
    float stroke
  ) {
    _ = shared.World;
    CraftToolDefault row = CraftSequenceRegistry.Shared.ToolDefault(tool)!;

    Assert.Equal("hammerhit", row.Animation);
    Assert.Equal(sound, row.Sound);
    Assert.Equal(stroke, row.Stroke);
  }

  // Fails when a tool's shape goes back to its placeholder (the trowel's five elements)
  // instead of the finished drawing's elements.
  [Theory]
  [InlineData("trowel", "Blade,Foot,Handle", 14)]
  public void A_tool_wears_its_finished_drawing(
    string code,
    string roots,
    int boxes
  ) {
    var shape = JObject.Parse(
      shared
        .World.Api.Assets.Get(
          new AssetLocation($"iiex:shapes/item/{code}.json")
        )
        .ToText()
    );

    static int Count(JToken elements) =>
      elements.Sum(e => 1 + Count(e["children"] ?? new JArray()));

    var names = ((JArray)shape["elements"]!).Select(e => (string)e["name"]!);
    Assert.All(roots.Split(','), r => Assert.Contains(r, names));
    Assert.Equal(boxes, Count(shape["elements"]!));
  }

  // Fails when an assembly recipe stops producing its tool from the head and a stick.
  [Theory]
  [InlineData("trowel", "trowelblade")]
  public void The_tool_is_made_from_its_head_and_a_stick(
    string tool,
    string head
  ) {
    GridRecipe recipe = shared.World.World.GridRecipes.Single(r =>
      r.Output.Code.ToString() == $"iiex:{tool}-iron"
    );

    string[] needed =
    [
      .. recipe.Ingredients.Values.Select(i => i.Code.ToString()).Order(),
    ];
    Assert.Equal(["game:stick", $"iiex:{head}"], needed);
  }

  // Fails when a finished step costs the tool more or less than one point, e.g. a stepWear attribute on it.
  [Theory]
  [InlineData("iiex:trowel", 199)]
  public void A_finished_step_costs_the_tool_one_point(string tool, int left) {
    TestWorld world = shared.World;
    Item held = world.World.GetItem(new AssetLocation($"{tool}-iron"));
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
          new CraftStep($"{tool}-*", null, 4f, null, null, null),
          new CraftStep($"{tool}-*", null, 4f, null, null, null),
        ],
        []
      ),
      order,
      slots,
      new Random(1)
    );
    var hands = new DummySlot(new ItemStack(held));

    Assert.Equal(
      CraftSequenceProgress.StepDone,
      run.Hold(world.World, 4f, hands, null, false)
    );

    Assert.Equal(
      left,
      hands.Itemstack.Collectible.GetRemainingDurability(hands.Itemstack)
    );
  }
}

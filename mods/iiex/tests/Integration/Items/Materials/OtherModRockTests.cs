using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Rocks only another mod adds: which stages and recipes take their sand and stone, and the
/// flux patch for Geology Additions' dolostone.</summary>
public class OtherModRockTests {
  private sealed class StubBlockEntity : BlockEntity;

  // Fails when the patch loses its dependsOn, is inverted, or gives another stack, count or tier.
  [Fact]
  public void Dolostone_crushes_to_flux_only_beside_geology_additions() {
    JToken patch = JArray
      .Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Assets("iiex"),
            "patches",
            "compat",
            "geoaddons",
            "stone-crushing.json"
          )
        )
      )
      .Single();

    Assert.True(
      JToken.DeepEquals(
        JObject.Parse(
          """
          {
            "file": "game:itemtypes/resource/stone.json",
            "op": "addmerge",
            "path": "/crushingPropsByType/stone-dolostone",
            "value": {
              "crushedStack": { "type": "item", "code": "iiex:crushed-limestone" },
              "quantity": { "avg": 1 },
              "hardnessTier": 1
            },
            "side": "Server",
            "dependsOn": [{ "modid": "geoaddons" }]
          }
          """
        ),
        patch
      ),
      patch.ToString()
    );
  }

  private static IEnumerable<JToken> StageTables() =>
    BlockLawGuards
      .Defs.Value.OfType<ExBlockDef>()
      .SelectMany(def =>
        DefinitionLayouts.Resolved(def).SelectTokens("$..stages")
      );

  private static IEnumerable<JToken> Ingredients(string code) =>
    StageTables()
      .SelectMany(stages => stages.SelectTokens("$..requireStacks[*]"))
      .Where(t => (string?)t["code"] == code);

  private static ExConstructionIngredient Resolved(
    TestWorld world,
    JToken token
  ) {
    var ingredient = new JsonObject(token).AsObject<ExConstructionIngredient>(
      null!,
      "game"
    );
    ingredient.Resolve(world.World, "test");
    return ingredient;
  }

  // A game:stone-* code is an item; sand and cobblestone are blocks.
  private static ItemStack Stack(
    TestWorld world,
    string code,
    params (string Group, string State)[] variants
  ) {
    if (code.StartsWith("game:stone-", StringComparison.Ordinal)) {
      Item item = world.RegisterItem(code);
      foreach (var (group, state) in variants)
        item.VariantStrict[group] = state;
      return new ItemStack(item, 64);
    }
    var block = TestBlocks.Configure(
      new Block(),
      code,
      world.World.Blocks.Count + 9000,
      variants
    );
    world.Register(block);
    return new ItemStack(block, 64);
  }

  // Fails when a sand stage is held to a list of rocks again, or takes the layered sand block.
  [Fact]
  public void Every_sand_stage_takes_another_mods_sand_and_no_layered_sand() {
    using var world = new TestWorld();
    ItemStack gneiss = Stack(world, "game:sand-gneiss", ("rock", "gneiss"));
    ItemStack layered = Stack(
      world,
      "game:sand-gneiss-3",
      ("rock", "gneiss"),
      ("layer", "3")
    );
    JToken[] sand = [.. Ingredients("game:sand-*")];

    // Casting bed, floor flask at two depths, long flask and cupola hearth.
    Assert.Equal(5, sand.Length);
    Assert.All(
      sand,
      token => {
        ExConstructionIngredient ingredient = Resolved(world, token);
        Assert.True(ingredient.SatisfiesAsIngredient(gneiss));
        Assert.False(ingredient.SatisfiesAsIngredient(layered));
      }
    );
  }

  // Fails when the blower's stage is held to a list of rocks, or takes a state it skips.
  [Fact]
  public void The_stone_stage_takes_another_mods_stone_and_no_excluded_one() {
    using var world = new TestWorld();
    ItemStack gneiss = Stack(world, "game:stone-gneiss", ("rock", "gneiss"));
    ItemStack[] excluded =
    [
      .. new[]
      {
        "meteorite-iron",
        "halite",
        "scoria",
        "tuff",
        "travertine",
        "bogiron",
      }.Select(rock => Stack(world, $"game:stone-{rock}", ("rock", rock))),
    ];
    JToken[] stone = [.. Ingredients("game:stone-*")];

    // The tub blast machine, drawn and mirrored.
    Assert.Equal(2, stone.Length);
    Assert.All(
      stone,
      token => {
        ExConstructionIngredient ingredient = Resolved(world, token);
        Assert.True(ingredient.SatisfiesAsIngredient(gneiss));
        Assert.All(
          excluded,
          rock =>
            Assert.False(
              ingredient.SatisfiesAsIngredient(rock),
              rock.Collectible.Code.ToString()
            )
        );
      }
    );
  }

  // Fails when the live click refuses another mod's rock, stores none of it or takes the refused stack.
  [Theory]
  [InlineData("game:sand-*", "game:sand-gneiss", "game:sand-gneiss-3")]
  [InlineData("game:stone-*", "game:stone-gneiss", "game:stone-bogiron")]
  public void A_click_pays_a_stage_with_another_mods_rock(
    string wildcard,
    string taken,
    string refused
  ) {
    int paid = 0;
    foreach (JToken stages in StageTables()) {
      for (int stage = 1; stage < stages.Count(); stage++) {
        if (
          stages[stage]!
            ["requireStacks"]
            ?.Any(t => (string?)t["code"] == wildcard) != true
        )
          continue;
        using var world = new TestWorld();
        ItemStack good = Stack(world, taken, ("rock", "gneiss"));
        ItemStack bad = Stack(
          world,
          refused,
          ("rock", refused.EndsWith("bogiron") ? "bogiron" : "gneiss")
        );
        // The stage's other materials, one of each code.
        var others = new List<ItemStack>();
        foreach (JToken row in stages[stage]!["requireStacks"]!) {
          string code = ((string)row["code"]!).Replace("*", "iron");
          if ((string?)row["code"] == wildcard)
            continue;
          Item item = world.RegisterItem(code);
          item.VariantStrict["metal"] = "iron";
          others.Add(new ItemStack(item, 64));
        }
        var be = new StubBlockEntity {
          Block = TestBlocks.Configure(new Block(), "stub:site", 8999),
          Pos = new BlockPos(0, 0, 0, 0),
        };
        be.Initialize(world.Api);
        var behavior = new ExRightClickConstructable(be);
        behavior.Initialize(
          world.Api,
          new JsonObject(new JObject { ["stages"] = stages.DeepClone() })
        );
        var rcc = (ExRightClickConstruction)
          ReflectionHelpers.GetField(behavior, "rcc")!;
        rcc.CurrentCompletedStage = stage - 1;
        TestPlayer payer = world.Player();
        payer.GameMode = EnumGameMode.Survival;
        // The stage's tool sits in the active first slot.
        if ((string?)stages[stage]!["tool"] is { } tool)
          others.Insert(
            0,
            new ItemStack(world.RegisterItem(tool.Replace("*", "iron")))
          );
        int tools = stages[stage]!["tool"] == null ? 0 : 1;
        int Click(ItemStack offered) {
          ItemStack[] held = [.. others.Select(o => o.Clone())];
          for (int i = 0; i < payer.Hotbar.Count; i++)
            payer.Hotbar[i].Itemstack =
              i == tools ? offered.Clone()
              : i < tools ? held[i]
              : i <= held.Length ? held[i - 1]
              : null;
          EnumHandling handling = EnumHandling.PassThrough;
          behavior.OnBlockInteractStart(
            world.World,
            payer.Player,
            new BlockSelection { Position = be.Pos },
            ref handling
          );
          return rcc.CurrentCompletedStage;
        }

        Assert.Equal(stage - 1, Click(bad));
        Assert.Equal(64, payer.Hotbar[tools].StackSize);
        Assert.Equal(stage, Click(good));
        Assert.Equal("gneiss", rcc.StoredWildCards["rock"]);
        paid++;
      }
    }

    Assert.True(paid > 0, "no stage past the first takes " + wildcard);
  }

  // Fails when a through-wall box recipe takes a stone or cobblestone it has no variant for, so the
  // stack is spent on a missing block.
  [Theory]
  [InlineData("axlewall", "stone")]
  [InlineData("castironwallboxmain", "cobblestone")]
  public void A_wall_box_recipe_refuses_another_mods_rock(
    string file,
    string family
  ) {
    using var world = new TestWorld();
    ItemStack granite = Stack(
      world,
      $"game:{family}-granite",
      ("rock", "granite")
    );
    ItemStack gneiss = Stack(
      world,
      $"game:{family}-gneiss",
      ("rock", "gneiss")
    );
    JToken[] rows =
    [
      .. JArray
        .Parse(
          File.ReadAllText(
            Path.Combine(
              RepoPaths.Assets("iiex"),
              "recipes",
              "grid",
              file + ".json"
            )
          )
        )
        .SelectTokens($"$..ingredients.*")
        .Where(t => (string?)t["code"] == $"game:{family}-*"),
    ];

    Assert.NotEmpty(rows);
    Assert.All(
      rows,
      row => {
        var ingredient = new JsonObject(row).AsObject<CraftingRecipeIngredient>(
          null!,
          "game"
        );
        ingredient.Resolve(world.World, "test");
        Assert.True(ingredient.SatisfiesAsIngredient(granite));
        Assert.False(ingredient.SatisfiesAsIngredient(gneiss));
      }
    );
  }
}

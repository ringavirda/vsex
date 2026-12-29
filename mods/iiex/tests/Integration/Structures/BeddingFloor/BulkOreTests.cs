using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bulk ore items and blocks: the seam blocks and their drops, the lumps' metal units, the
/// crushed and roasted ore's bloom and role, and the hammer's nuggets.</summary>
public class BulkOreTests {
  private const string Domain = "iiex";

  private static JObject Item(string code) =>
    DefinitionGoldens
      .Collect(Domain, typeof(IiexConfig).Assembly)
      .OfType<ExItemDef>()
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == code);

  private static JObject Block(string code) =>
    BulkOreBlockDefinitions
      .Definitions(Domain)
      .Select(d => (JObject)d.ToJson())
      .Single(j => (string?)j["code"] == code);

  private static JToken[] Roles() =>
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
        )
      )["materials"]!,
    ];

  // Fails when metalUnits is removed from a lump, which leaves it with no tooltip yield and no nuggets.
  [Theory]
  [InlineData("ore-ironstone", 30)]
  [InlineData("hematite-massive-lump", 60)]
  public void A_lump_carries_its_metal_units_and_no_smelting_of_its_own(
    string code,
    int units
  ) {
    JObject lump = Item(code);

    Assert.Equal(units, (int)lump["attributes"]!["metalUnits"]!);
    Assert.Null(lump["combustibleProps"]);
    Assert.Equal("iiex.ItemSeamLump", (string?)lump["class"]);
  }

  // Fails when a lump crushes to another count, or a pounder cap below tier 3 could crush it.
  [Theory]
  [InlineData("ore-ironstone", "crushed-ironstone", 6)]
  [InlineData("hematite-massive-lump", "hematite-massive-crushed", 12)]
  public void A_lump_crushes_to_its_crushed_ore_at_tier_3(
    string code,
    string crushed,
    int count
  ) {
    JToken props = Item(code)["crushingProps"]!;

    Assert.Equal($"iiex:{crushed}", (string?)props["crushedStack"]!["code"]);
    Assert.Equal(count, (double)props["quantity"]!["avg"]!, 3);
    Assert.Equal(3, (int)props["hardnessTier"]!);
  }

  // Fails when a stage's bloom ratio moves off 20, vanilla's 5 u per ore unit, or a stage loses its bloom.
  [Theory]
  [InlineData("crushed-ironstone")]
  [InlineData("hematite-massive-crushed")]
  [InlineData("roasted-ironstone")]
  public void Crushed_and_roasted_ore_bloom_at_vanillas_rate(string code) {
    JObject ore = Item(code);

    Assert.Equal(20, (int)ore["combustibleProps"]!["smeltedRatio"]!);
    Assert.Equal(
      "game:ironbloom",
      (string?)ore["combustibleProps"]!["smeltedStack"]!["code"]
    );
    Assert.Equal(128, (int)ore["maxstacksize"]!);
  }

  // Fails when a stage loses the ironore role, which makes the bedding floor refuse it.
  [Theory]
  [InlineData("iiex:crushed-ironstone")]
  [InlineData("iiex:hematite-massive-crushed")]
  [InlineData("iiex:roasted-ironstone")]
  public void Crushed_and_roasted_ore_hold_the_ironore_role(string code) {
    Assert.Contains(
      Roles(),
      m => (string?)m["role"] == "ironore" && (string?)m["code"] == code
    );
  }

  // Fails when the hammer recipe is dropped or points at the other ore's nugget.
  [Theory]
  [InlineData("ore-ironstone", "game:nugget-limonite")]
  [InlineData("hematite-massive-lump", "game:nugget-hematite")]
  public void A_hammer_strikes_a_lump_into_nuggets(string lump, string nugget) {
    JObject recipe = Recipes
      .Grid.BulkOreRecipeDefinitions.Definitions(Domain)
      .Select(d => (JObject)d.ToJson()[0]!)
      .Single(j => (string?)j["output"]?["code"] == nugget);

    Assert.Contains(
      recipe["ingredients"]!.Children<JProperty>().Select(p => p.Value),
      i => (string?)i["code"] == $"iiex:{lump}"
    );
  }

  // Fails when a seam block's mining tier, resistance or prospecting flag moves off the ruled numbers.
  [Theory]
  [InlineData("seamore")]
  [InlineData("crackedore")]
  public void A_seam_block_is_softer_than_rock_and_mined_at_the_iron_tier(
    string code
  ) {
    JObject block = Block(code);

    Assert.Equal(3, (int)block["requiredMiningTier"]!);
    Assert.Equal(6.0, (double)block["resistance"]!, 3);
    Assert.True((bool)block["attributes"]!["propickable"]!);
    Assert.Equal("Ore", (string?)block["blockmaterial"]);
    Assert.Equal(
      ["ironstone", "massivehematite"],
      block["variantgroups"]![0]!["states"]!.Select(s => (string)s!)
    );
  }

  // Fails when a seam block drops other than 1.25 of its own lump, or the hematite seam drops ironstone lumps.
  [Theory]
  [InlineData("seamore", "ironstone", "iiex:ore-ironstone")]
  [InlineData("seamore", "massivehematite", "iiex:hematite-massive-lump")]
  public void A_seam_block_drops_one_and_a_quarter_of_its_lump(
    string code,
    string type,
    string lump
  ) {
    JToken drop = Block(code)["dropsByType"]![$"*-{type}"]![0]!;

    Assert.Equal(lump, (string?)drop["code"]);
    Assert.Equal(1.25, (double)drop["quantity"]!["avg"]!, 3);
  }

  // Fails when the seam stops collapsing into its own cracked block.
  [Fact]
  public void A_seam_collapses_into_its_own_cracked_block() {
    JToken unstable = Block("seamore")["behaviors"]!.Single(b =>
      (string?)b["name"] == "UnstableRock"
    )["properties"]!;

    Assert.Equal("iiex:crackedore-{type}", (string?)unstable["collapsedBlock"]);
  }

  // Fails when the outcrop drops anything but one ironstone lump, or loses its pickup.
  [Fact]
  public void A_loose_outcrop_stone_picks_up_as_one_ironstone_lump() {
    JObject loose = Block("looseore");

    Assert.Equal("iiex:ore-ironstone", (string?)loose["drops"]![0]!["code"]);
    Assert.Equal(1, (int)loose["drops"]![0]!["quantity"]!["avg"]!);
    Assert.Contains(
      loose["behaviors"]!,
      b => (string?)b["name"] == "RightClickPickup"
    );
    Assert.Equal(
      "iiex:block/stone/seam/{type}1",
      (string?)loose["textures"]!["rock"]!["base"]
    );
  }

  [Collection(SharedIiex.Name)]
  public class InTheLoadedGame(SharedIiex shared) {
    private IWorldAccessor World => shared.World.World;

    // Fails when the yield line leaves the top of the tooltip, loses its units or its roasted figure, or
    // names a bloom instead of iron.
    [Theory]
    [InlineData(
      "iiex:ore-ironstone",
      "6 ore units of iron: 30 u in a bloomery, 51 u in a blast furnace (55 roasted)"
    )]
    [InlineData(
      "iiex:hematite-massive-lump",
      "12 ore units of iron: 60 u in a bloomery, 102 u in a blast furnace"
    )]
    public void A_lump_reads_its_iron_by_route_first_in_the_tooltip(
      string code,
      string expected
    ) {
      Item lump = World.GetItem(new AssetLocation(code));
      var text = new StringBuilder();
      using var rig = new WindowRig(1f, 800, 600);
      rig.LoadLang(
        "iiex",
        Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
      );
      lump.CrushingProps.CrushedStack.Resolve(World, code);
      lump.GetHeldItemInfo(
        new DummySlot(new ItemStack(lump)),
        text,
        World,
        false
      );

      Assert.Equal(
        expected,
        text.ToString().Split('\n', StringSplitOptions.TrimEntries)[0]
      );
    }

    // Fails when a lump's ore variant stops naming the ore of its nugget attribute, which vanilla's ore code reads.
    [Theory]
    [InlineData("iiex:ore-ironstone", "limonite")]
    [InlineData("iiex:hematite-massive-lump", "hematite")]
    public void A_lump_names_its_ore_variant_after_its_nugget(
      string code,
      string ore
    ) {
      Item lump = World.GetItem(new AssetLocation(code));
      // The harness leaves OnLoaded to the caller; the game runs it on every collectible.
      lump.OnLoaded(shared.World.Api);

      Assert.Equal(ore, lump.Variant["ore"]);
    }

    // Fails when the nugget count stops following the lump's metal units.
    [Theory]
    [InlineData("iiex:ore-ironstone", "game:nugget-limonite", 6)]
    [InlineData("iiex:hematite-massive-lump", "game:nugget-hematite", 12)]
    public void A_hammered_lump_makes_its_nuggets(
      string code,
      string nuggetCode,
      int nuggets
    ) {
      Item lump = World.GetItem(new AssetLocation(code));
      Item nugget = World.GetItem(new AssetLocation(nuggetCode));
      GridRecipe recipe = World.GridRecipes.First(r =>
        r.Output.Code.ToString() == nuggetCode
        && r.Ingredients.Values.Any(i => i.Code.ToString() == code)
      );
      var made = new DummySlot(new ItemStack(nugget));

      nugget.OnCreatedByCrafting(
        [new DummySlot(new ItemStack(lump))],
        made,
        recipe
      );

      Assert.Equal(nuggets, made.Itemstack.StackSize);
    }
  }

  // Fails when the flux role names game:lime again, which makes the bedding floor lay quern lime and refuse crushed limestone.
  [Fact]
  public void The_flux_role_is_crushed_limestone_and_not_lime() {
    JToken[] flux = [.. Roles().Where(m => (string?)m["role"] == "flux")];

    Assert.Equal(
      ["iiex:crushed-limestone"],
      flux.Select(m => (string?)m["code"]).ToArray()
    );
  }

  // Fails when the item is dropped, loses its 128 stack or gains a bloom, which would let a bloomery smelt flux.
  [Fact]
  public void Crushed_limestone_is_a_plain_128_stack_with_no_smelting() {
    JObject item = Item(CrushedLimestoneItemDefinitions.Code);

    Assert.Equal(128, (int)item["maxstacksize"]!);
    Assert.Null(item["combustibleProps"]);
  }
}

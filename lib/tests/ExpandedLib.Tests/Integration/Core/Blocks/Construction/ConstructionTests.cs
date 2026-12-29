using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>
/// Tests <see cref="ExRightClickConstructable.GatesProduction"/> and readiness, one material per
/// stage, <see cref="ExRccSettings"/>, and <see cref="ConstructedAnimator.IsConstructed"/>.
/// </summary>
[Collection("WorldState")]
public class ConstructionTests {
  /// <summary>Minimal concrete block entity: only used to host a behavior under test.</summary>
  private sealed class StubBlockEntity : BlockEntity;

  #region GatesProduction / readiness

  private static ExRightClickConstructable Behavior(
    TestWorld world,
    bool? gatesProduction
  ) {
    var block = TestBlocks.Configure(new Block(), "stub:rccblock", 4999);
    var be = new StubBlockEntity {
      Block = block,
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);

    var json = new JObject {
      // Two stages: IsComplete compares CurrentCompletedStage against Stages.Length - 1.
      ["stages"] = new JArray { new JObject(), new JObject() },
    };
    if (gatesProduction.HasValue)
      json["gatesProduction"] = gatesProduction.Value;

    behavior.Initialize(world.Api, new JsonObject(json));
    return behavior;
  }

  [Fact]
  public void GatesProduction_defaults_to_true_when_the_property_is_absent() {
    var behavior = Behavior(new TestWorld(), gatesProduction: null);

    Assert.True(behavior.GatesProduction);
  }

  [Fact]
  public void GatesProduction_reads_false_from_JSON() {
    var behavior = Behavior(new TestWorld(), gatesProduction: false);

    Assert.False(behavior.GatesProduction);
  }

  [Fact]
  public void An_unfinished_construction_is_not_ready_when_it_gates_production() {
    var behavior = Behavior(new TestWorld(), gatesProduction: true);

    Assert.False(behavior.IsComplete);
    Assert.False(behavior.IsReadyToProduce);
    Assert.True(behavior.StopsProductionWhenNotReady);
  }

  [Fact]
  public void An_unfinished_construction_is_always_ready_when_it_opts_out_of_gating() {
    var behavior = Behavior(new TestWorld(), gatesProduction: false);

    Assert.False(behavior.IsComplete);
    Assert.True(behavior.IsReadyToProduce);
    Assert.False(behavior.StopsProductionWhenNotReady);
  }

  // Fails when Build no longer emits paidTextures.
  [Fact]
  public void PaidTexture_writes_the_binding() {
    JObject properties = new Definitions.ConstructionStages()
      .PaidTexture("common", "common-{brick}")
      .Build();

    Assert.Equal(
      "common-{brick}",
      (string?)properties["paidTextures"]!["common"]
    );
  }

  // Fails when Build no longer emits placedKeys.
  [Fact]
  public void PlacedKey_writes_the_key() {
    JObject properties = new Definitions.ConstructionStages()
      .PlacedKey("brick")
      .Build();

    Assert.Equal(["brick"], properties["placedKeys"]!.Select(k => (string?)k));
  }

  #endregion

  #region ExRccSettings

  private static string FreshDomain() =>
    "rcctest-" + System.Guid.NewGuid().ToString("N")[..8];

  [Fact]
  public void An_unregistered_domain_leaves_the_ratio_unset() {
    Assert.Null(ExRccSettings.BrokenDropsRatio(FreshDomain()));
  }

  [Fact]
  public void A_registered_domain_reads_its_getter_live_on_every_call() {
    string domain = FreshDomain();
    float current = 1f;
    ExRccSettings.RegisterBrokenDropsRatio(domain, () => current);

    Assert.Equal(1f, ExRccSettings.BrokenDropsRatio(domain));
    current = 0.25f;
    Assert.Equal(0.25f, ExRccSettings.BrokenDropsRatio(domain));
  }

  #endregion

  #region Allotment per ingredient

  private static Site Refractory(bool anyOfFirst = false, bool client = false) {
    var world = new TestWorld();
    foreach (string tier in new[] { "tier1", "tier2" })
      world.RegisterItem($"game:refractorybrick-fired-{tier}").VariantStrict[
        "type"
      ] = tier;
    world.RegisterItem("game:burnedbrick-fire");
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:brickwork", 5002),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    ICoreAPI api = client ? world.ClientApi : world.Api;
    be.Initialize(api);
    var behavior = new ExRightClickConstructable(be);
    JObject properties = new Definitions.ConstructionStages()
      .Stage(_ => { })
      .Stage(s => {
        void Wildcard() =>
          s.Require(
            "game:refractorybrick-fired-*",
            13,
            storeWildCard: "type",
            allowedVariants: ["tier1", "tier2"],
            storeAs: "brick"
          );
        if (!anyOfFirst)
          Wildcard();
        s.RequireAnyOf(
          anyOfFirst
            ? ["game:refractorybrick-fired-tier*"]
            : ["game:burnedbrick-fire", "game:refractorybrick-fired-tier*"],
          8,
          storeAs: "fire"
        );
        if (anyOfFirst)
          Wildcard();
      })
      .Build();
    behavior.Initialize(api, new JsonObject(properties));
    TestPlayer payer = world.Player();
    payer.GameMode = EnumGameMode.Survival;
    return new Site(world, behavior, payer);
  }

  private const string Tier1 = "game:refractorybrick-fired-tier1";
  private const string Tier2 = "game:refractorybrick-fired-tier2";
  private const string Fire = "game:burnedbrick-fire";

  private static int Carried(Site site, string code) =>
    site
      .Payer.Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
      .Sum(s => s.StackSize);

  // Fails when payment walks slot by slot: the refractory left over is spent on the any-of and the fire
  // brick then reads as a second material.
  [Fact]
  public void A_leftover_of_one_bill_does_not_mix_the_next() {
    Site site = Refractory();
    Offer(site, $"{Tier1} 15", $"{Fire} 10");

    Assert.Equal(1, Interact(site));
    Assert.Equal(2, Carried(site, Tier1));
    Assert.Equal(2, Carried(site, Fire));
  }

  // Fails when the any-of does not put the brick no other ingredient accepts first.
  [Fact]
  public void An_any_of_spends_the_brick_no_other_bill_takes() {
    Site site = Refractory();
    Offer(site, $"{Tier1} 30", $"{Fire} 8");

    Assert.Equal(1, Interact(site));
    Assert.Equal(17, Carried(site, Tier1));
    Assert.Equal(0, Carried(site, Fire));
  }

  // Fails when a kind another ingredient accepts is barred from the any-of.
  [Fact]
  public void One_brick_pays_both_bills_when_it_is_all_there_is() {
    Site site = Refractory();
    Offer(site, $"{Tier1} 30");

    Assert.Equal(1, Interact(site));
    Assert.Equal(9, Carried(site, Tier1));
  }

  // Fails when the ingredients are paid in listed order: the any-of then takes the only tier that covers
  // the wildcard.
  [Fact]
  public void The_narrower_bill_is_paid_first() {
    Site site = Refractory(anyOfFirst: true);
    Offer(site, $"{Tier1} 13", $"{Tier2} 8");

    Assert.Equal(1, Interact(site));
    Assert.Equal(0, Held(site));
  }

  // Fails when the one-material check is dropped, so no line says the stage takes one material.
  [Fact]
  public void Two_kinds_that_only_together_cover_a_bill_are_refused_as_mixed() {
    Site site = Refractory(client: true);
    Offer(site, $"{Tier1} 13", $"{Fire} 4", $"{Tier2} 4");

    Assert.Equal(0, Interact(site));
    Assert.Equal(21, Held(site));
    site.World.ClientApi.Received(1)
      .TriggerIngameError(Arg.Any<object>(), "onematerial", Arg.Any<string>());
  }

  // Fails when two kinds are called mixed although together they do not cover the count, or the count
  // still needed is not what the fuller kind is short of.
  [Fact]
  public void Two_kinds_short_of_a_bill_together_are_missing_not_mixed() {
    Site site = Refractory();
    Offer(site, $"{Tier1} 5", $"{Tier2} 3");
    var bill = new ExConstructionIngredient {
      Type = EnumItemClass.Item,
      Code = new AssetLocation("game:refractorybrick-fired-*"),
      Quantity = 13,
      StoreWildCard = "type",
    };
    bill.Resolve(site.World.World, "test");

    ConstructionPayment.Allotment allotment = ConstructionPayment.Allot(
      [bill],
      site.Payer.Hotbar
    );

    Assert.Null(allotment.Mixed);
    Assert.Equal((0, 8), allotment.Short);
    Assert.Empty(allotment.Takes);
  }

  #endregion

  #region One material per stage

  private sealed record Site(
    TestWorld World,
    ExRightClickConstructable Behavior,
    TestPlayer Payer
  );

  // Stage 1 takes two plates and a rod, each storing metal; stage 2 asks for nothing; stage 3 takes
  // a rod of the stored metal.
  private static Site Metalwork(
    EnumGameMode mode = EnumGameMode.Survival,
    bool ctrl = false
  ) {
    var world = new TestWorld();
    foreach (string metal in new[] { "iron", "steel" })
      foreach (string part in new[] { "metalplate", "rod" })
        world.RegisterItem($"game:{part}-{metal}").VariantStrict["metal"] = metal;
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:metalwork", 5001),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    JObject properties = new Definitions.ConstructionStages()
      .Stage(_ => { })
      .Stage(s => s.RequireMetalPlate("stub", 2).RequireMetalRod("stub", 1))
      .Stage(s => s.AddElements("Frame"))
      .Stage(s => s.RequireMetalRod("stub", 1))
      .Build();
    behavior.Initialize(world.Api, new JsonObject(properties));
    TestPlayer payer = world.Player();
    payer.GameMode = mode;
    payer.CtrlHeld = ctrl;
    return new Site(world, behavior, payer);
  }

  private static void Offer(Site site, params string[] stacks) {
    for (int i = 0; i < site.Payer.Hotbar.Count; i++)
      site.Payer.Hotbar[i].Itemstack =
        i < stacks.Length
          ? new ItemStack(
            site.World.GetItem(new AssetLocation(stacks[i].Split(' ')[0])),
            int.Parse(stacks[i].Split(' ')[1])
          )
          : null;
  }

  /// <summary>Right-clicks the construction and returns its completed stage.</summary>
  private static int Interact(Site site) {
    EnumHandling handling = EnumHandling.PassThrough;
    site.Behavior.OnBlockInteractStart(
      site.World.World,
      site.Payer.Player,
      new BlockSelection { Position = new BlockPos(0, 0, 0, 0) },
      ref handling
    );
    return (int)
      ReflectionHelpers.GetField(Rcc(site.Behavior), "CurrentCompletedStage")!;
  }

  private static object Rcc(ExRightClickConstructable behavior) =>
    ReflectionHelpers.GetField(behavior, "rcc")!;

  private static string? StoredMetal(ExRightClickConstructable behavior) =>
    (
      (Dictionary<string, string>)
        ReflectionHelpers.GetField(Rcc(behavior), "StoredWildCards")!
    ).GetValueOrDefault("metal");

  private static int Held(Site site) => site.Payer.Hotbar.Sum(s => s.StackSize);

  // Fails when the constructable admits a stored key in two variants inside the stage that stores
  // it: the plates are then taken as steel and iron.
  [Fact]
  public void A_stage_refuses_one_ingredient_paid_in_two_metals() {
    Site site = Metalwork();
    Offer(
      site,
      "game:metalplate-steel 1",
      "game:metalplate-iron 1",
      "game:rod-iron 1"
    );

    Assert.Equal(0, Interact(site));
    Assert.Equal(3, Held(site));
    Assert.Null(StoredMetal(site.Behavior));
  }

  // Fails when the constructable admits a stored key in two variants inside the stage that stores
  // it: the plates are then taken as iron and the rod as steel.
  [Fact]
  public void A_stage_refuses_two_ingredients_paid_in_two_metals() {
    Site site = Metalwork();
    Offer(site, "game:metalplate-iron 2", "game:rod-steel 1");

    Assert.Equal(0, Interact(site));
    Assert.Equal(3, Held(site));
  }

  // Fails when a click refused over two metals answers false and so goes on to what is held.
  [Fact]
  public void A_click_refused_over_two_metals_is_still_taken() {
    Site site = Metalwork();
    Offer(site, "game:metalplate-iron 2", "game:rod-steel 1");
    EnumHandling handling = EnumHandling.PassThrough;

    Assert.True(
      site.Behavior.OnBlockInteractStart(
        site.World.World,
        site.Payer.Player,
        new BlockSelection { Position = new BlockPos(0, 0, 0, 0) },
        ref handling
      )
    );
    Assert.Equal(3, Held(site));
  }

  // Fails when a second slot of the metal already taken counts as a second metal.
  [Fact]
  public void A_stage_paid_in_one_metal_takes_it_and_stores_it() {
    Site site = Metalwork();
    Offer(
      site,
      "game:metalplate-iron 1",
      "game:metalplate-iron 1",
      "game:rod-iron 1"
    );

    Assert.Equal(1, Interact(site));
    Assert.Equal(0, Held(site));
    Assert.Equal("iron", StoredMetal(site.Behavior));
  }

  // Fails when a stage short of one ingredient takes the others or builds: the plates are then
  // gone from the hotbar with the stage at 1.
  [Fact]
  public void A_short_payment_takes_nothing() {
    Site site = Metalwork();
    Offer(site, "game:metalplate-iron 2");

    Assert.Equal(0, Interact(site));
    Assert.Equal(2, Held(site));
    Assert.Null(StoredMetal(site.Behavior));
  }

  // Fails when a creative player without Ctrl is let through as one holding it.
  [Fact]
  public void A_creative_player_without_ctrl_is_refused_two_metals() {
    Site site = Metalwork(EnumGameMode.Creative);
    Offer(site, "game:metalplate-iron 2", "game:rod-steel 1");

    Assert.Equal(0, Interact(site));
    Assert.Equal(3, Held(site));
  }

  // Fails when a creative player holding Ctrl is refused: the game charges that player nothing.
  [Fact]
  public void A_creative_player_holding_ctrl_builds_without_paying() {
    Site site = Metalwork(EnumGameMode.Creative, ctrl: true);
    Offer(site, "game:metalplate-iron 2", "game:rod-steel 1");

    Assert.Equal(1, Interact(site));
    Assert.Equal(3, Held(site));
    Assert.Equal("iron", StoredMetal(site.Behavior));
  }

  // Fails when a stage asking for nothing is read for ingredients: its null list throws.
  [Fact]
  public void A_stage_asking_for_nothing_is_built_whatever_the_hotbar_holds() {
    Site site = Metalwork();
    Offer(site, "game:metalplate-iron 2", "game:rod-iron 1");
    Assert.Equal(1, Interact(site));
    Offer(site, "game:metalplate-iron 1", "game:metalplate-steel 1");

    Assert.Equal(2, Interact(site));
  }

  // Fails when a complete construction reads the stage past its last: the index is out of range.
  [Fact]
  public void A_complete_construction_takes_nothing_more() {
    Site site = Metalwork();
    Offer(site, "game:metalplate-iron 2", "game:rod-iron 1");
    Interact(site);
    Interact(site);
    Offer(site, "game:rod-iron 1");
    Assert.Equal(3, Interact(site));
    Offer(site, "game:rod-iron 1");

    Assert.Equal(3, Interact(site));
    Assert.Equal(1, Held(site));
  }

  #endregion

  #region A wildcard with no allowed variants

  private static Site Sandwork(
    string[]? allowed = null,
    string? stores = "rock",
    EnumGameMode mode = EnumGameMode.Survival
  ) {
    var world = new TestWorld();
    world.RegisterItem("game:sand-granite").VariantStrict["rock"] = "granite";
    Item layered = world.RegisterItem("game:sand-granite-3");
    layered.VariantStrict["rock"] = "granite";
    layered.VariantStrict["layer"] = "3";
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:sandwork", 5004),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    JObject properties = new Definitions.ConstructionStages()
      .Stage(_ => { })
      .Stage(s =>
        s.Require(
          "game:sand-*",
          1,
          storeWildCard: stores,
          allowedVariants: allowed
        )
      )
      .Build();
    behavior.Initialize(world.Api, new JsonObject(properties));
    TestPlayer payer = world.Player();
    payer.GameMode = mode;
    payer.CtrlHeld = mode == EnumGameMode.Creative;
    return new Site(world, behavior, payer);
  }

  // Fails when the stored wildcard takes a code that goes on past the variant.
  [Fact]
  public void A_stored_wildcard_refuses_a_code_past_the_variant() {
    Site site = Sandwork();
    Offer(site, "game:sand-granite-3 1");

    Assert.Equal(0, Interact(site));
    Assert.Equal(1, Held(site));

    Offer(site, "game:sand-granite 1");
    Assert.Equal(1, Interact(site));
  }

  // Fails when a wildcard storing nothing, or one whose allowed variants name the longer value, is
  // cut at the variant.
  [Theory]
  [InlineData(null, null)]
  [InlineData("rock", "granite-3")]
  public void Only_a_stored_wildcard_with_no_list_stops_at_the_variant(
    string? stores,
    string? allowed
  ) {
    Site site = Sandwork(allowed == null ? null : [allowed], stores);
    Offer(site, "game:sand-granite-3 1");

    Assert.Equal(1, Interact(site));
  }

  // Fails when the hint of a wildcard is kept without what it stores: the one asked second then shows the first's stacks.
  [Fact]
  public void The_hints_of_a_storing_and_a_plain_wildcard_are_kept_apart() {
    var world = new TestWorld();
    world.RegisterItem("game:sand-granite").VariantStrict["rock"] = "granite";
    world.RegisterItem("game:sand-granite-3").VariantStrict["rock"] = "granite";
    ExConstructionIngredient Sand(string? stores) =>
      new() {
        Type = EnumItemClass.Item,
        Code = new AssetLocation("game:sand-*"),
        MatchingType = EnumRecipeMatchType.Wildcard,
        StoreWildCard = stores,
      };

    Assert.Single(ConstructionHints.Matching(world.World, Sand("rock")));
    Assert.Equal(2, ConstructionHints.Matching(world.World, Sand(null)).Length);
  }

  // Fails when a creative player's free stage stores no rock for a wildcard with no list.
  [Fact]
  public void A_creative_payment_stores_the_variant_of_a_loaded_match() {
    Site site = Sandwork(mode: EnumGameMode.Creative);
    Offer(site, "game:sand-granite 1");

    Assert.Equal(1, Interact(site));
    Assert.Equal(1, Held(site));
    Assert.Equal(
      "granite",
      (
        (Dictionary<string, string>)
          ReflectionHelpers.GetField(Rcc(site.Behavior), "StoredWildCards")!
      )["rock"]
    );
  }

  // Fails when Skipping writes nothing, or writes to another ingredient than the last.
  [Fact]
  public void Skipping_narrows_the_ingredient_last_required() {
    JObject properties = new Definitions.ConstructionStages()
      .Stage(s =>
        s.Require("game:stone-*", 1)
          .Require("game:sand-*", 1)
          .Skipping("halite", "tuff")
      )
      .Build();
    var stacks = (JArray)properties["stages"]![0]!["requireStacks"]!;

    Assert.Null(stacks[0]["skipVariants"]);
    Assert.Equal(
      ["halite", "tuff"],
      stacks[1]["skipVariants"]!.Select(v => (string?)v)
    );
  }

  // Fails when Skipping before any Require passes silently.
  [Fact]
  public void Skipping_before_a_require_throws() {
    Assert.Throws<InvalidOperationException>(() =>
      new Definitions.ConstructionStages().Stage(s => s.Skipping("halite"))
    );
  }

  #endregion

  #region Save data, sound and drops

  // Fails when the behaviour reads other keys than the ones the game's construction writes: the
  // stage and the stored metal are then lost.
  [Fact]
  public void A_tree_written_by_the_games_construction_loads_at_its_stage() {
    Site site = Metalwork();
    var tree = new TreeAttribute();
    var vanilla = new RightClickConstruction { CurrentCompletedStage = 2 };
    vanilla.StoredWildCards["metal"] = "iron";
    vanilla.ToTreeAttributes(tree);

    site.Behavior.FromTreeAttributes(tree, site.World.World);

    Assert.Equal(2, site.Behavior.CurrentCompletedStage);
    Assert.Equal("iron", StoredMetal(site.Behavior));
  }

  // Fails when LateInit leaves a saved stage past the table's end: the chunk load reads the tree
  // before Initialize, which then throws drawing a stage that is not there, and so does the save.
  [Fact]
  public void A_saved_stage_past_the_last_loads_as_built_and_saves() {
    var world = new TestWorld();
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:shortened", 5003),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    var saved = new TreeAttribute();
    saved.SetInt("currentStage", 9);

    behavior.FromTreeAttributes(saved, world.World);
    behavior.Initialize(
      world.Api,
      new JsonObject(
        new Definitions.ConstructionStages()
          .Stage(_ => { })
          .Stage(s => s.AddElements("Frame"))
          .Stage(s => s.AddElements("Rim"))
          .Build()
      )
    );
    var tree = new TreeAttribute();
    behavior.ToTreeAttributes(tree);

    Assert.Equal(2, behavior.CurrentCompletedStage);
    Assert.True(behavior.IsComplete);
    Assert.Equal(
      ["Frame/*", "Rim/*"],
      behavior.shape.SelectiveElements!.Order()
    );
    Assert.Equal(2, tree.GetInt("currentStage", -1));
    world.Log.Expect(
      EnumLogType.Warning,
      "saved stage 9 is past the last stage 2"
    );
  }

  // Fails when FromTreeAttributes keeps a stage outside the bound table: 9 then throws on the save,
  // and -1 reads as no stage at all.
  [Theory]
  [InlineData(9, 3)]
  [InlineData(-1, 0)]
  public void A_tree_read_after_Initialize_keeps_the_stage_inside_the_table(
    int stored,
    int read
  ) {
    Site site = Metalwork();
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", stored);

    site.Behavior.FromTreeAttributes(tree, site.World.World);
    var saved = new TreeAttribute();
    site.Behavior.ToTreeAttributes(saved);

    Assert.Equal(read, site.Behavior.CurrentCompletedStage);
    Assert.Equal(read, saved.GetInt("currentStage", -2));
    if (stored > read)
      site.World.Log.Expect(EnumLogType.Warning, "past the last stage");
  }

  private static JsonObject Named(params string[] names) {
    var stages = new Definitions.ConstructionStages();
    foreach (string name in names)
      stages.Stage(name, s => s.AddElements(name));
    return new JsonObject(stages.Build());
  }

  // A behaviour that read `tree` before or after binding stages of `names`, and what it saves then.
  private static (int Stage, TreeAttribute Saved) Load(
    TreeAttribute tree,
    bool readFirst,
    params string[] names
  ) {
    var world = new TestWorld();
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:renumbered", 5004),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    if (readFirst)
      behavior.FromTreeAttributes(tree, world.World);
    behavior.Initialize(world.Api, Named(names));
    if (!readFirst)
      behavior.FromTreeAttributes(tree, world.World);
    var saved = new TreeAttribute();
    behavior.ToTreeAttributes(saved);
    return (behavior.CurrentCompletedStage, saved);
  }

  private static TreeAttribute Stored(int stage, string? name) {
    var tree = new TreeAttribute();
    tree.SetInt("currentStage", stage);
    if (name != null)
      tree.SetString("currentStageName", name);
    return tree;
  }

  // Fails when the index is taken before the name, or the name is dropped before the table is bound.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_stage_put_in_before_the_saved_one_keeps_the_machine_at_its_named_stage(
    bool readFirst
  ) {
    var (stage, saved) = Load(
      Stored(1, "wheel"),
      readFirst,
      "frame",
      "axle",
      "wheel"
    );

    Assert.Equal(2, stage);
    Assert.Equal(2, saved.GetInt("currentStage", -1));
    Assert.Equal("wheel", saved.GetString("currentStageName"));
  }

  // Fails when the save writes no name, or a tree brought to another cell is read by its index.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_tree_pasted_or_moved_by_a_schematic_keeps_the_named_stage(
    bool readFirst
  ) {
    var (_, original) = Load(Stored(1, "wheel"), false, "frame", "wheel");
    TreeAttribute carried = TreeAttribute.CreateFromBytes(original.ToBytes());

    var (stage, saved) = Load(carried, readFirst, "frame", "axle", "wheel");

    Assert.Equal(2, stage);
    Assert.Equal("wheel", saved.GetString("currentStageName"));
  }

  // Fails when the name is not written, or a missing or unknown one does not fall to the index.
  [Theory]
  [InlineData(true, null)]
  [InlineData(false, null)]
  [InlineData(true, "gone")]
  [InlineData(false, "gone")]
  public void A_save_with_no_name_of_a_stage_reads_the_index(
    bool readFirst,
    string? name
  ) {
    var (stage, saved) = Load(
      Stored(1, name),
      readFirst,
      "frame",
      "axle",
      "wheel"
    );

    Assert.Equal(1, stage);
    Assert.Equal("axle", saved.GetString("currentStageName"));
  }

  // Fails when a resolved name is kept, so binding the table again takes the machine back to it.
  [Fact]
  public void Binding_the_table_again_keeps_the_stage_built_since_the_load() {
    var world = new TestWorld();
    var construction = new ExRightClickConstruction();
    ExConstructionStage[] stages =
    [
      new() { Name = "frame" },
      new() { Name = "axle" },
    ];
    construction.FromTreeAttributes(Stored(0, "frame"));
    construction.LateInit(stages, world.Api, "test");
    construction.CurrentCompletedStage = 1;

    construction.LateInit(stages, world.Api, "test");

    Assert.Equal(1, construction.CurrentCompletedStage);
  }

  // Fails when a save made before the table is bound loses the name it read.
  [Fact]
  public void A_save_before_Initialize_keeps_the_name_it_read() {
    var world = new TestWorld();
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:unbound", 5005),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    behavior.FromTreeAttributes(Stored(1, "wheel"), world.World);
    var saved = new TreeAttribute();

    behavior.ToTreeAttributes(saved);

    Assert.Equal("wheel", saved.GetString("currentStageName"));
    Assert.Equal(1, saved.GetInt("currentStage", -1));
  }

  // Fails when the behaviour writes other keys than the ones the game's construction reads.
  [Fact]
  public void The_tree_the_behaviour_writes_holds_the_games_keys() {
    Site site = Metalwork();
    ReflectionHelpers.SetField(Rcc(site.Behavior), "CurrentCompletedStage", 2);
    (
      (Dictionary<string, string>)
        ReflectionHelpers.GetField(Rcc(site.Behavior), "StoredWildCards")!
    )["metal"] = "steel";
    var tree = new TreeAttribute();

    site.Behavior.ToTreeAttributes(tree);

    Assert.Equal(2, tree.GetInt("currentStage", -1));
    Assert.Equal(
      "steel",
      tree.GetTreeAttribute("wildcards")?.GetString("metal")
    );
  }

  // A stub block entity at (3, 4, 5) whose second stage takes two planks, paid by a survival player
  // holding one in each of two slots; returns the player after the payment.
  internal static TestPlayer PayPlanks(TestWorld world) {
    var plank = TestBlocks.Configure(new Block(), "game:plank-oak", 6001);
    plank.Sounds = new BlockSounds();
    plank.Sounds.Place = new SoundAttributes(
      new AssetLocation("game:sounds/block/planks"),
      true
    );
    ReflectionHelpers.SetField(plank, "api", world.Api);
    world.Register(plank);
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:planked", 6002),
      Pos = new BlockPos(3, 4, 5, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    behavior.Initialize(
      world.Api,
      new JsonObject(
        new Definitions.ConstructionStages()
          .Stage(_ => { })
          .Stage(s => s.Require("game:plank-oak", 2, type: "block"))
          .Build()
      )
    );
    TestPlayer payer = world.Player();
    payer.GameMode = EnumGameMode.Survival;
    payer.Hotbar[0].Itemstack = new ItemStack(plank, 1);
    payer.Hotbar[1].Itemstack = new ItemStack(plank, 1);
    world.World.ClearReceivedCalls();

    EnumHandling handling = EnumHandling.PassThrough;
    behavior.OnBlockInteractStart(
      world.World,
      payer.Player,
      new BlockSelection { Position = be.Pos },
      ref handling
    );

    Assert.Equal(1, behavior.CurrentCompletedStage);
    return payer;
  }

  // Fails when the payment plays nothing, or plays the sound once per slot paid from: a stage paid
  // with a block from two slots plays that block's place sound once.
  [Fact]
  public void A_stage_paid_with_a_block_plays_its_place_sound_once_at_the_block() {
    var world = new TestWorld();
    TestPlayer payer = PayPlanks(world);

    world
      .World.Received(1)
      .PlaySoundAt(
        Arg.Is<AssetLocation>(l => l.ToString() == "game:sounds/block/planks"),
        3.5,
        4.5,
        5.5,
        payer.Player,
        Arg.Any<bool>(),
        Arg.Any<float>(),
        Arg.Any<float>()
      );
  }

  // Fails when the sound lookup edits the ground storable's PlaceRemoveSound in place: it then gains
  // the sounds/ prefix. Removing the Clone before the prefix call turns it red.
  [Fact]
  public void The_place_sound_lookup_leaves_the_storables_location_as_it_was() {
    var item = new Item { Code = new AssetLocation("test:crate") };
    var storable = new CollectibleBehaviorGroundStorable(item);
    storable.Initialize(
      new JsonObject(JToken.Parse("{ \"placeRemoveSound\": \"player/build\" }"))
    );
    item.CollectibleBehaviors = [storable];

    var sound = (AssetLocation?)
      typeof(ExRightClickConstruction)
        .GetMethod("PlaceSound", BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, [new ItemStack(item, 1)]);

    Assert.Equal("test:sounds/player/build", sound!.ToString());
    Assert.Equal(
      "test:player/build",
      storable.StorageProps.PlaceRemoveSound.ToString()
    );
  }

  // Fails when GetConstructionDrops loses NoInlining: ppex patches it by name.
  [Fact]
  public void GetConstructionDrops_is_not_inlined() {
    Assert.True(
      typeof(ExRightClickConstructable)
        .GetMethod(nameof(ExRightClickConstructable.GetConstructionDrops))!
        .MethodImplementationFlags.HasFlag(MethodImplAttributes.NoInlining)
    );
  }

  // Fails when ExRightClickConstruction.GetDrops loses NoInlining: ppex patches it by name.
  [Fact]
  public void The_construction_GetDrops_is_not_inlined() {
    Assert.True(
      typeof(ExRightClickConstruction)
        .GetMethod(nameof(ExRightClickConstruction.GetDrops))!
        .MethodImplementationFlags.HasFlag(MethodImplAttributes.NoInlining)
    );
  }

  private static ExRightClickConstruction SandConstruction(TestWorld world) {
    var construction = new ExRightClickConstruction {
      CurrentCompletedStage = 1,
    };
    construction.LateInit(
      [
        new ExConstructionStage(),
        new ExConstructionStage
        {
          RequireStacks =
          [
            new ExConstructionIngredient
            {
              Type = EnumItemClass.Item,
              Code = new AssetLocation("game:sand-*"),
              Quantity = 3,
              StoreWildCard = "rock",
            },
          ],
        },
      ],
      world.Api,
      "stub:sandbed"
    );
    return construction;
  }

  // Fails when GetDrops indexes StoredWildCards again: a stage built without payment throws.
  [Fact]
  public void GetDrops_leaves_out_an_ingredient_whose_wildcard_was_never_stored() {
    var world = new TestWorld();
    world.RegisterItem("game:sand-andesite");
    ExRightClickConstruction construction = SandConstruction(world);

    ItemStack[] drops = construction.GetDrops(1f, new System.Random(1));

    Assert.Empty(drops);
  }

  // Fails when GetDrops reads the stack of a wildcard ingredient that stores no variant: a stage paid by any
  // of a family throws on a break.
  [Fact]
  public void GetDrops_leaves_out_a_wildcard_ingredient_that_stores_nothing() {
    var world = new TestWorld();
    world.RegisterItem("game:sand-andesite");
    ExRightClickConstruction construction = SandConstruction(world);
    construction.Stages[1].RequireStacks![0].StoreWildCard = null;

    ItemStack[] drops = construction.GetDrops(1f, new System.Random(1));

    Assert.Empty(drops);
  }

  // Fails when a finished stage reads the stack of a wildcard return that stores no variant.
  [Fact]
  public void OnInteract_leaves_out_a_wildcard_return_that_stores_nothing() {
    var world = new TestWorld();
    world.RegisterItem("game:sand-andesite");
    var construction = new ExRightClickConstruction();
    construction.LateInit(
      [
        new ExConstructionStage(),
        new ExConstructionStage
        {
          ReturnStacks =
          [
            new ExConstructionIngredient
            {
              Type = EnumItemClass.Item,
              Code = new AssetLocation("game:sand-*"),
              Quantity = 3,
            },
          ],
        },
      ],
      world.Api,
      "stub:sandbed"
    );
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;

    bool built = construction.OnInteract(
      player.Player.Entity,
      player.Hotbar[0]
    );

    Assert.True(built);
    Assert.All(player.Hotbar, slot => Assert.Null(slot.Itemstack));
  }

  [Fact]
  public void GetDrops_fills_the_stored_wildcard() {
    var world = new TestWorld();
    world.RegisterItem("game:sand-andesite");
    ExRightClickConstruction construction = SandConstruction(world);
    construction.StoredWildCards["rock"] = "andesite";

    ItemStack[] drops = construction.GetDrops(1f, new System.Random(1));

    ItemStack drop = Assert.Single(drops);
    Assert.Equal("game:sand-andesite", drop.Collectible.Code.ToString());
    Assert.Equal(3, drop.StackSize);
  }

  #endregion

  #region Broken drops lost

  private static int blockIds = 6100;

  // A behavior over stage 0 plus one stage per (code, quantity), every stage built.
  private static ExRightClickConstructable Dismantled(
    TestWorld world,
    string domain,
    JObject? extra,
    params (string Code, int Quantity, string? Store)[] paid
  ) {
    var block = TestBlocks.Configure(
      new Block(),
      $"{domain}:rccblock",
      System.Threading.Interlocked.Increment(ref blockIds)
    );
    var be = new StubBlockEntity {
      Block = block,
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    var stages = new JArray { new JObject() };
    foreach (var (code, quantity, store) in paid) {
      var ingredient = new JObject {
        ["type"] = "item",
        ["code"] = code,
        ["quantity"] = quantity,
      };
      if (store != null)
        ingredient["storeWildCard"] = store;
      stages.Add(new JObject { ["requireStacks"] = new JArray { ingredient } });
    }
    var json = extra ?? new JObject();
    json["stages"] = stages;
    behavior.Initialize(world.Api, new JsonObject(json));
    var construction = (ExRightClickConstruction)
      ReflectionHelpers.GetField(behavior, "rcc")!;
    construction.CurrentCompletedStage = paid.Length;
    return behavior;
  }

  private static JObject Lost(params string[] codes) =>
    new() { ["brokenDropsLost"] = new JArray(codes) };

  private static int Total(ItemStack[] drops, string code) =>
    drops
      .Where(d => d.Collectible.Code.ToString() == code)
      .Sum(d => d.StackSize);

  // Fails when a listed stack is returned whole.
  [Fact]
  public void A_listed_brick_returns_at_the_ratio_and_never_more_than_paid() {
    var world = new TestWorld();
    world.RegisterItem("game:burnedbrick-fire");
    ExRightClickConstructable behavior = Dismantled(
      world,
      "lostbrick",
      Lost("game:burnedbrick-*"),
      ("game:burnedbrick-fire", 10, null)
    );

    int total = 0;
    for (int seed = 0; seed < 200; seed++) {
      int got = Total(
        behavior.GetConstructionDrops(0.5f, new Random(seed)),
        "game:burnedbrick-fire"
      );
      Assert.InRange(got, 0, 10);
      total += got;
    }

    Assert.True(total < 200 * 10);
  }

  // Fails when the ratio applies to every stack, as it did before the list.
  [Fact]
  public void An_unlisted_casting_returns_whole_at_any_ratio() {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron");
    world.RegisterItem("game:burnedbrick-fire");
    ExRightClickConstructable behavior = Dismantled(
      world,
      "lostcast",
      Lost("game:burnedbrick-*"),
      ("game:ingot-iron", 1, null)
    );

    for (int seed = 0; seed < 200; seed++)
      Assert.Equal(
        1,
        Total(
          behavior.GetConstructionDrops(0.1f, new Random(seed)),
          "game:ingot-iron"
        )
      );
  }

  // Fails when an empty registered or JSON list is read as no list.
  [Fact]
  public void An_empty_list_returns_every_stack_whole() {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron");
    world.RegisterItem("game:burnedbrick-fire");
    ExRightClickConstructable behavior = Dismantled(
      world,
      "lostempty",
      Lost(),
      ("game:ingot-iron", 3, null),
      ("game:burnedbrick-fire", 7, null)
    );

    for (int seed = 0; seed < 50; seed++) {
      ItemStack[] drops = behavior.GetConstructionDrops(0.5f, new Random(seed));
      Assert.Equal(3, Total(drops, "game:ingot-iron"));
      Assert.Equal(7, Total(drops, "game:burnedbrick-fire"));
    }
  }

  // Fails when the no-list branch goes through the list rule (every stack whole).
  [Fact]
  public void With_no_list_every_stack_returns_at_the_ratio() {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron");
    ExRightClickConstructable behavior = Dismantled(
      world,
      "lostnone",
      new JObject { ["brokenDropsRatio"] = 0.5f },
      ("game:ingot-iron", 10, null)
    );

    int total = 0;
    for (int seed = 0; seed < 200; seed++)
      total += Total(
        behavior.GetConstructionDrops(0.5f, new Random(seed)),
        "game:ingot-iron"
      );

    Assert.InRange(total, 200 * 10 * 0.5 - 150, 200 * 10 * 0.5 + 150);
  }

  // Fails when GetDrops gains a second overload: Harmony looks it up by name alone.
  [Fact]
  public void ExRightClickConstruction_has_one_GetDrops() {
    Assert.Single(
      typeof(ExRightClickConstruction)
        .GetMethods(
          BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.Public
            | BindingFlags.NonPublic
            | BindingFlags.DeclaredOnly
        )
        .Where(m => m.Name == nameof(ExRightClickConstruction.GetDrops))
    );
  }

  // Fails when a registered empty list is stored as null.
  [Fact]
  public void A_registered_empty_list_is_not_a_missing_one() {
    ExRccSettings.RegisterBrokenDropsLost("lostregempty", []);
    try {
      Assert.NotNull(ExRccSettings.BrokenDropsLost("lostregempty"));
      Assert.Empty(ExRccSettings.BrokenDropsLost("lostregempty")!);
      Assert.Null(ExRccSettings.BrokenDropsLost("lostregnever"));
    } finally {
      ExRccSettings.ResetForWorld();
    }
  }

  // Fails when GetWreckDrops loses NoInlining.
  [Fact]
  public void GetWreckDrops_is_not_inlined() {
    Assert.True(
      typeof(ExRightClickConstructable)
        .GetMethod(nameof(ExRightClickConstructable.GetWreckDrops))!
        .MethodImplementationFlags.HasFlag(MethodImplAttributes.NoInlining)
    );
  }

  // Fails when the brokenDropsLost JSON property is ignored.
  [Fact]
  public void A_list_given_only_in_JSON_is_honoured() {
    var world = new TestWorld();
    world.RegisterItem("game:burnedbrick-fire");
    ExRightClickConstructable behavior = Dismantled(
      world,
      "lostjson",
      Lost("game:burnedbrick-fire"),
      ("game:burnedbrick-fire", 10, null)
    );

    int total = 0;
    for (int seed = 0; seed < 50; seed++)
      total += Total(
        behavior.GetConstructionDrops(0.5f, new Random(seed)),
        "game:burnedbrick-fire"
      );

    Assert.True(total < 50 * 10);
  }

  // Fails when the registered and the JSON lists are merged.
  [Fact]
  public void A_registered_list_replaces_the_JSON_list() {
    var world = new TestWorld();
    world.RegisterItem("game:burnedbrick-fire");
    world.RegisterItem("game:mortar");
    ExRccSettings.RegisterBrokenDropsLost("lostboth", ["game:mortar"]);
    ExRightClickConstructable behavior = Dismantled(
      world,
      "lostboth",
      Lost("game:burnedbrick-fire"),
      ("game:burnedbrick-fire", 10, null),
      ("game:mortar", 10, null)
    );

    int bricks = 0;
    int mortar = 0;
    for (int seed = 0; seed < 50; seed++) {
      ItemStack[] drops = behavior.GetConstructionDrops(0.5f, new Random(seed));
      bricks += Total(drops, "game:burnedbrick-fire");
      mortar += Total(drops, "game:mortar");
    }

    Assert.Equal(50 * 10, bricks);
    Assert.True(mortar < 50 * 10);
  }

  // Fails when the match is made against the stage's wildcard instead of the paid code.
  [Fact]
  public void A_wildcard_stage_is_matched_by_the_paid_code() {
    var world = new TestWorld();
    world.RegisterItem("game:plank-oak");
    ExRightClickConstructable behavior = Dismantled(
      world,
      "lostplank",
      Lost("game:plank-oak"),
      ("game:plank-*", 10, "wood")
    );
    (
      (ExRightClickConstruction)ReflectionHelpers.GetField(behavior, "rcc")!
    ).StoredWildCards["wood"] = "oak";

    int total = 0;
    for (int seed = 0; seed < 50; seed++)
      total += Total(
        behavior.GetConstructionDrops(0.5f, new Random(seed)),
        "game:plank-oak"
      );

    Assert.True(total < 50 * 10);
    Assert.True(total > 0);
  }

  // Fails when GetWreckDrops routes through the list.
  [Fact]
  public void GetWreckDrops_returns_an_unlisted_casting_at_the_ratio() {
    var world = new TestWorld();
    world.RegisterItem("game:ingot-iron");
    ExRightClickConstructable behavior = Dismantled(
      world,
      "lostwreck",
      Lost("game:burnedbrick-*"),
      ("game:ingot-iron", 10, null)
    );

    int total = 0;
    for (int seed = 0; seed < 50; seed++)
      total += Total(
        behavior.GetWreckDrops(0.5f, new Random(seed)),
        "game:ingot-iron"
      );

    Assert.True(total < 50 * 10);
  }

  // Fails when the domain check is removed from RegisterBrokenDropsLost.
  [Fact]
  public void A_domainless_entry_throws_at_registration() {
    Assert.Throws<ArgumentException>(() =>
      ExRccSettings.RegisterBrokenDropsLost("lostdomainless", ["mortar"])
    );
    Assert.Null(ExRccSettings.BrokenDropsLost("lostdomainless"));
  }

  #endregion

  #region Stages that give materials back

  // Stage 1 takes four planks, storing wood when the code is a wildcard; stage 2 asks for nothing and
  // gives four planks back.
  private static Site Centring(string paidCode, string returnedCode) {
    var world = new TestWorld();
    foreach (string wood in new[] { "oak", "pine" })
      world.RegisterItem($"game:plank-{wood}").VariantStrict["wood"] = wood;
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:centring", 5002),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    JObject properties = new Definitions.ConstructionStages()
      .Stage(_ => { })
      .Stage(s =>
        s.Require(
          paidCode,
          4,
          storeWildCard: paidCode.Contains('*') ? "wood" : null
        )
      )
      .Stage(s => s.Returns(returnedCode, 4))
      .Build();
    behavior.Initialize(world.Api, new JsonObject(properties));
    TestPlayer payer = world.Player();
    payer.GameMode = EnumGameMode.Survival;
    return new Site(world, behavior, payer);
  }

  private static int Planks(Site site, string code) =>
    site
      .Payer.Hotbar.Where(s => s.Itemstack?.Collectible.Code.ToString() == code)
      .Sum(s => s.StackSize);

  // Fails when a built stage gives nothing back: the hotbar holds no plank after the second stage.
  [Fact]
  public void ReturningStage_GivesPlanks() {
    Site site = Centring("game:plank-oak", "game:plank-oak");
    Offer(site, "game:plank-oak 4");
    Assert.Equal(1, Interact(site));
    Assert.Equal(0, Planks(site, "game:plank-oak"));

    Assert.Equal(2, Interact(site));

    Assert.Equal(4, Planks(site, "game:plank-oak"));
  }

  // Fails when the drops are not netted against what a built stage gave back: the broken block
  // scatters the four planks it paid though the player holds them again.
  [Fact]
  public void Break_AfterReturn_DropsNoPlanks() {
    Site site = Centring("game:plank-oak", "game:plank-oak");
    Offer(site, "game:plank-oak 4");
    Interact(site);
    Assert.Equal(
      4,
      Total(
        site.Behavior.GetConstructionDrops(1f, new Random(1)),
        "game:plank-oak"
      )
    );
    Interact(site);

    ItemStack[] drops = site.Behavior.GetConstructionDrops(1f, new Random(1));

    Assert.Equal(0, Total(drops, "game:plank-oak"));
  }

  // Fails when a returned code is not filled from the stored wildcards: pine paid, so oak planks or
  // none would be given.
  [Fact]
  public void Return_FillsStoredWildcard() {
    Site site = Centring("game:plank-*", "game:plank-{wood}");
    Offer(site, "game:plank-pine 4");
    Interact(site);

    Assert.Equal(2, Interact(site));

    Assert.Equal(4, Planks(site, "game:plank-pine"));
    Assert.Equal(0, Planks(site, "game:plank-oak"));
  }

  // Stage 1 takes four fire or red bricks, read from the type group and stored as brick; stage 2
  // returns four bricks of the stored colour.
  private static Site Brickwork(
    EnumGameMode mode = EnumGameMode.Survival,
    bool ctrl = false
  ) {
    var world = new TestWorld();
    foreach (string brick in new[] { "fire", "red" })
      world.RegisterItem($"game:burnedbrick-{brick}").VariantStrict["type"] =
        brick;
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:storeas", 5003),
      Pos = new BlockPos(0, 0, 0, 0),
    };
    be.Initialize(world.Api);
    var behavior = new ExRightClickConstructable(be);
    JObject properties = new Definitions.ConstructionStages()
      .Stage(_ => { })
      .Stage(s =>
        s.Require(
          "game:burnedbrick-*",
          4,
          storeWildCard: "type",
          allowedVariants: ["red", "fire"],
          storeAs: "brick"
        )
      )
      .Stage(s => s.Returns("game:burnedbrick-{brick}", 4))
      .Build();
    behavior.Initialize(world.Api, new JsonObject(properties));
    TestPlayer payer = world.Player();
    payer.GameMode = mode;
    payer.CtrlHeld = ctrl;
    return new Site(world, behavior, payer);
  }

  private static Dictionary<string, string> Stored(
    ExRightClickConstructable behavior
  ) =>
    (Dictionary<string, string>)
      ReflectionHelpers.GetField(Rcc(behavior), "StoredWildCards")!;

  // Fails when the paid variant is stored under storeWildCard instead of storeAs: "brick" is never
  // stored, so the returned {brick} is not filled and no fire brick comes back.
  [Fact]
  public void StoreAs_StoresTheVariantUnderItsOwnKey() {
    Site site = Brickwork();
    Offer(site, "game:burnedbrick-fire 4");
    Interact(site);

    Assert.Equal(2, Interact(site));

    Assert.Equal(4, Planks(site, "game:burnedbrick-fire"));
    Assert.Equal(0, Planks(site, "game:burnedbrick-red"));
  }

  // Fails when the one-material rule reads the stack's variant under the stored key: "brick" is no
  // variant group of a brick, so two colours are taken.
  [Fact]
  public void StoreAs_RefusesTwoVariantsOfTheGroupItReads() {
    Site site = Brickwork();
    Offer(site, "game:burnedbrick-fire 2", "game:burnedbrick-red 2");

    Assert.Equal(0, Interact(site));
    Assert.Equal(4, Held(site));
    Assert.Empty(Stored(site.Behavior));
  }

  // Fails when a creative Ctrl build seeds the first allowed variant under storeWildCard instead of
  // storeAs: "type" is stored and "brick" is not.
  [Fact]
  public void StoreAs_SeedsTheCreativeBuildUnderItsOwnKey() {
    Site site = Brickwork(EnumGameMode.Creative, ctrl: true);
    Offer(site, "game:burnedbrick-fire 1");

    Assert.Equal(1, Interact(site));

    Assert.Equal("red", Stored(site.Behavior)["brick"]);
    Assert.False(Stored(site.Behavior).ContainsKey("type"));
  }

  #endregion

  #region ConstructedAnimator.IsConstructed

  private static ExRightClickConstructable CompletedRcc(BlockEntity be) {
    var rcc = new ExRightClickConstructable(be);
    var construction = new ExRightClickConstruction {
      Stages = [new ExConstructionStage()],
      CurrentCompletedStage = 0,
    };
    ReflectionHelpers.SetField(rcc, "rcc", construction);
    return rcc;
  }

  [Fact]
  public void IsConstructed_is_false_before_a_behavior_is_resolved() {
    var animator = new ConstructedAnimator(new StubBlockEntity(), () => "key");

    Assert.False(animator.IsConstructed);
  }

  [Fact]
  public void IsConstructed_follows_the_resolved_behaviors_own_IsComplete() {
    var be = new StubBlockEntity {
      Block = TestBlocks.Configure(new Block(), "stub:rccblock2", 5000),
    };
    var animator = new ConstructedAnimator(be, () => "key");
    ReflectionHelpers.SetField(animator, "_rcc", CompletedRcc(be));

    Assert.True(animator.IsConstructed);
  }

  #endregion

  #region Entity in the way

  private sealed class StagedHost : Block, IFillerHost {
    public JsonObject? FillerOffsets => Attributes?["fillerOffsets"];
  }

  private const string Slab =
    """{ "x1": 0, "y1": 0, "z1": 0, "x2": 1, "y2": 0.25, "z2": 1 }""";

  private static readonly BlockPos Principal = new(6, 4, 5, 0);

  // Stage 1 takes a stick. The principal's own cell holds a slab from stage 0 and the filler cell east
  // of it holds a slab from stage ownFrom and fillerFrom.
  private static (
    TestWorld World,
    ExRightClickConstructable Behavior,
    TestPlayer Payer
  ) Staged(int ownFrom, int fillerFrom, bool client = false) {
    var world = new TestWorld();
    ItemStack stick = new(world.RegisterItem("game:stick"), 1);
    StagedHost block = TestBlocks.Configure(
      new StagedHost(),
      "stub:staged",
      6101
    );
    block.Attributes = new JsonObject(
      JObject.Parse(
        $$"""
        {
          "principalCell": { "collisionBox": {{Slab[
          ..^2
        ]}}, "stage": {{ownFrom}} } },
          "fillerOffsets": [
            { "x": 1, "y": 0, "z": 0, "collisionBox": {{Slab[
          ..^2
        ]}}, "stage": {{fillerFrom}} } }
          ]
        }
        """
      )
    );
    var be = new StubBlockEntity { Block = block, Pos = Principal };
    ICoreAPI api = client ? world.ClientApi : world.Api;
    be.Initialize(api);
    var behavior = new ExRightClickConstructable(be);
    behavior.Initialize(
      api,
      new JsonObject(
        new Definitions.ConstructionStages()
          .Stage(_ => { })
          .Stage(s => s.Require("game:stick", 1))
          .Build()
      )
    );
    TestPlayer payer = world.Player();
    payer.GameMode = EnumGameMode.Survival;
    payer.Hotbar[0].Itemstack = stick;
    return (world, behavior, payer);
  }

  private static void Stand(TestWorld world, int x, bool client = false) =>
    (client ? (IWorldAccessor)world.ClientApi.World : world.World)
      .GetIntersectingEntities(
        Arg.Any<BlockPos>(),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(call => call.ArgAt<BlockPos>(0).X == x ? new Entity[1] : []);

  private static bool Click(
    TestWorld world,
    ExRightClickConstructable behavior,
    TestPlayer payer
  ) {
    EnumHandling handling = EnumHandling.PassThrough;
    return behavior.OnBlockInteractStart(
      world.World,
      payer.Player,
      new BlockSelection { Position = Principal },
      ref handling
    );
  }

  // Fails when the intersection test is skipped, so a stage whose new filler box holds an entity is
  // paid.
  [Fact]
  public void A_stage_is_refused_when_an_entity_stands_in_a_new_filler_box() {
    (TestWorld world, ExRightClickConstructable behavior, TestPlayer payer) =
      Staged(0, 1);
    Stand(world, Principal.X + 1);

    bool answered = Click(world, behavior, payer);

    Assert.True(answered);
    Assert.Equal(0, behavior.CurrentCompletedStage);
    Assert.Equal(1, payer.Hotbar[0].StackSize);
  }

  // Fails when the principal's own cell is left out of the test.
  [Fact]
  public void A_stage_is_refused_when_an_entity_stands_in_a_new_principal_box() {
    (TestWorld world, ExRightClickConstructable behavior, TestPlayer payer) =
      Staged(1, 0);
    Stand(world, Principal.X);

    Assert.True(Click(world, behavior, payer));
    Assert.Equal(0, behavior.CurrentCompletedStage);
    Assert.Equal(1, payer.Hotbar[0].StackSize);
  }

  // Fails when a box that already stood counts as new, so an entity beside a standing box blocks the
  // stage.
  [Fact]
  public void A_stage_is_paid_when_the_entity_stands_in_a_box_that_stood_before() {
    (TestWorld world, ExRightClickConstructable behavior, TestPlayer payer) =
      Staged(0, 0);
    Stand(world, Principal.X + 1);

    Click(world, behavior, payer);

    Assert.Equal(1, behavior.CurrentCompletedStage);
  }

  // Fails when a cell with no entity in it refuses, or the stage asks the world about another cell.
  [Fact]
  public void A_stage_is_paid_when_the_new_box_holds_no_entity() {
    (TestWorld world, ExRightClickConstructable behavior, TestPlayer payer) =
      Staged(0, 1);
    Stand(world, Principal.X + 5);

    Click(world, behavior, payer);

    Assert.Equal(1, behavior.CurrentCompletedStage);
    world
      .World.Received()
      .GetIntersectingEntities(
        Arg.Is<BlockPos>(p => p.X == Principal.X + 1 && p.Y == Principal.Y),
        Arg.Is<Cuboidf[]>(b => b.Length == 1 && b[0].Y2 == 0.25f),
        Arg.Any<ActionConsumable<Entity>>()
      );
  }

  // Fails when the refusal is not shown to a client player, or shows another message than vanilla's.
  [Fact]
  public void A_client_refused_over_an_entity_is_told_it_is_in_the_way() {
    (TestWorld world, ExRightClickConstructable behavior, TestPlayer payer) =
      Staged(0, 1, client: true);
    var clientPlayer = Substitute.For<IClientPlayer>();
    clientPlayer.PlayerUID.Returns("test");
    world.AddPlayer("test", clientPlayer);
    Stand(world, Principal.X + 1, client: true);

    Assert.True(Click(world, behavior, payer));
    Assert.Equal(0, behavior.CurrentCompletedStage);

    world
      .ClientApi.Received(1)
      .TriggerIngameError(
        Arg.Any<object>(),
        "entityintersecting",
        Arg.Any<string>()
      );
  }

  // Fails when the filter handed to the world admits an entity that cannot be interacted with, such as a
  // dropped item, which vanilla lets a block be placed over.
  [Fact]
  public void A_stage_is_paid_when_only_a_dropped_item_lies_in_the_new_box() {
    (TestWorld world, ExRightClickConstructable behavior, TestPlayer payer) =
      Staged(0, 1);
    world
      .World.GetIntersectingEntities(
        Arg.Any<BlockPos>(),
        Arg.Any<Cuboidf[]>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(call => {
        Entity item = new EntityItem();
        return call.ArgAt<ActionConsumable<Entity>>(2)(item) ? [item] : [];
      });

    Click(world, behavior, payer);

    Assert.Equal(1, behavior.CurrentCompletedStage);
  }

  #endregion
}

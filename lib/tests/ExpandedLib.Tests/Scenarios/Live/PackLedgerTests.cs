using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.DevTools;
using ExpandedLib.Machines;
using ExpandedLib.Scenarios;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>What a live case draws from and gives to its pack.</summary>
public class PackLedgerTests {
  private static string Place(string beside = "") =>
    """{ "place": { "id": "a", "code": "game:stone", "at": [0, 0, 0] } """
    + beside
    + "}";

  private static LiveFixture Started(
    string steps,
    string pack,
    out ScenarioCase scenario
  ) {
    scenario = LiveFixture.Case(steps, "{ pack: " + pack + " }");
    var fixture = new LiveFixture();
    fixture.Context.Pack = SetupPack.Start(scenario.Model, _ => null);
    return fixture;
  }

  private static string Failure(LiveFixture fixture, ScenarioCase scenario) =>
    Assert.Throws<StepFailure>(() => fixture.Run(scenario.Model.Steps)).Message;

  /// <summary>Fails when a placed block is not drawn from the pack, so a case short of the block
  /// places it.</summary>
  [Fact]
  public void A_block_placed_short_of_the_pack_fails_at_its_step() {
    LiveFixture fixture = Started(
      "[" + Place() + "]",
      """{ scope: "all", gathered: { "game:flint": 1 } }""",
      out ScenarioCase scenario
    );

    Assert.Equal(
      "the pack holds 0 of game:stone; the step takes 1.",
      Failure(fixture, scenario)
    );
  }

  /// <summary>Fails when the <c>draws</c> of a step are not taken before it runs, so a step short of
  /// them runs.</summary>
  [Fact]
  public void A_step_whose_draws_exceed_the_pack_fails_at_its_step() {
    LiveFixture fixture = Started(
      "[" + Place(""", "draws": { "game:stick": 2 } """) + "]",
      """{ scope: "stacks", gathered: { "game:stick": 1 } }""",
      out ScenarioCase scenario
    );

    Assert.Equal(
      "the pack holds 1 of game:stick; the step takes 2.",
      Failure(fixture, scenario)
    );
  }

  /// <summary>Fails when the <c>gives</c> of a step are not handed to the pack, so the stack it
  /// declares is missing at the end.</summary>
  [Fact]
  public void The_gives_of_a_step_reach_the_pack_by_the_end_of_the_case() {
    LiveFixture fixture = Started(
      "[" + Place(""", "gives": { "game:stick": 3 } """) + "]",
      """{ scope: "stacks", gathered: {}, ends: { stacks: { "game:stick": 3 } } }""",
      out ScenarioCase scenario
    );

    fixture.Run(scenario.Model.Steps);

    PackLedger.Finish(fixture.Context, false);
  }

  /// <summary>Fails when the end check is skipped for a case that is not a failing variant, so an
  /// unmet <c>ends</c> stack passes, or when it is applied to a failing variant, so it fails its
  /// own end.</summary>
  [Fact]
  public void A_failing_variant_skips_the_ends_check_and_any_other_case_keeps_it() {
    LiveFixture fixture = Started(
      "[" + Place() + "]",
      """{ scope: "stacks", gathered: {}, ends: { stacks: { "game:stick": 3 } } }""",
      out ScenarioCase scenario
    );

    fixture.Run(scenario.Model.Steps);

    PackLedger.Finish(fixture.Context, true);
    Assert.Equal(
      "the stage ends with 0 of game:stick; it declares 3.",
      Assert
        .Throws<StepFailure>(() => PackLedger.Finish(fixture.Context, false))
        .Message
    );
  }

  /// <summary>Fails when an ingredient the pack holds in one variant is laid as the first loaded
  /// variant, so a craft draws a plank the pack does not have.</summary>
  [Fact]
  public void A_wildcard_ingredient_is_laid_as_the_variant_the_pack_holds() {
    LiveFixture fixture = Started(
      "[" + Place() + "]",
      """{ scope: "all", gathered: { "game:plank-pine": 2 } }""",
      out _
    );
    fixture.Test.RegisterItem("game:plank-oak");
    fixture.Test.RegisterItem("game:plank-pine");
    var ingredient = new CraftingRecipeIngredient {
      Code = new AssetLocation("game:plank-*"),
      Type = EnumItemClass.Item,
      Quantity = 2,
    };
    ingredient.Resolve(fixture.Test.World, "test");
    var input = new CraftInput(0, "plank", ingredient);

    ItemStack laid = PackLedger.Laid(fixture.Context, input, null);

    Assert.Equal("game:plank-pine", laid.Collectible.Code.ToString());
    Assert.Equal(2, laid.StackSize);
  }

  /// <summary>Fails when the live craft takes the first recipe whatever the pack holds (mutant:
  /// <c>PickOrder</c> answers <c>makes[0]</c>).</summary>
  [Fact]
  public void The_live_craft_takes_the_first_recipe_the_pack_can_pay() {
    LiveFixture fixture = Started(
      "[" + Place() + "]",
      """{ scope: "all", gathered: { "game:stick": 1 } }""",
      out _
    );
    ItemStack product = new(fixture.Test.RegisterItem("game:club"));
    CraftOrder Order(string code) {
      fixture.Test.RegisterItem(code);
      var ingredient = new CraftingRecipeIngredient {
        Code = new AssetLocation(code),
        Type = EnumItemClass.Item,
        Quantity = 1,
      };
      ingredient.Resolve(fixture.Test.World, "test");
      return new CraftOrder(
        "game:club",
        [new CraftInput(0, "wood", ingredient)],
        null,
        null,
        [],
        product,
        null
      );
    }
    CraftOrder[] makes = [Order("game:flint"), Order("game:stick")];

    Assert.Same(makes[1], CraftStep.PickOrder(fixture.Context, makes, null, 1));
  }

  /// <summary>Fails when the margin around the box is clipped on its high sides, so an item that
  /// lands between one and two cells above, east or south of it is not given.</summary>
  [Theory]
  [InlineData(101.7, 50.5, 100.5, 1)]
  [InlineData(100.5, 51.7, 100.5, 1)]
  [InlineData(100.5, 50.5, 101.7, 1)]
  [InlineData(99.2, 49.2, 99.2, 1)]
  [InlineData(102.2, 50.5, 100.5, 0)]
  [InlineData(100.5, 50.5, 98.8, 0)]
  public void An_item_within_one_cell_of_the_box_is_given(
    double x,
    double y,
    double z,
    int given
  ) {
    LiveFixture fixture = Started(
      "[" + Place() + "]",
      """{ scope: "stacks", gathered: {}, ends: { stacks: {} } }""",
      out ScenarioCase scenario
    );
    Item flint = fixture.Test.RegisterItem("game:flint");
    var spawned = new EntityItem {
      EntityId = 7,
      Itemstack = new ItemStack(flint, 1),
    };
    spawned.Pos.SetPos(x, y, z);
    fixture
      .Test.World.GetEntitiesInsideCuboid(
        Arg.Any<BlockPos>(),
        Arg.Any<BlockPos>(),
        Arg.Any<ActionConsumable<Entity>>()
      )
      .Returns(call => {
        var min = call.ArgAt<BlockPos>(0);
        var max = call.ArgAt<BlockPos>(1);
        var test = call.ArgAt<ActionConsumable<Entity>>(2);
        return new Entity[] { spawned }
          .Where(e =>
            e.Pos.X >= min.X
            && e.Pos.X <= max.X
            && e.Pos.Y >= min.Y
            && e.Pos.Y <= max.Y
            && e.Pos.Z >= min.Z
            && e.Pos.Z <= max.Z
            && test(e)
          )
          .ToArray();
      });

    fixture.Run(scenario.Model.Steps);

    Assert.Equal(given, fixture.Context.Pack!.Held("game:flint"));
  }

  /// <summary>Fails when a sequence step's hand or off-hand tool is drawn and not given back, so the
  /// next step finds the pack without it (mutant: the two gives of <c>GiveTools</c> removed).</summary>
  [Fact]
  public void A_sequence_step_gives_back_the_tools_it_drew() {
    LiveFixture fixture = Started(
      "[" + Place() + "]",
      """{ scope: "stacks", gathered: { "game:hammer-iron": 1, "game:chisel-iron": 1 } }""",
      out _
    );
    fixture.Test.RegisterItem("game:hammer-iron");
    fixture.Test.RegisterItem("game:chisel-iron");
    var step = new Catalogues.CraftStep(
      "game:chisel-*",
      "game:hammer-*",
      3f,
      null,
      null,
      null
    );

    (ItemStack? hand, ItemStack? offhand) = PackLedger.Tools(
      fixture.Context,
      "step 1 of test",
      step
    );

    Assert.Equal("game:chisel-iron", hand!.Collectible.Code.ToString());
    Assert.Equal("game:hammer-iron", offhand!.Collectible.Code.ToString());
    Assert.Equal(0, fixture.Context.Pack!.Held("game:hammer-iron"));
    Assert.Equal(0, fixture.Context.Pack.Held("game:chisel-iron"));

    PackLedger.GiveTools(fixture.Context, hand, offhand);

    Assert.Equal(1, fixture.Context.Pack.Held("game:hammer-iron"));
    Assert.Equal(1, fixture.Context.Pack.Held("game:chisel-iron"));
  }

  /// <summary>Fails when the live ledger draws the stages of a construction whose block the pack took
  /// free from its standing list, or spares a block it did not.</summary>
  [Fact]
  public void The_live_ledger_matches_the_harness() {
    SetupFileModel stage = SetupFileModel.Parse(
      """{"setup": "stage", "description": "d", "mods": [], "steps": [], "seconds": 10, "record": {}, "pack": {"scope": "all", "ends": {"stacks": {}, "standing": ["game:stone"]}}}""",
      "stage.json"
    );
    var fixture = new LiveFixture();
    fixture.Context.Pack = SetupPack.Start(
      LiveFixture
        .Case(
          "[" + Place() + "]",
          """{ pack: { scope: "all", after: { "exlib/setups/stage": 1 } } }"""
        )
        .Model,
      id => id == "exlib/setups/stage" ? stage : null
    );
    var carried = new BlockPos(0, 0, 0);
    var built = new BlockPos(2, 0, 0);
    var construction = new ExRightClickConstruction {
      Stages =
      [
        new ExConstructionStage(),
        new ExConstructionStage
        {
          RequireStacks =
          [
            new ExConstructionIngredient
            {
              Code = new AssetLocation("game:stick"),
              Type = EnumItemClass.Item,
              Quantity = 2,
            },
          ],
        },
      ],
    };

    PackLedger.DrawBlock(
      fixture.Context,
      "game:stone",
      carried,
      "(0, 0, 0)",
      carried
    );
    PackLedger.DrawStages(
      fixture.Context,
      construction,
      carried,
      1,
      new Dictionary<string, string>()
    );
    StepFailure failure = Assert.Throws<StepFailure>(() =>
      PackLedger.DrawStages(
        fixture.Context,
        construction,
        built,
        1,
        new Dictionary<string, string>()
      )
    );

    Assert.Equal(
      "the pack holds 0 of game:stick; the step takes 2.",
      failure.Message
    );
  }

  // A pack of one pair of tongs, drawn and kept in the off hand as a hot pickup by hand leaves it.
  private static (LiveFixture, DummySlot, ItemStack) HoldingKeptTongs() {
    LiveFixture fixture = Started(
      "[" + Place() + "]",
      """{ scope: "stacks", gathered: { "game:tongs": 1, "game:torch": 1 } }""",
      out _
    );
    Item item = fixture.Test.RegisterItem("game:tongs");
    fixture.Test.RegisterItem("game:torch");
    var tongs = new ItemStack(item);
    var slot = new DummySlot(tongs);
    var kept = new KeptOffHand();
    PackLedger.DrawOffHand(fixture.Context, tongs);
    kept.Keep(tongs, () => PackLedger.Give(fixture.Context, tongs));
    fixture.Context.ReturnKeptOffHand = () => kept.Return(slot);
    return (fixture, slot, tongs);
  }

  /// <summary>Fails when a hot stack gets no tongs (mutant: <c>KeptOffHand.LendUnder</c> returns at once),
  /// when a cold one does, or when the lent tongs count as the step's own (mutant: <c>LendUnder</c> keeps
  /// nothing).</summary>
  [Theory]
  [InlineData(900f, true)]
  [InlineData(20f, false)]
  public void Tongs_are_lent_under_a_hot_stack_alone(float heat, bool lent) {
    (LiveFixture fixture, DummySlot main, Lender lender) = EndingOverIngot(
      heat
    );
    var tongs = new ItemStack(lender.Off.Itemstack!.Collectible);
    lender.Off.Itemstack = null;
    tongs.Collectible.StorageFlags |= EnumItemStorageFlags.Offhand;

    lender.Kept.LendUnder(
      fixture.Test.World,
      lender.Off,
      main.Itemstack,
      tongs
    );

    Assert.Equal(lent ? tongs : null, lender.Off.Itemstack);
    Assert.Null(lender.LentOffhand);
  }

  private sealed class Lender(IWorldAccessor world, DummySlot main)
    : IOffHandLender {
    public readonly KeptOffHand Kept = new();
    public readonly DummySlot Off = new();

    public ItemStack? LentOffhand => Kept.Lent(Off);

    public void KeepHotOffhand(bool keep, Action<ItemStack> giveBack) =>
      Kept.KeepUnder(world, Off, main.Itemstack, keep, giveBack);

    // What a release does to the off hand once the step has kept or spent the main one.
    public void Release() => Kept.Put(world, Off, null, main.Itemstack);
  }

  // A step that has drawn tongs into the off hand and ends with an ingot of the given heat in the main one.
  private static (LiveFixture, DummySlot, Lender) EndingOverIngot(
    float temperature,
    bool heatResistant = true
  ) {
    LiveFixture fixture = Started(
      "[" + Place() + "]",
      """{ scope: "stacks", gathered: { "game:tongs": 1 } }""",
      out _
    );
    Item ingot = fixture.Test.RegisterItem("game:ingot");
    var hot = new ItemStack(ingot, 1);
    ingot.SetTemperature(fixture.Test.World, hot, temperature);
    Item tool = fixture.Test.RegisterItem("game:tongs");
    if (heatResistant)
      tool.Attributes = new JsonObject(
        JToken.Parse("""{ "heatResistant": true }""")
      );
    var main = new DummySlot(hot);
    var lender = new Lender(fixture.Test.World, main);
    var tongs = new ItemStack(tool);
    PackLedger.DrawOffHand(fixture.Context, tongs);
    lender.Off.Itemstack = tongs;
    fixture.Context.ReturnKeptOffHand = () => lender.Kept.Return(lender.Off);
    return (fixture, main, lender);
  }

  /// <summary>Fails when the release after a step that keeps a hot stack empties the off hand (mutant:
  /// <c>KeptOffHand.KeepUnder</c> keeps nothing), or when the tongs reach the pack before the hand lets go or
  /// reach it twice (mutant: <c>InteractStep.GiveOffHand</c> gives the lent stack back before it asks to keep
  /// it).</summary>
  [Fact]
  public void Tongs_stay_under_a_kept_hot_stack_and_are_given_back_once() {
    (LiveFixture fixture, DummySlot main, Lender lender) = EndingOverIngot(
      900f
    );

    InteractStep.GiveOffHand(fixture.Context, lender, keep: true);
    lender.Release();

    Assert.NotNull(lender.Off.Itemstack);
    Assert.Equal(0, fixture.Context.Pack!.Held("game:tongs"));

    InteractStep.GiveOffHand(fixture.Context, lender, keep: true);
    lender.Release();

    Assert.Equal(0, fixture.Context.Pack.Held("game:tongs"));

    main.Itemstack = null;
    lender.Release();
    lender.Release();

    Assert.Null(lender.Off.Itemstack);
    Assert.Equal(1, fixture.Context.Pack.Held("game:tongs"));
  }

  /// <summary>Fails when the off hand is kept by a step that does not keep its hand, over a cold stack, or with
  /// a stack that is not heat resistant (mutant: <c>KeepUnder</c> without that one condition).</summary>
  [Theory]
  [InlineData(false, 900f, true)]
  [InlineData(true, 20f, true)]
  [InlineData(true, 900f, false)]
  public void The_off_hand_goes_back_with_the_step_otherwise(
    bool keep,
    float temperature,
    bool heatResistant
  ) {
    (LiveFixture fixture, _, Lender lender) = EndingOverIngot(
      temperature,
      heatResistant
    );

    InteractStep.GiveOffHand(fixture.Context, lender, keep);

    Assert.Equal(1, fixture.Context.Pack!.Held("game:tongs"));
    Assert.NotNull(lender.LentOffhand);
  }

  /// <summary>Fails when the tongs a player keeps after a hot pickup are still out of the pack as the next
  /// step draws a pair (mutant: <c>DrawOffHand</c> does not give the kept pair back).</summary>
  [Fact]
  public void A_step_draws_the_tongs_the_off_hand_kept() {
    (LiveFixture fixture, DummySlot slot, ItemStack tongs) = HoldingKeptTongs();

    PackLedger.DrawOffHand(fixture.Context, tongs);

    Assert.Null(slot.Itemstack);
    Assert.Equal(0, fixture.Context.Pack!.Held("game:tongs"));
  }

  /// <summary>Fails when the kept tongs go back only for a draw the pack is short of (mutant:
  /// <c>DrawOffHand</c> gives back only when the pack holds too few of the drawn code).</summary>
  [Fact]
  public void Another_off_hand_stack_sends_the_kept_tongs_back() {
    (LiveFixture fixture, DummySlot slot, _) = HoldingKeptTongs();
    var torch = new ItemStack(
      fixture.Test.World.GetItem(new AssetLocation("game:torch"))
    );

    PackLedger.DrawOffHand(fixture.Context, torch);

    Assert.Null(slot.Itemstack);
    Assert.Equal(1, fixture.Context.Pack!.Held("game:tongs"));
    Assert.Equal(0, fixture.Context.Pack.Held("game:torch"));
  }

  /// <summary>Fails when a sequence step looks for its off-hand tool before the kept one is back (mutant:
  /// <c>Tools</c> does not give the kept pair back).</summary>
  [Fact]
  public void A_sequence_step_finds_the_tongs_the_off_hand_kept() {
    (LiveFixture fixture, _, _) = HoldingKeptTongs();
    var step = new Catalogues.CraftStep(
      null,
      "game:tongs",
      3f,
      null,
      null,
      null
    );

    (_, ItemStack? offhand) = PackLedger.Tools(
      fixture.Context,
      "step 1 of test",
      step
    );

    Assert.Equal("game:tongs", offhand!.Collectible.Code.ToString());
  }

  /// <summary>Fails when a construction stage looks for its off-hand tool before the kept one is back
  /// (mutant: <c>OffHand</c> does not give the kept pair back).</summary>
  [Fact]
  public void A_construction_stage_finds_the_tongs_the_off_hand_kept() {
    (LiveFixture fixture, _, _) = HoldingKeptTongs();

    ItemStack? offhand = PackLedger.OffHand(
      fixture.Context,
      "stage 1 of test",
      new ExConstructionStage { OffHandTool = "game:tongs" },
      null
    );

    Assert.Equal("game:tongs", offhand!.Collectible.Code.ToString());
  }
}

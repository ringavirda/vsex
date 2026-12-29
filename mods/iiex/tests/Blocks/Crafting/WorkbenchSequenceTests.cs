using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Crafting.Gui;
using IronIndustryExpanded.Recipes;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bench works the crafts that carry a sequence: a held right-click with the step's tool, refused
/// in the hand grid and by the Craft button.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchSequenceTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  /// <summary>The loaded game, its recipes and sequences, and the match gate, shared by every case.</summary>
  public sealed class BenchWorld : IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    public BenchWorld() => CraftSequenceGate.Register(World.Api.Event);

    public void Dispose() => World.Dispose();
  }

  private const string Flywheel = "iiex:flywheel (from diagram)";
  private const string StrokeCounter = "iiex:stroke counter (from diagram)";
  private const string FlywheelOutput = "iiex:mpenergy-flywheel-normal-ns";
  private const int FirstOutput = BlockEntityWorkbench.GridSlots;

  private static readonly string[] Sequenced =
  [
    Flywheel,
    "iiex:molten canal (straight, colored brick)",
    "iiex:molten canal (straight, fire brick)",
    "iiex:molten canal (bend, colored brick)",
    "iiex:molten canal (bend, fire brick)",
    "iiex:twin tub blower frame",
  ];

  private sealed record Placed(
    BlockEntityWorkbench Bench,
    TestPlayer Player,
    ItemStack Hammer
  );

  private Placed Bench(int crafts, int shift = 0, string name = Flywheel) {
    TestWorld world = shared.World;
    var pos = new BlockPos(2, 1, 2);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    RccFake.Complete(bench);

    GridRecipe recipe = world.World.GridRecipes.First(r =>
      r.Name.ToString() == name
    );
    CraftOrder order = bench
      .Orders(world.World)
      .Single(o => ReferenceEquals(o.Grid, recipe));
    foreach (CraftInput input in order.Inputs) {
      ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
      laid.StackSize = input.Ingredient.Quantity * crafts;
      bench
        .Inventory[
          input.Slot == BlockEntityWorkbench.DiagramSlot
            ? input.Slot
            : input.Slot + shift
        ]
        .Itemstack = laid;
    }

    var hammer = new ItemStack(
      world.World.GetItem(new AssetLocation("game:hammer-copper"))
    );
    return new Placed(bench, TestPlayer.Create(world), hammer);
  }

  private static ItemStack[] Made(
    BlockEntityWorkbench bench,
    TestPlayer player
  ) =>
    [
      .. bench
        .OutputSlotArray.Concat(player.Hotbar)
        .Where(s =>
          !s.Empty && !s.Itemstack.Collectible.Code.Path.StartsWith("hammer-")
        )
        .Select(s => s.Itemstack.Clone()),
    ];

  // Fails when a sequence is dropped from workbench.json, or given a second step, another tool or another count.
  [Theory]
  [InlineData(Flywheel)]
  [InlineData("iiex:molten canal (straight, colored brick)")]
  [InlineData("iiex:molten canal (straight, fire brick)")]
  [InlineData("iiex:molten canal (bend, colored brick)")]
  [InlineData("iiex:molten canal (bend, fire brick)")]
  [InlineData("iiex:twin tub blower frame")]
  [InlineData("iiex:molten canal (t-junction, colored brick)")]
  [InlineData("iiex:molten canal (x-junction, fire brick)")]
  [InlineData("iiex:molten canal (start, colored brick)")]
  [InlineData("iiex:molten canal (tap, colored brick)")]
  [InlineData("iiex:molten canal (tap, fire brick)")]
  [InlineData("iiex:molten canal (slope, colored brick)")]
  [InlineData("iiex:molten canal (slope, fire brick)")]
  [InlineData("iiex:bedding floor (timber)")]
  [InlineData("iiex:charging box")]
  [InlineData("iiex:small flask")]
  [InlineData("iiex:piping (straight)")]
  [InlineData("iiex:piping (xjunction)")]
  [InlineData("iiex:piping (junction)")]
  [InlineData("iiex:piping (corner)")]
  public void Each_plain_craft_is_one_hammer_step_of_two_hits(string recipe) {
    CraftSequence sequence = CraftSequenceRegistry.Shared.Sequence(
      BlockEntityWorkbench.Machine,
      recipe
    )!;

    CraftStep step = Assert.Single(sequence.Steps);
    Assert.Equal("game:hammer-*", step.Tool);
    Assert.Equal(2, step.Hits);
    Assert.Equal(0f, step.Seconds);
    Assert.StartsWith("iiex:craftstep-", step.Help);
  }

  // Fails when a canal piece's sequence is dropped from workbench.json: the Craft button then makes it.
  [Fact]
  public void Every_canal_piece_has_a_bench_sequence() {
    string[] pieces =
    [
      .. shared
        .World.World.GridRecipes.Where(r => RecipeDiagram.Of(r) == Canal)
        .Select(r => r.Name.ToString())
        .Distinct(),
    ];

    Assert.Contains("iiex:molten canal (slope, fire brick)", pieces);
    Assert.All(
      pieces,
      name =>
        Assert.True(
          CraftSequenceRegistry.Shared.Sequence(
            BlockEntityWorkbench.Machine,
            name
          ) != null,
          name
        )
    );
  }

  private static bool IsMasonryOrPlanks(GridRecipe recipe) =>
    recipe
      .ResolvedIngredients.Where(i => i != null)
      .All(i =>
        i.Code?.Path is { } path
        && (
          path.Contains("brick", StringComparison.Ordinal)
          || path.Equals("mortar", StringComparison.Ordinal)
          || path.StartsWith("plank-", StringComparison.Ordinal)
        )
      );

  // Fails when any grid recipe laid at the bench, other than a bill of masonry or planks alone made on the Craft button,
  // has no sequence in workbench.json.
  [Fact]
  public void Every_bench_recipe_has_a_sequence() {
    string[] unworked =
    [
      .. shared
        .World.World.GridRecipes.Where(r =>
          RecipeDiagram.Of(r) != null && !IsMasonryOrPlanks(r)
        )
        .Select(r => r.Name.ToString())
        .Distinct()
        .Where(name =>
          CraftSequenceRegistry.Shared.Sequence(
            BlockEntityWorkbench.Machine,
            name
          ) == null
        )
        .Order(),
    ];

    Assert.True(unworked.Length == 0, string.Join("; ", unworked));
  }

  // Fails when the slope's sequence is dropped from workbench.json: the Craft button then makes the slope.
  [Theory]
  [InlineData("iiex:molten canal (slope, colored brick)")]
  [InlineData("iiex:molten canal (slope, fire brick)")]
  public void The_craft_button_refuses_a_canal_slope_bill(string recipe) {
    Placed placed = Bench(1, name: recipe);

    Assert.False(placed.Bench.TryCraft(placed.Player.Player));
    Assert.Empty(Made(placed.Bench, placed.Player));
  }

  // Fails when a step of the coke oven door's bench sequence is removed or changes its tool, its off hand or its hits: the
  // dressed brick, the riveted frame and the hung chains are three steps, the last worked bare-handed.
  [Fact]
  public void The_coke_oven_door_is_dressed_riveted_and_hung() {
    CraftSequence sequence = CraftSequenceRegistry.Shared.Sequence(
      BlockEntityWorkbench.Machine,
      "iiex:coke oven door"
    )!;

    Assert.Collection(
      sequence.Steps,
      step => {
        Assert.Equal("game:chisel-*", step.Tool);
        Assert.Equal("game:hammer-*", step.Offhand);
        Assert.Equal(3, step.Hits);
      },
      step => {
        Assert.Equal("game:hammer-*", step.Tool);
        Assert.Equal(2, step.Hits);
      },
      step => {
        Assert.Null(step.Tool);
        Assert.Equal(2, step.Hits);
      }
    );
  }

  // Fails when a step of the ladle's or its support's bench sequence is removed or changes its tool, its off hand or its hits:
  // the standards' heads are fettled with the chisel and hammer, then the standards are bolted down with the wrench.
  [Theory]
  [InlineData("iiex:ladle")]
  [InlineData("iiex:ladle support")]
  public void The_ladle_standards_are_fettled_then_bolted(string recipe) {
    CraftSequence sequence = CraftSequenceRegistry.Shared.Sequence(
      BlockEntityWorkbench.Machine,
      recipe
    )!;

    Assert.Collection(
      sequence.Steps,
      step => {
        Assert.Equal("game:chisel-*", step.Tool);
        Assert.Equal("game:hammer-*", step.Offhand);
        Assert.Equal(3, step.Hits);
      },
      step => {
        Assert.Equal("game:wrench-*", step.Tool);
        Assert.Null(step.Offhand);
        Assert.Equal(2, step.Hits);
      }
    );
  }

  // Fails when the brick bedding floor's bench step names the hammer again, or another count: the bricks are laid
  // in mortar with the trowel, and the timber floor stays a hammer step.
  [Fact]
  public void The_brick_bedding_floor_is_laid_with_the_trowel() {
    CraftStep step = Assert.Single(
      CraftSequenceRegistry
        .Shared.Sequence(
          BlockEntityWorkbench.Machine,
          "iiex:bedding floor (brick)"
        )!
        .Steps
    );

    Assert.Equal("iiex:trowel-*", step.Tool);
    Assert.Equal(2, step.Hits);
  }

  // Fails when a tool a stage or step is worked with has no swing and sound row in workbench.json: the hold then
  // shows no animation and plays no sound.
  [Theory]
  [InlineData("game:wrench-iron")]
  [InlineData("iiex:trowel-iron")]
  public void A_construction_tool_has_a_swing_and_a_sound(string tool) {
    CraftToolDefault row = CraftSequenceRegistry.Shared.ToolDefault(tool)!;

    Assert.False(string.IsNullOrEmpty(row.Animation));
    Assert.False(string.IsNullOrEmpty(row.Sound));
  }

  // Fails when a pattern's or core box's step names another tool than the knife, or a core box has no sequence, or the stroke counter's step names a tool: the
  // counter is then no longer worked with empty hands.
  [Fact]
  public void The_patterns_take_the_knife_and_the_stroke_counter_the_hands() {
    string[] patterns =
    [
      .. shared
        .World.World.GridRecipes.Select(r => r.Name.ToString())
        .Where(n =>
          n.StartsWith("iiex:pattern (") || n.StartsWith("iiex:core box (")
        ),
    ];

    Assert.NotEmpty(patterns);
    foreach (string recipe in patterns) {
      CraftStep step = Assert.Single(
        CraftSequenceRegistry
          .Shared.Sequence(BlockEntityWorkbench.Machine, recipe)!
          .Steps
      );
      Assert.Equal("game:knife-*", step.Tool);
      Assert.Equal(2, step.Hits);
    }

    CraftStep counter = Assert.Single(
      CraftSequenceRegistry
        .Shared.Sequence(BlockEntityWorkbench.Machine, StrokeCounter)!
        .Steps
    );
    Assert.Null(counter.Tool);
    Assert.Equal(2, counter.Hits);
  }

  // Fails when the gate stops turning a sequenced recipe away from the hand grid: the 2 x 2 flywheel then matches
  // in a 3 x 3 grid.
  [Theory]
  [InlineData(Flywheel)]
  [InlineData("iiex:twin tub blower frame")]
  public void The_hand_grid_refuses_a_sequenced_craft_the_bench_matches(
    string recipe
  ) {
    TestWorld world = shared.World;
    TestPlayer player = TestPlayer.Create(world);
    GridRecipe grid = world.World.GridRecipes.First(r =>
      r.Name.ToString() == recipe
    );
    ItemSlot[] slots = LaidInHand(grid);

    Assert.False(
      grid.Matches(player.Player, world.World, slots, HandGrid.Size)
    );
    using (
      CraftSequenceGate.At(BlockEntityWorkbench.Machine, RecipeDiagram.Of(grid))
    )
      Assert.True(
        grid.Matches(player.Player, world.World, slots, HandGrid.Size)
      );
  }

  private ItemSlot[] LaidInHand(GridRecipe grid) {
    TestWorld world = shared.World;
    CraftOrder order = HandGrid
      .Orders(world.World)
      .First(o => ReferenceEquals(o.Grid, grid));
    ItemSlot[] slots =
    [
      .. Enumerable
        .Range(0, HandGrid.Size * HandGrid.Size)
        .Select(_ => (ItemSlot)new DummySlot()),
    ];
    foreach (CraftInput input in order.Inputs) {
      ItemStack laid =
        input.Ingredient.ResolvedItemStack?.Clone()
        ?? (
          input.Ingredient.Type == EnumItemClass.Block
            ? new ItemStack(world.World.SearchBlocks(input.Ingredient.Code)[0])
            : new ItemStack(world.World.SearchItems(input.Ingredient.Code)[0])
        );
      laid.StackSize = input.Ingredient.Quantity;
      slots[input.Slot].Itemstack = laid;
    }
    return slots;
  }

  // Fails when the stroke counter's key is removed or a pattern loses its key: the recipe then matches in the hand
  // grid with no diagram.
  [Fact]
  public void The_hand_grid_refuses_the_stroke_counter_and_each_pattern() {
    TestWorld world = shared.World;
    TestPlayer player = TestPlayer.Create(world);
    GridRecipe[] recipes =
    [
      .. world.World.GridRecipes.Where(r =>
        r.Name.ToString() == StrokeCounter
        || r.Name.ToString().StartsWith("iiex:pattern (")
      ),
    ];

    Assert.True(recipes.Length > 1);
    foreach (GridRecipe grid in recipes) {
      Assert.NotNull(RecipeDiagram.Of(grid));
      Assert.False(
        grid.Matches(
          player.Player,
          world.World,
          LaidInHand(grid),
          HandGrid.Size
        ),
        grid.Name.ToString()
      );
    }
  }

  // Fails when TryCraft matches under the bench's own gate mark: the Craft button then crafts the flywheel.
  [Fact]
  public void The_craft_button_refuses_a_sequenced_bill() {
    Placed placed = Bench(1);

    Assert.False(placed.Bench.TryCraft(placed.Player.Player));
    Assert.Empty(Made(placed.Bench, placed.Player));
    Assert.False(placed.Bench.Inventory[0].Empty);
  }

  // Fails when the step is not driven from the block's hold: the player gets no product.
  [Fact]
  public void Holding_the_hammer_for_the_step_crafts_the_flywheel() {
    Placed placed = Bench(1);

    Assert.True(
      placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 2.2f)
    );

    ItemStack made = Assert.Single(Made(placed.Bench, placed.Player));
    Assert.Equal(FlywheelOutput, made.Collectible.Code.ToString());
    Assert.Equal(
      placed.Hammer.Collectible.GetMaxDurability(placed.Hammer) - 1,
      placed.Hammer.Collectible.GetRemainingDurability(
        placed.Player.ActiveSlot.Itemstack
      )
    );
  }

  // Fails when the bench passes no effects to the run: the hammer then swings with no animation and no sound.
  [Fact]
  public void Holding_the_hammer_swings_and_strikes_the_tools_default() {
    Placed placed = Bench(1);
    var animations = Substitute.For<IAnimationManager>();
    placed.Player.Entity.AnimManager = animations;

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.5f);

    animations.Received().StartAnimation("hammerhit");
    shared
      .World.World.Received()
      .PlaySoundAt(
        Arg.Is<AssetLocation>(l =>
          l.ToString() == "game:sounds/effect/anvilhit"
        ),
        placed.Player.Entity.Pos.X,
        placed.Player.Entity.Pos.Y,
        placed.Player.Entity.Pos.Z,
        null,
        Arg.Any<bool>(),
        16f,
        0.35f
      );
  }

  // Fails when letting go of the hold is not told to the run: the run keeps its animation as playing.
  [Fact]
  public void Letting_go_stops_the_swing() {
    Placed placed = Bench(1);
    var animations = Substitute.For<IAnimationManager>();
    placed.Player.Entity.AnimManager = animations;

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.2f);

    animations.Received().StopAnimation("hammerhit");
  }

  // Fails when the holder's own client starts no stroke: first person then plays only the server's third-person clip.
  [Fact]
  public void The_holders_client_swings_the_hammer_on_the_stroke() {
    Placed placed = Bench(1);
    var animations = Substitute.For<IAnimationManager>();
    placed.Player.Entity.AnimManager = animations;
    placed.Bench.Api = shared.World.ClientApi;

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.5f);

    animations.Received(2).StartAnimation("hammerhit");
  }

  // Fails when the run reads the order's top-left slots: a bill laid in the middle of the grid, which the matcher
  // takes, then never crafts under the hammer.
  [Fact]
  public void Holding_the_hammer_over_a_bill_laid_off_the_top_left_crafts() {
    Placed placed = Bench(1, shift: 12);

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 2.2f);

    ItemStack made = Assert.Single(Made(placed.Bench, placed.Player));
    Assert.Equal(FlywheelOutput, made.Collectible.Code.ToString());
  }

  // Fails when the run is kept for the recipe alone: a bill moved to another place after a short hold is then
  // looked for where it was.
  [Fact]
  public void A_bill_moved_between_holds_is_worked_where_it_lies() {
    Placed placed = Bench(1);
    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.2f);
    for (int i = BlockEntityWorkbench.GridSlots - 1; i >= 0; i--) {
      ItemSlot slot = placed.Bench.Inventory[i];
      if (slot.Empty)
        continue;
      placed.Bench.Inventory[i + 12].Itemstack = slot.Itemstack;
      slot.Itemstack = null;
    }

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 2.2f);

    Assert.Single(Made(placed.Bench, placed.Player));
  }

  // Fails when the hold is let go before its seconds: the craft then completes on the first step.
  [Fact]
  public void A_hold_cut_short_crafts_nothing() {
    Placed placed = Bench(1);

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.2f);

    Assert.Empty(Made(placed.Bench, placed.Player));
    Assert.False(placed.Bench.Inventory[0].Empty);
  }

  // Fails when the bench counts a hit before its swing ends: two hits are then counted by 2.0 s and the craft is made.
  [Fact]
  public void A_hit_counts_at_the_end_of_its_swing() {
    Placed placed = Bench(1);

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 2.0f);

    Assert.Empty(Made(placed.Bench, placed.Player));
    Assert.False(placed.Bench.Inventory[0].Empty);
  }

  // Fails when letting go drops the hits counted: the second hold of 1.2 s is then one hit, not the second.
  [Fact]
  public void Letting_go_after_one_swing_keeps_the_hit() {
    Placed placed = Bench(1);

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.2f);
    Assert.Empty(Made(placed.Bench, placed.Player));
    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.2f);

    ItemStack made = Assert.Single(Made(placed.Bench, placed.Player));
    Assert.Equal(FlywheelOutput, made.Collectible.Code.ToString());
  }

  // Fails when letting go keeps the swing left unfinished: the 0.7 s hold then finishes the second hit.
  [Fact]
  public void A_swing_let_go_midway_is_swung_again() {
    Placed placed = Bench(1);

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.5f);
    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 0.7f);
    Assert.Empty(Made(placed.Bench, placed.Player));
    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 1.2f);

    ItemStack made = Assert.Single(Made(placed.Bench, placed.Player));
    Assert.Equal(FlywheelOutput, made.Collectible.Code.ToString());
  }

  // Fails when the knife or chisel default is dropped from workbench.json: their steps then play no swing or sound.
  [Fact]
  public void The_knife_and_chisel_steps_have_their_own_swing_and_sound() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var tools = JsonNode.Parse(File.ReadAllText(path))!["tools"]!
      .AsArray()
      .ToDictionary(t => (string)t!["tool"]!, t => t!);

    Assert.Equal("knifecut", (string)tools["game:knife-*"]["animation"]!);
    Assert.Equal("chiselhit", (string)tools["game:chisel-*"]["animation"]!);
    Assert.All(
      tools.Values,
      t => Assert.False(string.IsNullOrEmpty((string?)t["sound"]))
    );
  }

  // Fails when the scraper's stroke sound is anything but the file's metalgrinding (mutant: scraper back on player/scrape).
  [Fact]
  public void Scraping_sounds_as_filing_does() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var tools = JsonNode.Parse(File.ReadAllText(path))!["tools"]!
      .AsArray()
      .ToDictionary(t => (string)t!["tool"]!, t => (string)t!["sound"]!);

    Assert.Equal("game:sounds/effect/metalgrinding", tools["iiex:file-*"]);
    Assert.Equal(tools["iiex:file-*"], tools["iiex:scraper-*"]);
  }

  // Fails when the cast ladle's sequence gains a drilling step again, or loses its hammer or daub step.
  [Fact]
  public void Cast_shank_ladle_has_no_drill_step() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var sequence = JsonNode.Parse(File.ReadAllText(path))!["sequences"]!
      .AsArray()
      .Single(s => (string?)s!["recipe"] == "iiex:shank ladle (cast)")!;
    var steps = sequence["steps"]!.AsArray();

    Assert.Equal(2, steps.Count);
    Assert.Equal("game:hammer-*", (string)steps[0]!["tool"]!);
    Assert.Null(steps[1]!["tool"]);
  }

  // Fails when the riveted ladle matches with a metal plate laid in the bowl's place, or stops matching with the bowl.
  [Fact]
  public void The_riveted_ladle_is_refused_without_its_bowl() {
    TestWorld world = shared.World;
    Placed placed = Bench(1, name: "iiex:shank ladle (riveted)");
    GridRecipe grid = world.World.GridRecipes.First(r =>
      r.Name.ToString() == "iiex:shank ladle (riveted)"
    );
    ItemSlot[] slots = placed.Bench.GridSlotArray;
    using var _ = CraftSequenceGate.At(
      BlockEntityWorkbench.Machine,
      RecipeDiagram.Of(grid)
    );

    Assert.True(
      grid.Matches(
        placed.Player.Player,
        world.World,
        slots,
        BlockEntityWorkbench.GridWidth
      )
    );

    int bowl = Array.FindIndex(
      slots,
      s => s.Itemstack?.Collectible.Code.Path == "shankladle-bowl"
    );
    slots[bowl].Itemstack = new ItemStack(
      world.World.GetItem(new AssetLocation("game:metalplate-iron"))
    );

    Assert.False(
      grid.Matches(
        placed.Player.Player,
        world.World,
        slots,
        BlockEntityWorkbench.GridWidth
      )
    );
  }

  // Fails when a step is left with seconds, or without hits, in workbench.json.
  [Fact]
  public void Every_bench_step_counts_hits_and_none_seconds() {
    string path = Path.Combine(
      RepoPaths.Assets("iiex"),
      "config",
      "craftsequences",
      "workbench.json"
    );
    var steps = JsonNode.Parse(File.ReadAllText(path))!["sequences"]!
      .AsArray()
      .SelectMany(sequence => sequence!["steps"]!.AsArray())
      .ToList();

    Assert.NotEmpty(steps);
    Assert.All(steps, step => Assert.Null(step!["seconds"]));
    Assert.All(steps, step => Assert.True((int)step!["hits"]! >= 1));
  }

  // Fails when a one-step craft stops after one: only one flywheel is made from a bill laid twice.
  [Fact]
  public void A_one_step_craft_repeats_while_the_hammer_is_held() {
    Placed placed = Bench(2);

    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 4.5f);

    Assert.Equal(2, Made(placed.Bench, placed.Player).Sum(s => s.StackSize));
  }

  // Fails when the bench stops saving the step it has reached: a reloaded bench then starts the coke oven door over
  // at its chisel step.
  [Fact]
  public void A_save_keeps_the_reached_step() {
    Placed placed = Bench(1, name: "iiex:coke oven door");
    placed.Player.HoldOffHand(placed.Hammer);
    placed.Player.Interact(
      placed.Bench.Pos,
      new ItemStack(
        shared.World.World.GetItem(new AssetLocation("game:chisel-copper"))
      ),
      seconds: 2f
    );
    Assert.Equal(1, placed.Bench.SequenceStep);
    var tree = new TreeAttribute();

    placed.Bench.ToTreeAttributes(tree);

    var loaded = new BlockEntityWorkbench {
      Pos = placed.Bench.Pos,
      Block = placed.Bench.Block,
    };
    loaded.FromTreeAttributes(tree, shared.World.World);
    Assert.Equal(1, loaded.SequenceStep);
  }

  // Fails when the step ignores its tool: an empty hand then works it.
  [Fact]
  public void An_empty_hand_works_no_step() {
    Placed placed = Bench(1);

    Assert.False(placed.Bench.BeginWork(placed.Player.Player));
    placed.Player.Interact(placed.Bench.Pos, null, seconds: 2.2f);

    Assert.Empty(Made(placed.Bench, placed.Player));
  }

  private sealed class WindowCountingBench : BlockEntityWorkbench {
    public int Asked;

    protected override GuiDialogBlockEntity CreateDialog(ICoreClientAPI capi) {
      Asked++;
      return null!;
    }
  }

  // Fails when OpenBench takes a wrong-tool refusal as the whole click: a bare or wrong hand on a laid bill
  // then asks for no window; the hammer the straight's step wants begins it, and asks for none.
  [Theory]
  [InlineData(null, false, true, 1)]
  [InlineData("game:stick", false, true, 1)]
  [InlineData("game:hammer-copper", false, true, 0)]
  [InlineData(null, true, true, 1)]
  [InlineData(null, false, false, 1)]
  [InlineData("game:stick", false, false, 1)]
  [InlineData("game:hammer-copper", false, false, 1)]
  public void A_click_with_a_step_pending_or_none_asks_for_the_window(
    string? held,
    bool sneak,
    bool laid,
    int windows
  ) {
    TestWorld world = shared.World;
    var pos = new BlockPos(8, 1, 8);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new WindowCountingBench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    RccFake.Complete(bench);
    GridRecipe straight = Recipe(Straight);
    if (laid)
      foreach (
        CraftInput input in bench
          .Orders(world.World)
          .Single(o => ReferenceEquals(o.Grid, straight))
          .Inputs
      ) {
        ItemStack stack = input.Ingredient.ResolvedItemStack.Clone();
        stack.StackSize = input.Ingredient.Quantity;
        bench.Inventory[input.Slot].Itemstack = stack;
      }
    TestPlayer player = TestPlayer.Create(world);
    player.Hold(
      held == null
        ? null
        : new ItemStack(world.World.GetItem(new AssetLocation(held)))
    );
    player.Entity.Controls.ShiftKey = sneak;
    bench.Api = world.ClientApi;

    bool handled = block.OnBlockInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = pos.Copy() }
    );

    Assert.True(handled);
    Assert.Equal(windows, bench.Asked);
  }

  // Fails when the sneak check goes: a sneaking click with the hammer then works the step instead of opening the
  // window.
  [Fact]
  public void Sneaking_opens_the_window_over_a_laid_sequence() {
    Placed placed = Bench(1);
    placed.Player.Hold(placed.Hammer);

    placed.Player.Player.Entity.Controls.ShiftKey = true;
    bool begins = placed.Bench.BeginWork(placed.Player.Player);
    placed.Player.Player.Entity.Controls.ShiftKey = false;

    Assert.False(begins);
    Assert.True(placed.Bench.BeginWork(placed.Player.Player));
  }

  // Fails when the block check goes: a sneaking click with a block in hand is then taken by the bench, which opens
  // the window or starts a step.
  [Fact]
  public void Sneaking_with_a_block_in_hand_leaves_the_click_to_the_game() {
    Placed placed = Bench(1);
    placed.Player.Hold(new ItemStack(placed.Bench.Block));
    placed.Player.Entity.Controls.ShiftKey = true;

    bool handled = placed.Bench.Block.OnBlockInteractStart(
      shared.World.World,
      placed.Player.Player,
      new BlockSelection { Position = placed.Bench.Pos.Copy() }
    );

    Assert.False(handled);
  }

  // Fails when the block check also catches an empty hand: the sneaking click then no longer opens the window.
  [Fact]
  public void Sneaking_with_an_empty_hand_opens_the_window() {
    Placed placed = Bench(1);
    placed.Player.Hold(null);
    placed.Player.Entity.Controls.ShiftKey = true;

    bool handled = placed.Bench.Block.OnBlockInteractStart(
      shared.World.World,
      placed.Player.Player,
      new BlockSelection { Position = placed.Bench.Pos.Copy() }
    );

    Assert.True(handled);
  }

  // Fails when a hold on the vice's box works the run an earlier hammer hold left: the bill then makes a second
  // flywheel.
  [Fact]
  public void A_held_vice_click_works_no_step() {
    Placed placed = Bench(3);
    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 2.2f);
    int before = Made(placed.Bench, placed.Player).Sum(s => s.StackSize);

    var block = (BlockWorkbench)placed.Bench.Block;
    var target = (IFillerInteractionTarget)block;
    var sel = new BlockSelection {
      Position = placed.Bench.Pos.Copy(),
      SelectionBoxId = BlockWorkbench.ViceControl,
    };
    BlockPos cell = placed.Bench.Pos.Copy();
    IWorldAccessor world = shared.World.World;
    placed.Player.Hold(placed.Hammer);
    Assert.True(
      target.OnFillerInteractStart(world, placed.Player.Player, sel, cell)
    );
    for (float t = 0.1f; t <= 6f; t += 0.1f)
      target.OnFillerInteractStep(t, world, placed.Player.Player, sel, cell);
    target.OnFillerInteractStop(6f, world, placed.Player.Player, sel, cell);

    Assert.True(placed.Bench.ViceOpen);
    Assert.Equal(1, before);
    Assert.Equal(
      before,
      Made(placed.Bench, placed.Player).Sum(s => s.StackSize)
    );
  }

  // Fails when a sneaking hold, the click that opens the window, works the run an earlier hammer hold left.
  [Fact]
  public void A_sneaking_hold_works_no_step() {
    Placed placed = Bench(3);
    placed.Player.Interact(placed.Bench.Pos, placed.Hammer, seconds: 2.2f);
    int before = Made(placed.Bench, placed.Player).Sum(s => s.StackSize);

    placed.Player.Interact(
      placed.Bench.Pos,
      placed.Hammer,
      sneak: true,
      seconds: 6f
    );

    Assert.Equal(1, before);
    Assert.Equal(
      before,
      Made(placed.Bench, placed.Player).Sum(s => s.StackSize)
    );
  }

  // Fails when StepHelp drops the step's line or its tool: the help then names no hammer.
  [Fact]
  public void The_help_line_names_the_step_and_its_tool() {
    Placed placed = Bench(1);

    WorldInteraction help = placed.Bench.StepHelp(placed.Player.Player)!;

    Assert.Equal("iiex:craftstep-mpenergy-flywheel-1", help.ActionLangCode);
    Assert.NotEmpty(help.Itemstacks);
    Assert.All(
      help.Itemstacks,
      s => Assert.StartsWith("hammer-", s.Collectible.Code.Path)
    );
  }

  // Fails when the open line stops asking for sneak while a step is offered, or asks for it with no step laid.
  [Fact]
  public void The_open_line_asks_for_sneak_only_over_a_laid_sequence() {
    Placed placed = Bench(1);
    var block = (BlockWorkbench)placed.Bench.Block;
    ReflectionHelpers.SetField(block, "api", shared.World.Api);
    IPlayer player = placed.Player.Player;
    player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = placed.Bench.Pos.Copy() }
    );

    WorldInteraction Open() =>
      block
        .GetPlacedBlockInteractionHelp(
          shared.World.World,
          player.CurrentBlockSelection,
          player
        )
        .Single(wi => wi.ActionLangCode == "iiex:blockhelp-workbench-open");

    Assert.Equal("shift", Open().HotKeyCode);

    foreach (ItemSlot slot in placed.Bench.GridSlotArray)
      slot.Itemstack = null;

    Assert.Null(Open().HotKeyCode);
  }

  // Fails when a bill not laid for a sequence still answers a help line.
  [Fact]
  public void An_empty_grid_offers_no_step_help() {
    Placed placed = Bench(1);
    foreach (ItemSlot slot in placed.Bench.GridSlotArray)
      slot.Itemstack = null;

    Assert.Null(placed.Bench.StepHelp(placed.Player.Player));
  }

  // Fails when the walk stops crafting one of the five at the bench, or the bench loses its station name. The
  // flywheels' cast parts wait on the burden, K7, so neither is crafted.
  [Theory]
  [InlineData("iiex:molten canal (straight, colored brick)")]
  [InlineData("iiex:molten canal (straight, fire brick)")]
  [InlineData("iiex:molten canal (bend, colored brick)")]
  [InlineData("iiex:molten canal (bend, fire brick)")]
  [InlineData("iiex:twin tub blower frame")]
  public void The_walk_crafts_each_sequenced_recipe_at_the_bench(string recipe) {
    Assert.Contains(
      CraftWalkGuards.WalkedResult.Crafted,
      c =>
        c.Recipe == recipe
        && c.Station.StartsWith(
          "iiex:crafting-workbench",
          StringComparison.Ordinal
        )
    );
  }

  #region Diagram slot

  private const string Canal = "iiex:diagram-molten-canal";
  private const string Tap = "iiex:molten canal (tap, fire brick)";
  private const string TapOutput = "iiex:molten-canal-tap-fire-s";
  private const string Straight = "iiex:molten canal (straight, fire brick)";

  private BlockEntityWorkbench EmptyBench() {
    TestWorld world = shared.World;
    var pos = new BlockPos(4, 1, 4);
    Block block = world.World.GetBlock(
      new AssetLocation("iiex:crafting-workbench-n")
    );
    var bench = new BlockEntityWorkbench { Pos = pos, Block = block };
    world.Place(pos, block, bench);
    world.Initialize(bench);
    RccFake.Complete(bench);
    return bench;
  }

  private BlockEntityWorkbench Laid(
    GridRecipe recipe,
    bool diagram = true,
    int diagrams = 1
  ) {
    BlockEntityWorkbench bench = EmptyBench();
    CraftOrder order = bench
      .Orders(shared.World.World)
      .Single(o => ReferenceEquals(o.Grid, recipe));
    foreach (CraftInput input in order.Inputs) {
      if (input.Slot == BlockEntityWorkbench.DiagramSlot && !diagram)
        continue;
      ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
      laid.StackSize =
        input.Slot == BlockEntityWorkbench.DiagramSlot
          ? diagrams
          : input.Ingredient.Quantity;
      bench.Inventory[input.Slot].Itemstack = laid;
    }
    return bench;
  }

  private static WindowRig EnglishRig() {
    var rig = new WindowRig(1f, 800, 600);
    rig.LoadLang(
      "iiex",
      Path.Combine(RepoPaths.Assets("iiex"), "lang", "en.json")
    );
    return rig;
  }

  private ItemStack Hammer() =>
    new(shared.World.World.GetItem(new AssetLocation("game:hammer-copper")));

  private GridRecipe Recipe(string name) =>
    shared.World.World.GridRecipes.Single(r => r.Name.ToString() == name);

  // Fails when LaidRecipe marks its match with no diagram: the canal's tap is then refused with its diagram in the slot.
  [Fact]
  public void The_canal_crafts_with_its_diagram_in_the_slot() {
    GridRecipe tap = Recipe(Tap);
    BlockEntityWorkbench bench = Laid(tap);
    TestPlayer player = TestPlayer.Create(shared.World);

    Assert.Same(tap, bench.LaidRecipe(player.Player));
    player.Interact(bench.Pos, Hammer(), seconds: 2.2f);

    ItemStack made = Assert.Single(Made(bench, player));
    Assert.Equal(TapOutput, made.Collectible.Code.ToString());
  }

  // Fails when LaidRecipe marks its match with the canal's code whatever the slot holds: an empty slot then crafts the bill.
  [Fact]
  public void The_canal_bill_is_refused_with_an_empty_slot() {
    BlockEntityWorkbench bench = Laid(Recipe(Tap), diagram: false);
    TestPlayer player = TestPlayer.Create(shared.World);

    Assert.Null(bench.LaidRecipe(player.Player));
    Assert.False(bench.TryCraft(player.Player));
    Assert.Empty(Made(bench, player));
  }

  // Fails when the take is skipped, or made once for a recipe that keeps its diagram.
  [Fact]
  public void A_spent_diagram_drops_by_one() {
    GridRecipe spent = Recipe(Tap).Clone();
    spent.Name = new AssetLocation("iiex:test spent canal tap");
    spent.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JObject.FromObject(
        new { diagram = Canal, consumeDiagram = true }
      )
    );
    IList<GridRecipe> recipes = shared.World.World.GridRecipes;
    recipes.Insert(0, spent);
    try {
      BlockEntityWorkbench bench = Laid(spent, diagrams: 3);
      TestPlayer player = TestPlayer.Create(shared.World);

      Assert.True(bench.TryCraft(player.Player));

      Assert.Equal(
        2,
        bench.Inventory[BlockEntityWorkbench.DiagramSlot].StackSize
      );
    } finally {
      recipes.Remove(spent);
    }
  }

  // Fails when the take is made for every craft: a recipe that keeps its diagram then loses one, at the last Assert.
  [Fact]
  public void A_kept_diagram_stays() {
    BlockEntityWorkbench bench = Laid(Recipe(Tap), diagrams: 3);
    TestPlayer player = TestPlayer.Create(shared.World);

    player.Interact(bench.Pos, Hammer(), seconds: 2.2f);

    Assert.Single(Made(bench, player));

    Assert.Equal(
      3,
      bench.Inventory[BlockEntityWorkbench.DiagramSlot].StackSize
    );
  }

  // Fails when Orders leaves the diagram out of a keyed recipe: the first input is then a grid cell.
  [Fact]
  public void The_order_lays_the_diagram_in_the_diagram_slot() {
    GridRecipe tap = Recipe(Tap);
    CraftOrder order = EmptyBench()
      .Orders(shared.World.World)
      .Single(o => ReferenceEquals(o.Grid, tap));

    CraftInput first = order.Inputs[0];
    Assert.Equal(BlockEntityWorkbench.DiagramSlot, first.Slot);
    Assert.Equal(Canal, first.Ingredient.Code.ToString());
    Assert.True(first.Ingredient.IsTool);
    Assert.DoesNotContain(
      order.Inputs.Skip(1),
      i => i.Slot == BlockEntityWorkbench.DiagramSlot
    );
  }

  // Fails when the preview matches outside the bench's mark: the flywheel, which only the bench crafts, then reads as no recipe.
  [Fact]
  public void The_preview_shows_a_sequenced_product() {
    GridRecipe straight = Recipe(Straight);
    BlockEntityWorkbench bench = Laid(straight);
    TestPlayer player = TestPlayer.Create(shared.World);

    Assert.Same(straight, bench.LaidRecipe(player.Player));
    Assert.NotNull(bench.LaidSequence(player.Player));
    Assert.Same(Recipe(Flywheel), Bench(1).Bench.LaidRecipe(player.Player));
  }

  // Fails when a bedding floor recipe takes the hammer as a grid ingredient again: the bench then offers Craft with
  // the hammer laid, not a hammer gesture.
  [Theory]
  [InlineData("Bedding floor (brick)")]
  [InlineData("Bedding floor (timber)")]
  public void The_bedding_floor_recipes_lay_no_hammer(string name) {
    GridRecipe[] recipes =
    [
      .. shared.World.World.GridRecipes.Where(r =>
        r.Name.ToString()
          .Equals("iiex:" + name, StringComparison.OrdinalIgnoreCase)
      ),
    ];

    Assert.NotEmpty(recipes);
    Assert.All(
      recipes,
      r =>
        Assert.DoesNotContain(
          r.Ingredients.Values,
          i => i.Code.Path.StartsWith("hammer-")
        )
    );
  }

  // Fails when the materials' lang entries become one wildcard entry: the brick and timber recipes then share a row
  // and its shadows cycle both.
  [Fact]
  public void The_bench_offers_the_bedding_floor_as_a_row_per_material() {
    using WindowRig rig = EnglishRig();
    const string Bedding = "iiex:diagram-ore-beddingfloor";

    IReadOnlyList<IReadOnlyList<GridRecipe>> groups = WorkbenchPatterns.Groups(
      shared.World.World,
      Bedding
    );
    IReadOnlyList<StationListEntry> rows = GuiDialogWorkbench.ListEntries(
      shared.World.World,
      Bedding
    );

    Assert.Equal(3, groups.Count);
    Assert.Equal(3, rows.Count);
    Assert.Equal(
      ["Bedding floor (brick)", "Bedding floor (timber)", "Charging box"],
      rows.Select(r => StationListPane.RowText(r.Stacks[0])).Order()
    );
    foreach (IReadOnlyList<GridRecipe> group in groups) {
      string[] names = [.. group.Select(r => r.Name.ToString()).Distinct()];
      string material = Assert.Single(names);
      if (material.EndsWith("Charging Box", StringComparison.OrdinalIgnoreCase)) {
        Assert.Single(group);
        continue;
      }

      bool brick = material.EndsWith(
        "(brick)",
        StringComparison.OrdinalIgnoreCase
      );
      Assert.True(
        brick
          || material.EndsWith("(timber)", StringComparison.OrdinalIgnoreCase)
      );
      Assert.Equal(brick ? 7 : 12, group.Count);
    }
  }

  // Fails when a lang entry splits a row by texture: the slag brick and the top hopper's
  // bricks then print as rows of their own, and the count of the row they share falls.
  [Theory]
  [InlineData("iiex:diagram-molten-smallflask", "Small flask", 1)]
  [InlineData("iiex:diagram-hopper-top", "Top hopper", 11)]
  public void A_texture_variant_shares_its_products_row(
    string diagram,
    string row,
    int recipes
  ) {
    using WindowRig rig = EnglishRig();

    IReadOnlyList<GridRecipe> group = Assert.Single(
      WorkbenchPatterns.Groups(shared.World.World, diagram),
      g => WorkbenchPatterns.LayoutName(g[0].Output.ResolvedItemStack) == row
    );

    Assert.Equal(recipes, group.Count);
  }

  // Fails when a row holds products of two materials: a wildcard lang entry over brick and timber blocks then
  // lists them as one row.
  [Fact]
  public void No_row_of_any_diagram_mixes_materials() {
    using WindowRig rig = EnglishRig();
    HashSet<string> bricks = [.. RecipeIngredients.Bricks, "fire", "slag"];
    HashSet<string> woods = [.. PatternItemDefinitions.PatternWoods];
    string?[] diagrams =
    [
      .. shared
        .World.World.GridRecipes.Select(RecipeDiagram.Of)
        .Where(d => d != null)
        .Distinct(),
    ];

    Assert.NotEmpty(diagrams);
    foreach (string? diagram in diagrams)
      foreach (
        IReadOnlyList<GridRecipe> group in WorkbenchPatterns.Groups(
          shared.World.World,
          diagram
        )
      ) {
        string[] kinds =
        [
          .. group
          .SelectMany(r =>
            r.Output.ResolvedItemStack.Collectible.Code.Path.Split('-')
          )
          .Select(part =>
            bricks.Contains(part) ? "brick"
            : woods.Contains(part) ? "wood"
            : ""
          )
          .Where(k => k != "")
          .Distinct(),
      ];
        Assert.True(
          kinds.Length <= 1,
          diagram + " row " + group[0].Name + " mixes " + string.Join(", ", kinds)
        );
      }
  }

  // Fails when LaidRecipe is limited to one brick's recipe of a layout: another brick then matches nothing.
  // Fails when Groups splits a layout by brick: the laid recipe's row holds one brick's recipe, not all eleven.
  [Theory]
  [InlineData("iiex:molten canal (straight, colored brick)")]
  [InlineData("iiex:molten canal (straight, fire brick)")]
  public void Either_brick_laid_matches_and_selects_the_one_straight_row(
    string name
  ) {
    using WindowRig rig = EnglishRig();
    GridRecipe recipe = shared.World.World.GridRecipes.First(r =>
      r.Name.ToString() == name
    );
    BlockEntityWorkbench bench = Laid(recipe);
    TestPlayer player = TestPlayer.Create(shared.World);

    Assert.Same(recipe, bench.LaidRecipe(player.Player));
    IReadOnlyList<GridRecipe> row = Assert.Single(
      WorkbenchPatterns.Groups(shared.World.World, Canal),
      g => g.Contains(recipe)
    );
    Assert.Equal(11, row.Count);
  }

  // Fails when the stroke counter is keyed to another diagram: its own diagram in the slot then matches nothing.
  [Fact]
  public void The_bench_crafts_the_stroke_counter_from_its_slot() {
    GridRecipe counter = Recipe(StrokeCounter);
    BlockEntityWorkbench bench = Laid(counter, diagram: false);
    bench.Inventory[BlockEntityWorkbench.DiagramSlot].Itemstack = new ItemStack(
      shared.World.World.GetItem(
        new AssetLocation("iiex:diagram-strokecounter")
      )
    );
    TestPlayer player = TestPlayer.Create(shared.World);

    Assert.Same(counter, bench.LaidRecipe(player.Player));
    player.Interact(bench.Pos, null, seconds: 2.2f);

    ItemStack made = Assert.Single(Made(bench, player));
    Assert.Equal("iiex:strokecounter", made.Collectible.Code.ToString());
    Assert.False(bench.Inventory[BlockEntityWorkbench.DiagramSlot].Empty);
  }

  // Fails when TryCraft drops the sequence refusal: the Craft button then makes the canal's straight with no hammer.
  [Fact]
  public void The_Craft_button_refuses_a_sequenced_bill() {
    BlockEntityWorkbench bench = Laid(Recipe(Straight));
    TestPlayer player = TestPlayer.Create(shared.World);

    Assert.False(bench.TryCraft(player.Player));
    Assert.Empty(Made(bench, player));
    Assert.False(bench.Inventory[BlockEntityWorkbench.DiagramSlot].Empty);
  }

  // Fails when the run shifts the diagram's slot with the grid cells: a small keyed bill laid off the top left then
  // reads slot 42 and is never worked.
  [Fact]
  public void A_small_keyed_bill_laid_off_the_top_left_is_worked_under_the_hammer() {
    GridRecipe keyed = Recipe(Flywheel).Clone();
    keyed.Name = Recipe(Flywheel).Name;
    keyed.Attributes = new Vintagestory.API.Datastructures.JsonObject(
      Newtonsoft.Json.Linq.JObject.FromObject(new { diagram = Canal })
    );
    IList<GridRecipe> recipes = shared.World.World.GridRecipes;
    recipes.Insert(0, keyed);
    try {
      BlockEntityWorkbench bench = EmptyBench();
      CraftOrder order = bench
        .Orders(shared.World.World)
        .Single(o => ReferenceEquals(o.Grid, keyed));
      foreach (CraftInput input in order.Inputs) {
        ItemStack laid = input.Ingredient.ResolvedItemStack.Clone();
        laid.StackSize = input.Ingredient.Quantity;
        bench
          .Inventory[
            input.Slot == BlockEntityWorkbench.DiagramSlot
              ? input.Slot
              : input.Slot + 12
          ]
          .Itemstack = laid;
      }
      TestPlayer player = TestPlayer.Create(shared.World);
      var hammer = new ItemStack(
        shared.World.World.GetItem(new AssetLocation("game:hammer-copper"))
      );

      player.Interact(bench.Pos, hammer, seconds: 2.2f);

      Assert.Equal(
        FlywheelOutput,
        Assert.Single(Made(bench, player)).Collectible.Code.ToString()
      );
      Assert.Equal(
        1,
        bench.Inventory[BlockEntityWorkbench.DiagramSlot].StackSize
      );
    } finally {
      recipes.Remove(keyed);
    }
  }

  #endregion
}

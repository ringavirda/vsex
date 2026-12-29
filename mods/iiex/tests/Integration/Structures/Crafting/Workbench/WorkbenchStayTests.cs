using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Crafting;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every laid part stays on the bench until the finished piece replaces it, and is given back once.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchStayTests(WorkbenchStayTests.BenchWorld shared)
  : IClassFixture<WorkbenchStayTests.BenchWorld> {
  /// <summary>The loaded game, its recipes and sequences, and the match gate, shared by every case.</summary>
  public sealed class BenchWorld : IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    public BenchWorld() => CraftSequenceGate.Register(World.Api.Event);

    public void Dispose() => World.Dispose();
  }

  private ItemStack Fitting(CraftingRecipeIngredient ingredient) {
    if (ingredient.ResolvedItemStack != null)
      return ingredient.ResolvedItemStack.Clone();
    IWorldAccessor world = shared.World.World;
    foreach (
      CollectibleObject candidate in world
        .Items.Cast<CollectibleObject>()
        .Concat(world.Blocks)
    )
      if (
        candidate?.Code != null
        && new ItemStack(candidate) is { } stack
        && ingredient.SatisfiesAsIngredient(stack, false)
      )
        return stack;
    throw new InvalidOperationException($"nothing fits {ingredient.Code}");
  }

  private sealed record Placed(BlockEntityWorkbench Bench, TestPlayer Player);

  private Placed Bench(string name) {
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
      ItemStack laid = Fitting(input.Ingredient);
      laid.StackSize = input.Ingredient.Quantity;
      bench.Inventory[input.Slot].Itemstack = laid;
    }

    return new Placed(bench, TestPlayer.Create(world));
  }

  // Fails when a step of any bench sequence names a pile to take off the top: every laid part stays until the
  // finished piece replaces it.
  [Fact]
  public void No_bench_step_takes_a_pile_off_the_top() {
    var hiding = new List<string>();
    foreach (
      CraftSequence sequence in CraftSequenceRegistry.Shared.Sequences(
        BlockEntityWorkbench.Machine
      )
    )
      for (int n = 0; n < sequence.Steps.Length; n++)
        if (sequence.Steps[n].Uses.Length > 0)
          hiding.Add($"{sequence.Recipe} step {n + 1}");

    Assert.Empty(hiding);
  }

  private ItemStack Tool(string pattern) =>
    new(
      shared.World.World.Items.First(i =>
        i.Code != null && WildcardUtil.Match(pattern, i.Code.ToString())
      )
    );

  private void Work(Placed placed, CraftStep step, float seconds = 40f) {
    BlockEntityWorkbench bench = placed.Bench;
    placed.Player.HoldOffHand(step.Offhand == null ? null : Tool(step.Offhand));
    placed.Player.Hold(step.Tool == null ? null : Tool(step.Tool));
    int at = bench.SequenceStep;
    if (!bench.BeginWork(placed.Player.Player))
      return;
    for (
      float held = 0.1f;
      held <= seconds
        && bench.SequenceStep == at
        && !bench.OutputShown
        && bench.Work(held, placed.Player.Player);
      held += 0.1f
    ) { }
    bench.EndWork();
  }

  private static string[] Stacks(IEnumerable<ItemStack?> stacks) =>
    [
      .. stacks
        .OfType<ItemStack>()
        .GroupBy(s => s.Collectible.Code.ToString())
        .Select(g => $"{g.Key} x{g.Sum(s => s.StackSize)}")
        .Order(),
    ];

  private static string[] InSlots(BlockEntityWorkbench bench) =>
    Stacks(
      Enumerable
        .Range(0, bench.Inventory.Count)
        .Select(i => bench.Inventory[i].Itemstack)
    );

  private static bool IsTool(CraftSequence sequence, ItemStack stack) =>
    sequence.Steps.Any(s =>
      new[] { s.Tool, s.Offhand }.Any(p =>
        p != null && WildcardUtil.Match(p, stack.Collectible.Code.ToString())
      )
    );

  private static string[] Pocketed(CraftSequence sequence, TestPlayer player) =>
    Stacks(
      player
        .Hotbar.Select(s => s.Itemstack)
        .Where(s => s != null && !IsTool(sequence, s))
    );

  // Fails when the fettled standard leaves the grid with its step: the wrench step then bolts nothing, or the
  // standard is paid at the first step and again at the last.
  [Theory]
  [InlineData("iiex:ladle", "iiex:cast-ladle-standard")]
  [InlineData("iiex:ladle support", "iiex:cast-ladlesupport-standard")]
  public void The_ladle_standard_stays_in_the_grid_until_the_bolting_makes_the_piece(
    string recipe,
    string standard
  ) {
    Placed placed = Bench(recipe);
    CraftSequence sequence = CraftSequenceRegistry.Shared.Sequence(
      BlockEntityWorkbench.Machine,
      recipe
    )!;

    Work(placed, sequence.Steps[0]);

    Assert.Equal(1, placed.Bench.SequenceStep);
    Assert.Contains(
      Stacks(placed.Bench.GridSlotArray.Select(s => s.Itemstack)),
      s => s.StartsWith(standard + " x", StringComparison.Ordinal)
    );

    Work(placed, sequence.Steps[1]);

    Assert.DoesNotContain(
      Stacks(placed.Bench.GridSlotArray.Select(s => s.Itemstack)),
      s => s.StartsWith(standard, StringComparison.Ordinal)
    );
    Assert.NotEmpty(
      Stacks(placed.Bench.OutputSlotArray.Select(s => s.Itemstack))
    );
  }

  // Fails when a vice order whose blank several routes take does not name its own route (mutant: Picked returns the
  // blank as it is).
  [Fact]
  public void An_order_of_a_shared_blank_names_its_route() {
    IWorldAccessor world = shared.World.World;
    var bench = new BlockEntityWorkbench();
    int sharing = 0;
    foreach (CraftOrder order in bench.Orders(world)) {
      if (ViceRoutes.Sequence(order.Recipe) == null)
        continue;
      ItemStack? blank = Assert
        .Single(order.Inputs)
        .Ingredient.ResolvedItemStack;
      string? route = blank?.Attributes.GetString(WorkProgress.RouteKey);
      if (blank == null)
        continue;
      ItemStack plain = blank.Clone();
      plain.Attributes.RemoveAttribute(WorkProgress.RouteKey);
      bool several = ViceRoutes.Offered(world, plain).Count > 1;
      Assert.Equal(several ? order.Recipe : null, route);
      sharing += several ? 1 : 0;
    }

    Assert.True(sharing > 1, $"{sharing} orders share a blank");
  }

  // Fails when a click, a cancelled hold or a broken bench at any step pays out a laid part early or twice: it leaves the grid
  // before the last step, the hand takes one, or breaking the bench drops other than what the slots hold.
  [Fact]
  public void A_laid_part_is_given_back_once_at_every_step() {
    var wrong = new List<string>();
    foreach (
      CraftSequence sequence in CraftSequenceRegistry.Shared.Sequences(
        BlockEntityWorkbench.Machine
      )
    ) {
      if (sequence.Steps.Length < 2)
        continue;
      for (int n = 0; n < sequence.Steps.Length; n++) {
        Placed placed = Bench(sequence.Recipe);
        string[] bill = InSlots(placed.Bench);
        for (int k = 0; k < n; k++)
          Work(placed, sequence.Steps[k]);
        string at = $"{sequence.Recipe} at step {n + 1}";
        if (placed.Bench.SequenceStep != n) {
          wrong.Add($"{at}: reached step {placed.Bench.SequenceStep}");
          continue;
        }

        placed.Player.Interact(placed.Bench.Pos, null, seconds: 0f);
        if (!bill.SequenceEqual(InSlots(placed.Bench)))
          wrong.Add($"{at}: a click changed the slots");
        if (Pocketed(sequence, placed.Player).Length > 0)
          wrong.Add($"{at}: a click gave the player a part");

        Work(placed, sequence.Steps[n], seconds: 0.2f);
        if (placed.Bench.SequenceStep != n)
          wrong.Add($"{at}: a cancelled hold moved the step");
        if (!bill.SequenceEqual(InSlots(placed.Bench)))
          wrong.Add($"{at}: a cancelled hold changed the slots");
        if (Pocketed(sequence, placed.Player).Length > 0)
          wrong.Add($"{at}: a cancelled hold gave the player a part");

        string[] inSlots = InSlots(placed.Bench);
        shared.World.Drops.Clear();
        placed.Bench.OnBlockBroken();
        if (!inSlots.SequenceEqual(Stacks(shared.World.Drops)))
          wrong.Add($"{at}: a broken bench dropped other than its slots");
      }

      Placed done = Bench(sequence.Recipe);
      foreach (CraftStep step in sequence.Steps)
        Work(done, step);
      string[] made =
      [
        .. Stacks(done.Bench.OutputSlotArray.Select(s => s.Itemstack)),
        .. Pocketed(sequence, done.Player),
      ];
      string[] inSlotsDone = InSlots(done.Bench);
      shared.World.Drops.Clear();
      done.Bench.OnBlockBroken();
      if (!inSlotsDone.SequenceEqual(Stacks(shared.World.Drops)))
        wrong.Add(
          $"{sequence.Recipe} finished: a broken bench dropped other than its slots"
        );
      if (made.Length == 0)
        wrong.Add($"{sequence.Recipe} finished: nothing made");
    }

    Assert.True(wrong.Count == 0, string.Join("\n", wrong));
  }
}

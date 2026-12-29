using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.Items;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.GameContent.Mechanics;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>iiex's craft chain, walked from the codes a player takes from the world and the kit in
/// <c>craft-kit.json</c>: every creative-tab kind is reached and every recipe can fire. The rule is
/// <see cref="CraftWalk"/>'s; the reds still awaiting a build are in <c>craft-walk.json</c>, each
/// naming the task that clears it.</summary>
[Collection(ItemViewsCollection.Name)]
[GuardOf(typeof(CraftWalk), nameof(CraftWalk.Run))]
public class CraftWalkGuards(ITestOutputHelper output) {
  private const int Shards = 4;

  private static readonly string[] FocusPrefixes =
  [
    "iiex:casting-floorflask-",
    "iiex:casting-longflask-",
    "iiex:casting-smallflask-",
    "iiex:molten-canal-",
    "iiex:pipe-riveted-",
    "iiex:mpenergy-disengagingcoupling-",
    "iiex:file",
    "iiex:scraper",
    "iiex:calipers",
    "iiex:brace",
    "iiex:handdrill",
    "iiex:bearing-plain",
    "iiex:bush",
    "iiex:pattern-bushblankbrass",
    "iiex:vice",
    "iiex:legvice",
    "iiex:gearblank",
    "iiex:turnedrod",
    "iiex:shaper-saddle",
    "iiex:lathe-crossslide",
    "iiex:bored-flywheellarge-boss",
    "iiex:flywheellarge-boss",
    "iiex:stock-pile4",
    "iiex:stock-rodpile",
    "iiex:bolt",
    "iiex:riveting",
    "iiex:trowel",
  ];

  private static readonly Lazy<CraftWalk.Result> Focused = new(() =>
    WalkIiex(Focus).Result
  );

  /// <summary>The products whose crafting <see cref="WalkedResult"/> carries: the ones the tests that
  /// read it name.</summary>
  private static bool Focus(string output) =>
    output.Contains("twintubblower", StringComparison.Ordinal)
    || FocusPrefixes.Any(p =>
      output.StartsWith(p, StringComparison.Ordinal)
      || output.StartsWith("core:" + p, StringComparison.Ordinal)
    );

  /// <summary>The walk of iiex crafting only the products the tests reading it name, run once; every
  /// other finding of the walk is in it whole. The crafting of the rest is the shards'.</summary>
  internal static CraftWalk.Result WalkedResult => Focused.Value;

  private static string Invariants =>
    Path.Combine(RepoPaths.Mod("iiex"), "tests", "Invariants");

  /// <summary>Loads iiex as the game and its recipes. <c>LoadRecipes</c> runs <c>OnLoaded</c> on
  /// every collectible a load left without its api, and vanilla's world generation hooks and
  /// prospecting picks fail there for want of the world generation assets the harness does not
  /// load, so every api is set first.</summary>
  internal static TestWorld LoadWithRecipes(Action<string, double>? lap = null) {
    var watch = Stopwatch.StartNew();
    TestWorld world = ItemViewsCollection.LoadIiex();
    lap?.Invoke("world load", watch.Elapsed.TotalSeconds);
    watch.Restart();
    (string, int)[] game = JobCounts();
    AddRecipes(world);
    Assert.Equal(game, JobCounts());
    lap?.Invoke("LoadRecipes", watch.Elapsed.TotalSeconds);
    return world;
  }

  /// <summary>Loads the recipes of a world <see cref="ItemViewsCollection.LoadIiex"/> loaded, after
  /// setting every collectible's api (see <see cref="LoadWithRecipes"/>).</summary>
  internal static void AddRecipes(TestWorld world) {
    var watch = Stopwatch.StartNew();
    foreach (
      CollectibleObject collectible in world
        .World.Items.Where(i => i?.Code != null)
        .Cast<CollectibleObject>()
        .Concat(world.World.Blocks.Where(b => b is { Id: not 0 }))
    )
      ReflectionHelpers.SetField(collectible, "api", world.Api);
    world.LoadRecipes();
    CraftSequenceLoader.Load(world.Api);
    // A casting job naming a metal is refused without the metals LoadIiex cleared.
    try {
      MetalCatalogueLoader.Load(world.Api);
      Assert.Empty(JobLoader.Load(world.Api).Errors);
    } finally {
      ItemViewsCollection.Reseed();
    }
    ItemViewsCollection.LogLoad("recipes", watch.Elapsed.TotalSeconds);
  }

  private static (string, int)[] JobCounts() =>
    [
      .. JobRegistry
        .Shared.Machines.Select(m =>
          (m.Key, JobRegistry.Shared.JobsOf(m.Key).Count)
        )
        .Order(),
    ];

  /// <summary>Registers and starts the mechanical power mod the walk's placed machines join.</summary>
  internal static void StartPower(TestWorld world) {
    var power = new MechanicalPowerMod();
    world.Mods.Register(power);
    power.Start(world.Api);
  }

  // The walk lays an ingredient's own stack, and a square bar with no grade is No. 1, which joins no pile.
  private static void GradePileBars(TestWorld world) {
    foreach (GridRecipe recipe in world.World.GridRecipes) {
      CraftingRecipeIngredient?[] bill = recipe.ResolvedIngredients!;
      for (int i = 0; i < bill.Length; i++) {
        if (
          bill[i] is not { ResolvedItemStack: { } bar } ingredient
          || bar.Collectible is not ItemSquareBar
          || bar.Collectible.MatchesForCrafting(bar, recipe, ingredient)
        )
          continue;
        bill[i] = ingredient.Clone();
        bill[i]!.ResolvedItemStack!.Attributes.SetInt(Grades.Attribute, 2);
      }
    }
  }

  /// <summary>The walk reads jobs from the shared registry, so a machine left without one there would go
  /// unwalked. A machine the alpha withholds (<see cref="IiexReleases.LaterCodes"/>) may have none.</summary>
  internal static void EveryMachineHasAJob() {
    Premise.NotEmpty(JobRegistry.Shared.Machines, "job machines");
    foreach (
      JobMachine machine in JobRegistry.Shared.Machines.Where(m =>
        !m.Blocks.All(b =>
          IiexReleases.LaterCodes.Contains(new AssetLocation(b).Path)
        )
      )
    )
      Premise.NotEmpty(
        JobRegistry.Shared.JobsOf(machine.Key),
        $"jobs of {machine.Key}"
      );
  }

  private static (
    CraftWalk.Result Result,
    double Seconds,
    string Load
  ) WalkIiex(System.Func<string, bool>? owns) {
    var load = new System.Collections.Generic.List<string>();
    var watch = Stopwatch.StartNew();
    Premise.NotEmpty(
      Directory.GetFiles(Invariants, "craft-*.json"),
      "craft walk kit and rows"
    );
    using TestWorld world = LoadWithRecipes(
      (step, seconds) => load.Add($"{step}: {seconds:F1} s")
    );
    EveryMachineHasAJob();
    StartPower(world);
    GradePileBars(world);
    CraftWalk.Result result = CraftWalk.Run(
      world,
      "iiex",
      Path.Combine(Invariants, "craft-kit.json"),
      Path.Combine(Invariants, "craft-walk.json"),
      owns
    );
    return (
      result,
      watch.Elapsed.TotalSeconds,
      string.Join(Environment.NewLine, load)
    );
  }

  private void WalkShard(int shard) {
    (CraftWalk.Result result, double seconds, string load) = WalkIiex(
      CraftWalk.Shard(shard, Shards)
    );
    output.WriteLine(result.ToString());
    output.WriteLine(load);
    output.WriteLine(result.Timings());
    output.WriteLine($"walk seconds: {seconds:F1}");

    Assert.True(result.Findings.Count == 0, string.Join("\n", result.Findings));
  }

  // Fail when a Produces in IiexChecks loses an input or a craft-walk.json row is deleted: the walk
  // then lists the kind or recipe. The four shards craft the recipes between them.
  [Fact]
  public void Walk_shard_0() => WalkShard(0);

  [Fact]
  public void Walk_shard_1() => WalkShard(1);

  [Fact]
  public void Walk_shard_2() => WalkShard(2);

  [Fact]
  public void Walk_shard_3() => WalkShard(3);

  // Fails when a grid recipe makes the retired tall hopper, or none makes the cold blast top.
  [Fact]
  public void The_charging_door_is_crafted_and_the_tall_hopper_is_not() {
    using TestWorld world = LoadWithRecipes();

    string[] outputs =
    [
      .. world
        .World.GridRecipes.Select(r =>
          r.Output?.ResolvedItemStack?.Collectible.Code.ToString()
        )
        .OfType<string>(),
    ];

    Assert.Contains(outputs, c => c.StartsWith("iiex:furnace-coldblasttop"));
    Assert.DoesNotContain(outputs, c => c.StartsWith("iiex:hopper-tall"));
  }

  // Fails when the boltblank or screwplate anvil recipe is dropped: the walk then lists the kind unreached,
  // since neither the vice bench nor the riveter makes them.
  [Fact]
  public void The_bolt_blank_and_the_screw_plate_are_reached_at_the_anvil() {
    Assert.Empty(
      WalkedResult.Findings.Where(f =>
        f.Contains("iiex:boltblank", StringComparison.Ordinal)
        || f.Contains("iiex:screwplate-iron", StringComparison.Ordinal)
      )
    );
  }
}

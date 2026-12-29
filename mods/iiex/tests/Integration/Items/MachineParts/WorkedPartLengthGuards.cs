using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A worked part is never longer than the blank it is worked from, on every vice and bench route of one
/// blank and every machining job.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkedPartLengthGuards(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const float Slack = 0.05f;

  // Drawn longer on purpose: the feed screw (length unsettled), first pieces of machines drawn as they stand, the
  // shaft pattern until it is redrawn from its record, the shuttle cast as plate and rack bars side by side.
  private static readonly string[] Excepted =
  [
    "iiex:turnedrod-iron -> iiex:feedscrew",
    "iiex:castsoleplate-full -> iiex:mpenergy-takeoff-n",
    "game:metalplate-iron -> iiex:furnace-cupolahearth-n",
    "iiex:patternboard -> iiex:pattern-castshaft",
    "iiex:cast-breastwheel-shuttle -> iiex:breastwheel-shuttle",
  ];

  /// <summary>The longest side of a stack's shape, in voxels, as the bench lays it; null when it draws nothing.</summary>
  private float? Length(ItemStack stack) {
    if (BenchPiece.Bounds(shared.World.Api, stack) is not { } box)
      return null;
    return new[]
      {
        box.Max.X - box.Min.X,
        box.Max.Y - box.Min.Y,
        box.Max.Z - box.Min.Z,
      }.Max() * 16f;
  }

  private ItemStack? Stack(string code) {
    var location = new AssetLocation(code);
    IWorldAccessor world = shared.World.World;
    if (world.GetItem(location) is { } item)
      return new ItemStack(item);
    return world.GetBlock(location) is { } block ? new ItemStack(block) : null;
  }

  /// <summary>One line per pair whose product is longer than its input; <paramref name="pairs"/> counts the pairs
  /// read.</summary>
  private List<string> Longer(out int pairs) {
    BenchShapes.Install();
    var found = new List<string>();
    var seen = new HashSet<string>();
    void Check(ItemStack? input, ItemStack? output) {
      if (input == null || output == null)
        return;
      string name = $"{input.Collectible.Code} -> {output.Collectible.Code}";
      if (
        Length(input) is not { } from
        || Length(output) is not { } to
        || !seen.Add(name)
      )
        return;
      if (to > from + Slack)
        found.Add($"{name}: {to:0.00} against {from:0.00}");
    }

    foreach (GridRecipe route in shared.World.World.GridRecipes) {
      if (
        CraftSequenceRegistry.Shared.Sequence(
          "workbench",
          route.Name?.ToString()
        ) == null
        || route.ResolvedIngredients?.Count(i => i != null) != 1
      )
        continue;
      Check(
        route.ResolvedIngredients.First(i => i != null)!.ResolvedItemStack,
        route.Output.ResolvedItemStack
      );
    }

    foreach (ResolvedJob route in ViceRoutes.All(shared.World.World))
      foreach (
        ItemStack blank in route.Piece.ResolvedItemStack is { } single
          ? [single]
          : shared
            .World.World.Collectibles.Where(c => c.Code != null)
            .Select(c => new ItemStack(c))
            .Where(route.Takes)
            .ToArray()
      )
        Check(blank, route.Output.ResolvedItemStack);

    foreach (MachiningJobFiles.Row job in MachiningJobFiles.All)
      Check(Stack(job.Input), Stack(job.Output));

    pairs = seen.Count;
    return found;
  }

  // Fails when a vice, bench or machining product is drawn longer than its blank (mutant: the cast shaft blank
  // restored to its 16.26 shape, shorter than the 22 voxel shaft made from it).
  [Fact]
  public void No_worked_product_is_longer_than_its_input() {
    List<string> longer = Longer(out int pairs);
    bool Excuses(string line) => Excepted.Any(e => line.StartsWith(e + ":"));

    Assert.True(pairs >= 60, $"only {pairs} pairs read");
    Assert.True(
      longer.All(Excuses),
      string.Join("\n", longer.Where(l => !Excuses(l)))
    );
    Assert.Equal(
      [.. Excepted.Order()],
      [.. Excepted.Where(e => longer.Any(l => l.StartsWith(e + ":"))).Order()]
    );
  }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex smithing plan can be forged from the stock the handbook names: the voxels plus one
/// per extra piece fit the ingots' 42 each.</summary>
[Collection(ItemViewsCollection.Name)]
public class SmithingPlanGuards(SmithingPlanGuards.PlanWorld shared)
  : IClassFixture<SmithingPlanGuards.PlanWorld> {
  /// <summary>The loaded game and its recipes, shared by every case.</summary>
  public sealed class PlanWorld : IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    public void Dispose() => World.Dispose();
  }

  private const int IngotVoxels = 42;

  /// <summary>The finding for a plan of <paramref name="voxels"/> voxels in <paramref name="pieces"/> pieces
  /// forged from <paramref name="stock"/> voxels of ingredient; empty when it can be forged.</summary>
  public static string? Finding(
    string recipe,
    int voxels,
    int pieces,
    int stock
  ) {
    int ingots = (voxels + stock - 1) / stock;
    int room = IngotVoxels * ingots;
    int need = voxels + pieces - 1;
    if (need > room)
      return $"{recipe}: {voxels} voxels in {pieces} pieces need {need}, the {ingots} ingots stated hold {room}";
    return null;
  }

  /// <summary>The 6-connected components of the filled cells of <paramref name="voxels"/>, layer on y.</summary>
  public static int Pieces(bool[,,] voxels) {
    var seen = new HashSet<(int, int, int)>();
    int pieces = 0;
    int[] step = [1, -1];
    for (int x = 0; x < voxels.GetLength(0); x++)
      for (int y = 0; y < voxels.GetLength(1); y++)
        for (int z = 0; z < voxels.GetLength(2); z++) {
          if (!voxels[x, y, z] || !seen.Add((x, y, z)))
            continue;
          pieces++;
          var todo = new Stack<(int X, int Y, int Z)>();
          todo.Push((x, y, z));
          while (todo.Count > 0) {
            (int cx, int cy, int cz) = todo.Pop();
            foreach (int d in step)
              foreach (
                (int nx, int ny, int nz) in new[]
                {
            (cx + d, cy, cz),
            (cx, cy + d, cz),
            (cx, cy, cz + d),
                }
              )
                if (
                  nx >= 0
                  && ny >= 0
                  && nz >= 0
                  && nx < voxels.GetLength(0)
                  && ny < voxels.GetLength(1)
                  && nz < voxels.GetLength(2)
                  && voxels[nx, ny, nz]
                  && seen.Add((nx, ny, nz))
                )
                  todo.Push((nx, ny, nz));
          }
        }
    return pieces;
  }

  private static int Count(bool[,,] voxels) =>
    voxels.Cast<bool>().Count(v => v);

  // Fails when an iiex smithing plan holds more than its stated ingots allow, as a band plan with a gap voxel.
  [Fact]
  public void Every_iiex_plan_can_be_forged_from_its_stated_stock() {
    List<string> findings = [];
    foreach (
      SmithingRecipe recipe in Premise.NotEmpty(
        shared.World.SmithingRecipes.Where(r =>
          r.Output?.Code?.Domain == "iiex"
        ),
        "iiex smithing recipes"
      )
    ) {
      string name = $"{recipe.Name} -> {recipe.Output.Code}";
      ItemStack ingredient =
        recipe.Ingredient?.ResolvedItemStack
        ?? throw new InvalidOperationException(
          $"{name}: ingredient not resolved"
        );
      IAnvilWorkable workable =
        ingredient.Collectible.GetCollectibleInterface<IAnvilWorkable>()
        ?? throw new InvalidOperationException(
          $"{name}: ingredient is not workable"
        );
      if (
        Finding(
          name,
          Count(recipe.Voxels),
          Pieces(recipe.Voxels),
          workable.VoxelCountForHandbook(ingredient)
        ) is { } finding
      )
        findings.Add(finding);
    }

    Assert.True(findings.Count == 0, string.Join(" | ", findings));
  }

  // Fails when Pieces counts diagonal cells as joined, or ignores a gap between layers.
  [Fact]
  [PlantedDefect(typeof(SmithingPlanGuards), nameof(Pieces))]
  public void Pieces_are_the_six_connected_components() {
    var v = new bool[16, 6, 16];
    v[0, 0, 0] = v[1, 0, 1] = true;
    v[5, 0, 5] = v[5, 1, 5] = true;
    v[9, 0, 9] = v[9, 2, 9] = true;

    Assert.Equal(5, Pieces(v));
  }

  // Fails when the bound drops the one-per-extra-piece term, or reads the ingot count wrongly.
  [Theory]
  [InlineData(40, 2, 42, false)]
  [InlineData(42, 2, 42, true)]
  [InlineData(40, 1, 42, false)]
  [InlineData(41, 1, 42, false)]
  [InlineData(42, 1, 42, false)]
  [InlineData(50, 1, 81, true)]
  [InlineData(80, 3, 42, false)]
  [InlineData(83, 3, 42, true)]
  [InlineData(60, 2, 81, true)]
  [PlantedDefect(typeof(SmithingPlanGuards), nameof(Finding))]
  public void The_bound_holds_pieces(
    int voxels,
    int pieces,
    int stock,
    bool finds
  ) {
    Assert.Equal(finds, Finding("r", voxels, pieces, stock) is not null);
  }
}

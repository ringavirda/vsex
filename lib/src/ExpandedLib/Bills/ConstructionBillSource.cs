using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace ExpandedLib.Bills;

/// <summary>The stage-built blocks and the multiblock structures as edges, listed under Erecting:
/// the placed frame's own recipe or else its registered frame (<see cref="BillSources.RegisterFrame"/>), the stacks of every stage that is not optional, each cell's block and the structure's fittings. The
/// first stage, which a placed block stands at, is paid by the frame where there is one. A
/// structure belongs to the block at its origin cell; any other block that draws the same structure is a
/// part of it, its edge its own frame and stages alone.</summary>
/// <remarks>A refit is an edge of its own under <c>domain:refit-name</c>, its diagram kept, and is no part of the
/// machine's.</remarks>
internal sealed class ConstructionBillSource : IBillSource {
  private const string RccBehaviorName = "ExRightClickConstructable";
  private const string StructureAttribute = "multiblockStructure";
  private static readonly AssetLocation Air = new("game:air");
  private static readonly AssetLocation Filler = new("exlib:structurefiller");

  public IEnumerable<BillEdge> Edges(IWorldAccessor world) {
    Dictionary<string, List<GridRecipe>> frames = world
      .GridRecipes.Where(r => r.Output?.ResolvedItemStack != null)
      .GroupBy(r => AsNorth(r.Output.ResolvedItemStack.Collectible))
      .ToDictionary(g => g.Key, g => g.ToList());

    Dictionary<AssetLocation, MultiblockStructure> structures = [];
    foreach (Block block in world.Blocks)
      if (
        block?.Code != null
        && block.Attributes?[StructureAttribute].Exists == true
      )
        structures[block.Code] = block
          .Attributes[StructureAttribute]
          .AsObject<MultiblockStructure>();

    var masonry = new Masonry(world);
    var refits = new HashSet<string>();
    foreach (Block block in world.Blocks) {
      if (block?.Code == null)
        continue;
      ExConstructionStage[]? stages = block
        .BlockEntityBehaviors?.FirstOrDefault(b => b.Name == RccBehaviorName)
        ?.properties?["stages"].AsObject<ExConstructionStage[]>(null);
      MultiblockStructure? structure = structures.GetValueOrDefault(block.Code);
      if (stages == null && structure == null)
        continue;
      string code = block.Code.ToString();
      var inputs = new List<BillInput>();
      List<GridRecipe>? frame = frames.GetValueOrDefault(AsNorth(block));
      string? changed = frame == null ? BillSources.FrameOf(block.Code) : null;
      if (frame != null)
        inputs.AddRange(Frame(frame));
      else if (changed != null)
        inputs.Add(new BillInput(changed, 1));
      foreach (
        ExConstructionStage stage in (stages ?? []).Skip(
          frame == null && changed == null ? 0 : 1
        )
      ) {
        if (stage.Optional)
          continue;
        Take(inputs, stage);
      }
      if (structure != null && !IsPart(structure, block, structures.Keys)) {
        inputs.AddRange(Cells(structure, block, masonry));
        inputs.AddRange(BillSources.FittingsOf(block.Code));
      }
      yield return new BillEdge(
        code,
        1,
        BillDepartment.Erecting,
        Sum(inputs),
        [],
        "",
        stages == null ? "structure" : "construction"
      );
      foreach (ExRefit refit in RefitLists.Shipped(block))
        if (refits.Add(RefitLists.BillOf(refit)))
          yield return RefitEdge(refit);
    }
    foreach (BillEdge edge in masonry.Edges)
      yield return edge;
  }

  private static void Take(List<BillInput> inputs, ExConstructionStage stage) {
    foreach (ExConstructionIngredient ing in stage.RequireStacks ?? [])
      if (ing.Code != null)
        inputs.Add(
          new BillInput(
            Wild(ing.Code.ToString()),
            ing.Quantity,
            BillUse.Consumed,
            ing
          )
        );
    if (!string.IsNullOrEmpty(stage.Tool))
      GridBillSource.Keep(inputs, stage.Tool);
  }

  private static BillEdge RefitEdge(ExRefit refit) {
    var inputs = new List<BillInput>();
    GridBillSource.Keep(inputs, refit.Diagram);
    foreach (ExConstructionStage stage in refit.Stages)
      Take(inputs, stage);
    return new BillEdge(
      refit.NameKey,
      1,
      BillDepartment.Erecting,
      Sum(inputs),
      [],
      "",
      "refit"
    );
  }

  // A recipe may craft any side of a block; the block turned any way is made by it.
  private static string AsNorth(CollectibleObject made) =>
    (made is Block block ? ConstructionSides.North(block) : null)?.ToString()
    ?? made.Code.ToString();

  // The first recipe's inputs, each taking what any recipe of the same quantities has in its place.
  private static IReadOnlyList<BillInput> Frame(List<GridRecipe> recipes) {
    List<BillInput>[] read = [.. recipes.Select(GridBillSource.Inputs)];
    return Masonry.Merge([.. read.Where(i => Masonry.Alike(i, read[0]))]);
  }

  private static string Wild(string code) =>
    Regex.Replace(code, @"\{[^}]*\}", "*");

  private static bool IsOrigin(Vec4i cell) =>
    cell.X == 0 && cell.Y == 0 && cell.Z == 0;

  // The drawing names the block's north variant; the game turns the drawing with the block.
  private static bool IsNamed(AssetLocation selector, Block block) =>
    WildcardUtil.Match(selector, block.Code)
    || (
      ConstructionSides.North(block) is { } north
      && WildcardUtil.Match(selector, north)
    );

  private static bool IsPart(
    MultiblockStructure structure,
    Block block,
    IEnumerable<AssetLocation> structured
  ) =>
    structure.Offsets.FirstOrDefault(IsOrigin) is { } origin
    && structure.BlockNumbers.FirstOrDefault(b => b.Value == origin.W).Key
      is { } selector
    && !IsNamed(selector, block)
    && structured.Any(s => WildcardUtil.Match(selector, s));

  /// <summary>What the cells of a structure take of its builder: each part once for its cell, a laid
  /// cell the cheapest block that passes, and one band or hoop for each joined course of a level that
  /// has a cell to be bound. Air, the fillers the parts place and the block's own cell take nothing.</summary>
  private static List<BillInput> Cells(
    MultiblockStructure structure,
    Block owner,
    Masonry masonry
  ) {
    var cells = new List<BillInput>();
    var bound = new Dictionary<(int X, int Y, int Z), string?>();
    foreach ((AssetLocation selector, int number) in structure.BlockNumbers) {
      if (WildcardUtil.Match(selector, Air))
        continue;
      bool placed = WildcardUtil.Match(selector, Filler);
      bool named = IsNamed(selector, owner);
      Masonry.Lay? lay = placed ? null : masonry.Of(selector.ToString());
      foreach (Vec4i cell in structure.Offsets.Where(o => o.W == number)) {
        bound[(cell.X, cell.Y, cell.Z)] = lay?.Fitting;
        if (!placed && !(named && IsOrigin(cell)))
          cells.Add(
            new BillInput(
              lay?.Code ?? selector.ToString(),
              1,
              Placed: lay == null
            )
          );
      }
    }
    while (bound.Count > 0)
      cells.AddRange(
        TakeCourse(bound).Distinct().Select(f => new BillInput(f, 1))
      );
    return cells;
  }

  /// <summary>Removes one cell and all those joined to it on its level from <paramref name="cells"/>.</summary>
  /// <returns>The fittings of the cells removed.</returns>
  private static List<string> TakeCourse(
    Dictionary<(int X, int Y, int Z), string?> cells
  ) {
    var fittings = new List<string>();
    var open = new Queue<(int X, int Y, int Z)>([cells.Keys.First()]);
    while (open.TryDequeue(out (int X, int Y, int Z) at)) {
      if (!cells.Remove(at, out string? fitting))
        continue;
      if (fitting != null)
        fittings.Add(fitting);
      open.Enqueue((at.X + 1, at.Y, at.Z));
      open.Enqueue((at.X - 1, at.Y, at.Z));
      open.Enqueue((at.X, at.Y, at.Z + 1));
      open.Enqueue((at.X, at.Y, at.Z - 1));
    }
    return fittings;
  }

  private static List<BillInput> Sum(List<BillInput> inputs) =>
    [
      .. inputs
        .GroupBy(i => (i.Code, i.Use))
        .Select(g =>
          g.First() with
          {
            Quantity = g.Sum(i => i.Quantity),
            Placed = g.All(i => i.Placed),
          }
        ),
    ];
}

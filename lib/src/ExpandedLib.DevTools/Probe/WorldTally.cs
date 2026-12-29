using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary>What a saved world holds, by code: blocks, block entities and stacks, with every code the
/// loaded mods do not know; and what each machine says of itself.</summary>
internal sealed class WorldTally {
  /// <summary>Chunk columns counted.</summary>
  public int Columns { get; set; }

  /// <summary>Saved map chunks left uncounted, their worldgen unfinished.</summary>
  public int Skipped { get; set; }

  /// <summary>Blocks of the solid, fluid and decor layers, air excluded.</summary>
  public SortedDictionary<string, long> Blocks { get; } =
    new(System.StringComparer.Ordinal);

  /// <summary>Block entities, by the code of the block they stand in.</summary>
  public SortedDictionary<string, long> BlockEntities { get; } =
    new(System.StringComparer.Ordinal);

  /// <summary>Stack sizes summed, keyed <c>item &lt;code&gt;</c> or <c>block &lt;code&gt;</c>.</summary>
  public SortedDictionary<string, long> Stacks { get; } =
    new(System.StringComparer.Ordinal);

  /// <summary>Machines, keyed <c>&lt;code&gt; &lt;x,y,z&gt;</c> and valued
  /// <c>&lt;stage&gt;/&lt;last&gt; &lt;whole|open&gt; &lt;lit|out&gt;</c>; the stage field of a machine with no
  /// construction and the wholeness of one with no structure are <c>-</c>.</summary>
  public SortedDictionary<string, string> Machines { get; } =
    new(System.StringComparer.Ordinal);

  public SortedSet<string> Unknown { get; } =
    new(System.StringComparer.Ordinal);

  /// <summary>Whether <paramref name="entity"/> gets a row in <see cref="Machines"/>: a multiblock
  /// structure, or one that holds a construction.</summary>
  public static bool IsMachine(BlockEntity entity) =>
    entity is BlockEntityMultiblockStructure
    || entity.GetBehavior<ExRightClickConstructable>() != null;

  /// <summary>Writes the row of <paramref name="entity"/> as it stands now; nothing for an entity that is no
  /// machine. A structure reads whole or open as its last layout check left it.</summary>
  public void AddMachine(BlockEntity entity) {
    if (!IsMachine(entity))
      return;
    var part = entity.GetBehavior<ExRightClickConstructable>();
    string stage =
      part == null ? "-" : $"{part.CurrentCompletedStage}/{part.StageCount}";
    string whole = entity is BlockEntityMultiblockStructure structure
      ? structure.StructureComplete
        ? "whole"
        : "open"
      : "-";
    var tree = new TreeAttribute();
    entity.ToTreeAttributes(tree);
    BlockPos at = entity.Pos;
    Machines[
      $"{entity.Block?.Code?.ToString() ?? "(no block)"} {at.X},{at.Y},{at.Z}"
    ] = $"{stage} {whole} {(Burns(tree) ? "lit" : "out")}";
  }

  // A fire is saved as a bool or a count under a key "lit" or ending "Lit", a furnace core's as its state
  // "bfState", 0 while idle.
  private static bool Burns(ITreeAttribute tree) {
    foreach (KeyValuePair<string, IAttribute> pair in tree)
      if (
        pair.Key == "lit"
        || pair.Key == "bfState"
        || pair.Key.EndsWith("Lit", System.StringComparison.Ordinal)
      )
        if (pair.Value is BoolAttribute { value: true })
          return true;
        else if (pair.Value is IntAttribute { value: > 0 })
          return true;
    return false;
  }

  /// <summary>Counts <paramref name="count"/> blocks of one kind. Air counts for nothing; a missing
  /// block's placeholder is counted and listed as unknown.</summary>
  public void AddBlock(Block block, long count) {
    if (block.Id == 0 || count == 0)
      return;
    string code = block.Code?.ToString() ?? "#" + block.Id;
    if (block.IsMissing || block.Code == null)
      Unknown.Add("block " + code);
    Add(Blocks, code, count);
  }

  public void AddBlockEntity(Block? block) =>
    Add(BlockEntities, block?.Code?.ToString() ?? "(no block)", 1);

  /// <summary>Counts every stack in a tree, those in nested trees and in a stack's own attributes
  /// included. Resolves each stack against <paramref name="world"/>.</summary>
  public void AddStacks(ITreeAttribute tree, IWorldAccessor world) {
    foreach (KeyValuePair<string, IAttribute> pair in tree)
      AddStacks(pair.Value, world);
  }

  private void AddStacks(IAttribute attribute, IWorldAccessor world) {
    switch (attribute) {
      case ItemstackAttribute { value: { } stack }:
        AddStack(stack, world);
        break;
      case ITreeAttribute nested:
        AddStacks(nested, world);
        break;
      case TreeArrayAttribute { value: { } trees }:
        foreach (TreeAttribute nested in trees)
          if (nested != null)
            AddStacks(nested, world);
        break;
    }
  }

  private void AddStack(ItemStack stack, IWorldAccessor world) {
    string kind = stack.Class == EnumItemClass.Block ? "block" : "item";
    if (!stack.ResolveBlockOrItem(world) || stack.Collectible.Code == null) {
      Unknown.Add($"{kind} #{stack.Id}");
      Add(Stacks, $"{kind} #{stack.Id}", stack.StackSize);
      return;
    }
    string key = $"{kind} {stack.Collectible.Code}";
    if (stack.Collectible.IsMissing)
      Unknown.Add(key);
    Add(Stacks, key, stack.StackSize);
    if (stack.Attributes != null)
      AddStacks(stack.Attributes, world);
  }

  private static void Add(
    SortedDictionary<string, long> counts,
    string key,
    long count
  ) => counts[key] = counts.GetValueOrDefault(key) + count;

  public string ToJson() =>
    JsonConvert.SerializeObject(
      new {
        columns = Columns,
        skipped = Skipped,
        blocks = Blocks,
        blockEntities = BlockEntities,
        stacks = Stacks,
        machines = Machines,
        unknown = Unknown,
      },
      Formatting.Indented
    );
}

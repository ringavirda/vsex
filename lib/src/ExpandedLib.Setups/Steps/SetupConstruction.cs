using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Scenarios;

/// <summary>What a <c>complete</c> step's <c>to</c> and <c>materials</c> mean, read the same way by
/// the fake world and the live runner.</summary>
internal static class SetupConstruction {
  /// <summary>The last stage index <paramref name="to"/> asks for.</summary>
  /// <param name="to">A stage index, or "all", true or null for the last.</param>
  /// <param name="stages">The number of stages the construction has.</param>
  /// <exception cref="SetupFileException">The stage is not an index of the construction.</exception>
  public static int Target(JToken? to, int stages) {
    if (
      to == null
      || to.Type == JTokenType.Boolean && (bool)to
      || to.Type == JTokenType.String && (string?)to == "all"
    )
      return stages - 1;
    if (to.Type != JTokenType.Integer || (int)to < 0 || (int)to >= stages)
      throw new SetupFileException(
        $"\"to\" {to} is not a stage of a construction of {stages} stage(s), 0 to {stages - 1}."
      );
    return (int)to;
  }

  /// <summary>The number of stages of <paramref name="refit"/> that <paramref name="to"/> asks to be
  /// paid.</summary>
  /// <param name="to">0 for the mark alone, a number of stages, a stage's name, or "all", true or null for
  /// every stage.</param>
  /// <param name="refit">The refit the stages are of.</param>
  /// <exception cref="SetupFileException">The refit has no such stage.</exception>
  public static int Target(JToken? to, ExRefit refit) {
    int named =
      to?.Type == JTokenType.String
        ? Array.FindIndex(refit.Stages, s => s.Name == (string?)to)
        : -1;
    if (named >= 0)
      return named + 1;
    try {
      return Target(to, refit.Stages.Length + 1);
    } catch (SetupFileException) {
      throw new SetupFileException(
        $"\"to\" {to} is not a stage of the refit {refit.Name}: 0 to {refit.Stages.Length}, or {string.Join(", ", refit.Stages.Select(s => s.Name))}."
      );
    }
  }

  /// <summary>The refit a <c>refit</c> key names.</summary>
  /// <param name="name">The refit's full name, <c>domain:name</c>.</param>
  /// <param name="refits">The refits the block declares; empty for a block with none.</param>
  /// <param name="block">The block and cell, as the message names them.</param>
  /// <exception cref="SetupFileException">The block declares no such refit.</exception>
  public static ExRefit Refit(
    string name,
    IReadOnlyList<ExRefit> refits,
    string block
  ) =>
    refits.FirstOrDefault(r => r.Name == name)
    ?? throw new SetupFileException(
      $"{block} has no refit {name}; its refits are {(refits.Count == 0 ? "none" : string.Join(", ", refits.Select(r => r.Name)))}."
    );

  /// <summary>Fails a stage index asked of a block that has no construction.</summary>
  /// <param name="to">The step's <c>to</c>, or null.</param>
  /// <param name="has">Whether the block carries a construction.</param>
  /// <param name="block">The block and cell, as the message names them.</param>
  /// <exception cref="SetupFileException"><paramref name="to"/> is an integer and
  /// <paramref name="has"/> is false.</exception>
  public static void RequireConstruction(JToken? to, bool has, string block) {
    if (to is { Type: JTokenType.Integer } && !has)
      throw new SetupFileException(
        $"\"to\" {to} needs a construction, and {block} carries none."
      );
  }

  /// <summary>The cell a player right-clicks to pay the construction of the structure whose principal
  /// stands at <paramref name="principal"/>: the principal when it has a selection box, else the first
  /// footprint cell, in <c>fillerOffsets</c> order turned by <see cref="IFillerHost.StructureAngle"/>,
  /// whose block has one. Boxes are read at the built stage the principal's entity stands at.</summary>
  /// <param name="accessor">The world's block accessor.</param>
  /// <param name="principal">The principal's position.</param>
  /// <returns>The cell to click, or null when no cell of the structure has a selection box.</returns>
  public static BlockPos? ClickCell(IBlockAccessor accessor, BlockPos principal) {
    bool Selects(BlockPos at) =>
      accessor.GetBlock(at).GetSelectionBoxes(accessor, at) is { Length: > 0 };
    if (Selects(principal))
      return principal;
    if (accessor.GetBlock(principal) is not IFillerHost host)
      return null;
    int angle = ((host.StructureAngle % 360) + 360) % 360;
    foreach (
      FillerOffset off in StructureFillers.ReadOffsets(host.FillerOffsets)
    ) {
      Vec3i turned = ExOrientation.RotateOffset(off.Offset, angle);
      BlockPos cell = principal.AddCopy(turned.X, turned.Y, turned.Z);
      if (Selects(cell))
        return cell;
    }
    return null;
  }

  /// <summary>The variant each stored wildcard key is supplied in.</summary>
  /// <exception cref="SetupFileException">The token is not an object of strings.</exception>
  public static Dictionary<string, string> Materials(JToken? token) {
    var materials = new Dictionary<string, string>();
    if (token == null)
      return materials;
    if (
      token is not JObject o
      || o.Properties().Any(p => p.Value.Type != JTokenType.String)
    )
      throw new SetupFileException(
        "\"materials\" maps each wildcard key to a variant name."
      );
    foreach (JProperty p in o.Properties())
      materials[p.Name] = (string)p.Value!;
    return materials;
  }

  /// <summary>A stage requirement's code as the pack is drawn for it: each <c>{key}</c> read as the
  /// variant <paramref name="materials"/> names for the key, or <c>*</c> when it names none.</summary>
  public static string DrawnCode(
    string code,
    IReadOnlyDictionary<string, string> materials
  ) =>
    Regex.Replace(
      code,
      @"\{([^}]*)\}",
      m => materials.GetValueOrDefault(m.Groups[1].Value, "*")
    );

  /// <summary>Whether a collectible whose variant under <paramref name="key"/> is
  /// <paramref name="variant"/> can supply an ingredient that stores <paramref name="key"/>.</summary>
  /// <param name="key">The key the ingredient stores, or null for an ingredient that stores none.</param>
  /// <param name="wanted">The variant each key must be supplied in; a key it lacks takes any.</param>
  public static bool Allows(
    string? key,
    string? variant,
    IReadOnlyDictionary<string, string> wanted
  ) =>
    key == null
    || !wanted.TryGetValue(key, out string? only)
    || only == variant;

  /// <summary>The stacks a click pays <paramref name="stage"/> with: for each ingredient the first
  /// registered collectible that satisfies it, in the variant <paramref name="materials"/> names for a
  /// stored key and the one an earlier ingredient of the stage took for the same key.</summary>
  /// <param name="world">The world whose registered items and blocks are searched.</param>
  /// <param name="rcc">The construction; its stored wildcards fill the ingredients' placeholders.</param>
  /// <param name="stage">The stage index, 0 to the construction's stage count - 1.</param>
  /// <param name="materials">The variant each stored wildcard key is supplied in.</param>
  /// <returns>One stack per ingredient, in the stage's order, each of the ingredient's quantity.</returns>
  /// <exception cref="SetupFileException">An ingredient is satisfied by no registered collectible.</exception>
  public static List<ItemStack> Supply(
    IWorldAccessor world,
    ExRightClickConstruction rcc,
    int stage,
    IReadOnlyDictionary<string, string> materials
  ) {
    var wanted = new Dictionary<string, string>(materials);
    var stacks = new List<ItemStack>();
    foreach (
      ExConstructionIngredient each in rcc.Stages[stage].RequireStacks ?? []
    ) {
      ExConstructionIngredient ingredient = rcc.Filled(each);
      ingredient.Resolve(world, "construction walk");
      ItemStack stack =
        Pick(world, ingredient, wanted)
        ?? throw new SetupFileException(
          $"stage {stage} asks for {ingredient.Code}, which no registered {ingredient.Type.ToString().ToLowerInvariant()} supplies"
            + (
              materials.Count == 0
                ? "."
                : $" in {string.Join(", ", materials.Select(m => $"{m.Key} {m.Value}"))}."
            )
        );
      if (
        ingredient.StoreWildCard is { } key
        && stack.Collectible.Variant.TryGetValue(key, out string? variant)
      )
        wanted[ingredient.StoredKey!] = variant;
      stacks.Add(stack);
    }
    return stacks;
  }

  /// <summary>The fastener stacks a stage that opens ports takes beside its materials, for the fixed shaft
  /// ends standing against the ports of the structure at <paramref name="principal"/>.</summary>
  /// <param name="world">The world the shafts stand in and whose registered items are searched.</param>
  /// <param name="stage">The stage about to be paid.</param>
  /// <param name="principal">The structure's principal cell.</param>
  /// <returns>One stack per fastener; empty when the stage opens no port or no unkeyed shaft end meets one.</returns>
  /// <exception cref="SetupFileException">A shaft's fastener is no registered item.</exception>
  public static List<ItemStack> OwedKeys(
    IWorldAccessor world,
    ExConstructionStage stage,
    BlockPos principal
  ) =>
    !stage.OpensPorts
      ? []
      :
      [
        .. HandAssemblyMachineKeys
          .OwedAt(world, principal)
          .GroupBy(j => j.Spec.FirstFastener)
          .Select(g => new ItemStack(
            world.GetItem(new AssetLocation(g.Key))
              ?? throw new SetupFileException(
                $"a shaft against it is keyed with {g.Key}, which is no registered item."
              ),
            g.Sum(j => j.Spec.PerJoint)
          )),
      ];

  private static ItemStack? Pick(
    IWorldAccessor world,
    ExConstructionIngredient ingredient,
    IReadOnlyDictionary<string, string> wanted
  ) {
    IEnumerable<CollectibleObject> registered =
      ingredient.Type == EnumItemClass.Item ? world.Items : world.Blocks;
    foreach (CollectibleObject c in registered) {
      if (c?.Code == null || c.Id == 0)
        continue;
      string? variant =
        ingredient.StoreWildCard is { } k
        && c.Variant.TryGetValue(k, out string? v)
          ? v
          : null;
      if (!Allows(ingredient.StoredKey, variant, wanted))
        continue;
      var stack = new ItemStack(c, ingredient.Quantity);
      if (ingredient.Accepts(stack, false))
        return stack;
    }
    return null;
  }

  /// <summary>The stack each hotbar slot holds for a construction click.</summary>
  /// <param name="slots">The hotbar's slot count.</param>
  /// <param name="hand">The active slot's index, 0 to <paramref name="slots"/> - 1.</param>
  /// <param name="supply">The stage's materials, in order.</param>
  /// <param name="tool">The stack for the active slot; null puts the first supply stack there instead.</param>
  public static ItemStack?[] Lay(
    int slots,
    int hand,
    IReadOnlyList<ItemStack> supply,
    ItemStack? tool
  ) {
    var laid = new ItemStack?[slots];
    int next = 0;
    laid[hand] = tool ?? (supply.Count > 0 ? supply[next++] : null);
    for (int i = 0; i < slots; i++)
      if (i != hand)
        laid[i] = next < supply.Count ? supply[next++] : null;
    return laid;
  }
}

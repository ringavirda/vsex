using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ExpandedLib.Blocks;

/// <summary>The one-material rule of a construction stage: every ingredient that stores a wildcard
/// key is paid in one variant of it, an any-of ingredient in one code.</summary>
internal static class ConstructionPayment {
  /// <summary>The slots of <paramref name="hotbar"/> in the order a payment takes from them: the held slot
  /// first, then the others as they lie.</summary>
  /// <param name="hotbar">The slots a stage is paid from.</param>
  /// <param name="held">The main-hand slot; one outside <paramref name="hotbar"/>, or null, changes nothing.</param>
  internal static IEnumerable<ItemSlot> PayingOrder(
    IEnumerable<ItemSlot> hotbar,
    ItemSlot? held
  ) => hotbar.OrderBy(slot => slot == held ? 0 : 1);

  /// <summary>What a stage would take from the hotbar, and what keeps it from being paid.</summary>
  /// <param name="Takes">The count taken from each slot and the index of the ingredient it pays; a slot may
  /// appear once per ingredient.</param>
  /// <param name="Stored">The variant paid under each stored key; an any-of's is the collectible code.</param>
  /// <param name="Short">The first ingredient, in listed order, that <paramref name="Takes"/> does not cover,
  /// by its index, with the count still needed; null when the stage is paid in full.</param>
  /// <param name="Mixed">A stored key that only two variants together would cover, with those two; null when
  /// there is none.</param>
  internal sealed record Allotment(
    IReadOnlyList<(ItemSlot Slot, int Count, int Ingredient)> Takes,
    IReadOnlyDictionary<string, string> Stored,
    (int Ingredient, int Quantity)? Short,
    (string Key, string First, string Second)? Mixed
  );

  /// <summary>Shares the non-empty slots of <paramref name="hotbar"/> out among the ingredients, fixed codes
  /// first, then wildcards, then any-ofs. An ingredient that stores its choice is paid in one variant: the
  /// first in slot order that covers its quantity, for an any-of one that no other ingredient accepts before
  /// one that another does. Ingredients storing one key share its variant. Nothing is taken from the
  /// slots.</summary>
  /// <param name="ingredients">The stage's ingredients, placeholders filled and resolved.</param>
  /// <param name="hotbar">The slots the stage is paid from, in <see cref="PayingOrder"/>.</param>
  internal static Allotment Allot(
    IReadOnlyList<ExConstructionIngredient> ingredients,
    IEnumerable<ItemSlot> hotbar
  ) {
    List<ItemSlot> slots = [.. hotbar.Where(s => !s.Empty)];
    int[] left = [.. slots.Select(s => s.Itemstack.StackSize)];
    var takes = new List<(ItemSlot, int, int)>();
    var stored = new Dictionary<string, string>();
    (int Ingredient, int Quantity)? missing = null;
    (string, string, string)? mixed = null;

    foreach (
      int k in Enumerable
        .Range(0, ingredients.Count)
        .OrderBy(i => Breadth(ingredients[i]))
    ) {
      ExConstructionIngredient ingredient = ingredients[k];
      List<int> from =
      [
        .. Enumerable
          .Range(0, slots.Count)
          .Where(i =>
            left[i] > 0 && ingredient.Accepts(slots[i].Itemstack, false)
          ),
      ];
      int carried = from.Sum(i => left[i]);
      int covering = carried;
      string? key =
        ingredient.StoreWildCard != null
        || (ingredient.IsAnyOf && ingredient.StoreAs != null)
          ? ingredient.StoredKey
          : null;
      if (key != null) {
        var kinds = from.GroupBy(i => VariantOf(ingredient, slots[i].Itemstack))
          .OrderBy(kind =>
            ingredient.IsAnyOf && Shared(k, slots[kind.First()].Itemstack)
              ? 1
              : 0
          )
          .ToList();
        stored.TryGetValue(key, out string? chosen);
        var open = kinds.Where(g => chosen == null || g.Key == chosen).ToList();
        var payer = open.FirstOrDefault(g =>
          g.Sum(i => left[i]) >= ingredient.Quantity
        );
        covering = open.Select(g => g.Sum(i => left[i])).DefaultIfEmpty().Max();
        if (payer != null) {
          stored[key] = payer.Key;
          from = [.. payer];
          covering = ingredient.Quantity;
        } else if (carried >= ingredient.Quantity) {
          string first = chosen ?? kinds[0].Key;
          mixed ??= (key, first, kinds.First(g => g.Key != first).Key);
        }
      }

      if (covering < ingredient.Quantity) {
        if (missing == null || k < missing.Value.Ingredient)
          missing = (k, ingredient.Quantity - covering);
        continue;
      }
      int need = ingredient.Quantity;
      foreach (int i in from) {
        int num = System.Math.Min(need, left[i]);
        if (num <= 0)
          break;
        takes.Add((slots[i], num, k));
        left[i] -= num;
        need -= num;
      }
    }
    return new Allotment(takes, stored, missing, mixed);

    bool Shared(int own, ItemStack stack) =>
      ingredients.Where((o, i) => i != own && o.Accepts(stack, false)).Any();
  }

  private static int Breadth(ExConstructionIngredient ingredient) =>
    ingredient.IsAnyOf ? 2
    : ingredient.MatchesByPattern ? 1
    : 0;

  private static string VariantOf(
    ExConstructionIngredient ingredient,
    ItemStack stack
  ) =>
    ingredient.StoreWildCard is { } group
      ? stack.Collectible.Variant[group] ?? ""
      : stack.Collectible.Code.ToString();

  /// <summary>The stored key <paramref name="hotbar"/> could only pay in two variants, as
  /// <see cref="Allot"/> shares it out.</summary>
  /// <param name="ingredients">The stage's ingredients, placeholders filled and resolved.</param>
  /// <param name="hotbar">The slots the stage is paid from, in <see cref="PayingOrder"/>.</param>
  /// <returns>The stored key and its two variants in the order preferred, or null when no key needs two
  /// variants.</returns>
  internal static (string Key, string First, string Second)? MixedVariant(
    IReadOnlyList<ExConstructionIngredient> ingredients,
    IEnumerable<ItemSlot> hotbar
  ) => Allot(ingredients, hotbar).Mixed;

  /// <summary>Tells the player on <paramref name="api"/>'s client why the stage was refused;
  /// nothing on the server.</summary>
  internal static void Refuse(
    ICoreAPI api,
    object sender,
    (string Key, string First, string Second) mixed
  ) {
    if (api is ICoreClientAPI capi)
      capi.TriggerIngameError(
        sender,
        "onematerial",
        Lang.Get(
          "exlib:ingameerror-construction-onematerial",
          MaterialName(api.World, mixed.First),
          MaterialName(api.World, mixed.Second)
        )
      );
  }

  private static string MaterialName(IWorldAccessor world, string variant) {
    if (variant.Contains(':')) {
      var code = new AssetLocation(variant);
      CollectibleObject? paid =
        (CollectibleObject?)world.GetItem(code) ?? world.GetBlock(code);
      return paid == null ? variant : ForeignAsk.NameOf(paid);
    }
    // The game words a wood or metal as material-, a rock as rock-, and has none for a refractory tier.
    foreach (
      string prefix in (string[])
        ["game:material-", "game:rock-", "exlib:refractory-"]
    )
      if (Lang.HasTranslation(prefix + variant))
        return Lang.Get(prefix + variant);
    return Lang.Get("game:material-" + variant);
  }
}

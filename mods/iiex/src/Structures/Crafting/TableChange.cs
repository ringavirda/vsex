using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Crafting;

/// <summary>The change of one table into another in place, and the materials of its stages. A table's state is
/// a tree with its construction's <c>currentStage</c> and <c>wildcards</c>.</summary>
internal static class TableChange {
  private const string StageKey = "currentStage";
  private const string StageNameKey = "currentStageName";
  private const string WildCardsKey = "wildcards";
  private const string MetalKey = "metal";
  private const string LitKey = "dt_lit";
  private const string WoodKey = "wood";

  // For a top paid in the hand grid with no board on it, which leaves no wood stored.
  private const string OldTopWood = "oak";

  /// <summary>The construction stages of a table block, as its cost profile left them.</summary>
  public static ExConstructionStage[] Stages(Block table) =>
    table
      .BlockEntityBehaviors.First(b => b.Name == "ExRightClickConstructable")
      .properties["stages"]
      .AsObject<ExConstructionStage[]>(null);

  /// <summary>The index in <paramref name="table"/>'s stages of the one that pays its top, board or
  /// book.</summary>
  public static int Fitted(Block table) =>
    Array.FindIndex(
      Stages(table),
      stage =>
        stage.Name
          is BlockEntityOfficeTable.TopStage
            or BlockEntityDesignTable.BoardStage
            or BlockEntityLedger.BookStage
    );

  /// <summary>The stored wildcards of a table's construction.</summary>
  public static Dictionary<string, string> WildCards(BlockEntity table) {
    var tree = new TreeAttribute();
    table.GetBehavior<ExRightClickConstructable>()!.ToTreeAttributes(tree);
    var stored = new Dictionary<string, string>();
    foreach (var entry in (ITreeAttribute)tree[WildCardsKey])
      if (entry.Value is StringAttribute value)
        stored[entry.Key] = value.value;
    return stored;
  }

  /// <summary>A construction of <paramref name="table"/>'s stages standing at <paramref name="stage"/> with a
  /// copy of <paramref name="wildCards"/>.</summary>
  public static ExRightClickConstruction Construction(
    ICoreAPI api,
    Block table,
    BlockPos pos,
    int stage,
    IReadOnlyDictionary<string, string> wildCards
  ) {
    var construction = new ExRightClickConstruction {
      CurrentCompletedStage = stage,
      StoredWildCards = new(wildCards),
    };
    construction.LateInit(
      Stages(table),
      api,
      () => pos.ToVec3d().Add(0.5, 0.5, 0.5),
      "Block " + table.Code
    );
    return construction;
  }

  /// <summary>Whether a material of <paramref name="table"/>'s board or book stage takes
  /// <paramref name="held"/>.</summary>
  public static bool Takes(IWorldAccessor world, Block table, ItemStack held) =>
    (Stages(table)[Fitted(table)].RequireStacks ?? []).Any(ingredient => {
      string code = ingredient.Code.ToString();
      if (code.StartsWith('@'))
        return WildcardUtil.Match(code, held.Collectible.Code.ToString());
      ingredient.Resolve(world, "held stack check on " + table.Code);
      return ingredient.SatisfiesAsIngredient(held, false);
    });

  /// <summary>Records the top of a table that has none stored: one from before the office table, whose
  /// frame holds the legs and the top. Its wood is the board's, or oak, and its nails iron.</summary>
  public static void OweTop(Dictionary<string, string> wildCards) {
    if (wildCards.ContainsKey(BlockOfficeTable.TopWood))
      return;
    wildCards[BlockOfficeTable.TopWood] = wildCards.GetValueOrDefault(
      WoodKey,
      OldTopWood
    );
    wildCards[MetalKey] = "iron";
  }

  /// <summary>Forgets what the board or the book stored, but for the metal, which is the top's.</summary>
  public static void Unfit(Block table, Dictionary<string, string> wildCards) {
    foreach (
      ExConstructionIngredient ingredient in Stages(table)[
        Fitted(table)
      ].RequireStacks
        ?? []
    )
      if ((ingredient.StoreAs ?? ingredient.StoreWildCard) is { } key)
        if (key != MetalKey)
          wildCards.Remove(key);
  }

  /// <summary>Puts <paramref name="target"/> in the place of the table at <paramref name="pos"/> and gives its
  /// entity the stage, the stored wildcards, the candles' flame and the order book. Server-side.</summary>
  /// <param name="world">The world the table stands in.</param>
  /// <param name="pos">The principal cell.</param>
  /// <param name="target">The table block to stand there, of the same side.</param>
  /// <param name="stage">The index of the last stage of <paramref name="target"/> that is paid.</param>
  /// <param name="wildCards">The variants its paid stages are paid in.</param>
  /// <param name="orders">The order book of a ledger, as its <c>ToTree</c> writes it; null for a blank one and
  /// for every other table.</param>
  public static void To(
    IWorldAccessor world,
    BlockPos pos,
    Block target,
    int stage,
    IReadOnlyDictionary<string, string> wildCards,
    ITreeAttribute? orders = null
  ) {
    BlockEntity before = world.BlockAccessor.GetBlockEntity(pos)!;
    var old = new TreeAttribute();
    before.ToTreeAttributes(old);
    if (before is BlockEntityContainer container)
      Close(world, (InventoryBase)container.Inventory);
    world.BlockAccessor.SetBlock(target.BlockId, pos, new ItemStack(target));
    BlockEntity table = world.BlockAccessor.GetBlockEntity(pos)!;
    var tree = new TreeAttribute();
    table.ToTreeAttributes(tree);
    tree.SetInt(StageKey, stage);
    // A saved name outranks the index, and this one is the fresh table's.
    tree.RemoveAttribute(StageNameKey);
    var stored = new TreeAttribute();
    foreach ((string key, string value) in wildCards)
      stored.SetString(key, value);
    tree[WildCardsKey] = stored;
    if (old[LitKey] is { } lit)
      tree[LitKey] = lit;
    if (orders != null)
      tree[ItemOrderBook.BookKey] = orders;
    table.FromTreeAttributes(tree, world);
    table.MarkDirty(true);
    world.BlockAccessor.MarkBlockDirty(pos);
  }

  // A slot packet that arrives after the swap must find the old inventory closed to its sender.
  private static void Close(IWorldAccessor world, InventoryBase inventory) {
    foreach (string uid in inventory.openedByPlayerGUIds.ToArray())
      world.PlayerByUid(uid)?.InventoryManager.CloseInventory(inventory);
  }

  /// <summary>Drops one stored variant from a table's construction, so that its refund gives nothing for
  /// it.</summary>
  public static void Forget(BlockEntity table, string key) {
    ExRightClickConstructable building =
      table.GetBehavior<ExRightClickConstructable>()!;
    var tree = new TreeAttribute();
    building.ToTreeAttributes(tree);
    ((ITreeAttribute)tree[WildCardsKey]).RemoveAttribute(key);
    building.FromTreeAttributes(tree, table.Api.World);
  }

  /// <summary>Scatters the top of a broken design table or ledger, finished or a bare frame: the planks
  /// whole, the nails at the salvage share of a broken machine. A table with none stored gives the one
  /// <see cref="OweTop"/> records. Server-side.</summary>
  public static void DropTop(BlockEntity table) {
    Dictionary<string, string> wildCards = WildCards(table);
    OweTop(wildCards);
    IWorldAccessor world = table.Api.World;
    string domain = table.Block.Code.Domain;
    Block bare = world.GetBlock(
      new AssetLocation(domain, BlockCandleCounter.DropCode)
    );
    float ratio = ExRccSettings.BrokenDropsRatio(domain) ?? 1f;
    IReadOnlyList<string> lost = ExRccSettings.BrokenDropsLost(domain) ?? [];
    foreach (
      ItemStack stack in Construction(
          table.Api,
          bare,
          table.Pos,
          Fitted(bare),
          wildCards
        )
        .GetDrops(1f, world.Rand)
    ) {
      string code = stack.Collectible.Code.ToString();
      if (lost.Any(pattern => WildcardUtil.Match(pattern, code)))
        stack.StackSize = GameMath.RoundRandom(
          world.Rand,
          stack.StackSize * ratio
        );
      if (stack.StackSize > 0)
        world.SpawnItemEntity(stack, table.Pos, null);
    }
  }
}

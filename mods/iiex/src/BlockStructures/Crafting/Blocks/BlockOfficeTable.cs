using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Crafting.Blocks;

/// <summary>The bare table: a three-cell counter placed as its legs, built once its top is paid, with candles
/// fitted at any time after. It has no window. A plank or nails in hand pays the board and makes it the drawing
/// table, a book or an order book the order ledger.</summary>
[BlockRegister]
public class BlockOfficeTable : BlockCandleCounter, IExBlockDefProvider {
  /// <summary>The key the top's wood is stored under.</summary>
  public const string TopWood = "topwood";

  private const string BoardInfo = "iiex:officetable-info-board";
  private const string BookInfo = "iiex:officetable-info-book";

  private static readonly (string Code, string Info, string Help)[] Finishes =
  [
    ("crafting-designtable", BoardInfo, "iiex:blockhelp-officetable-board"),
    ("crafting-ledger", BookInfo, "iiex:blockhelp-officetable-book"),
  ];

  /// <summary>The bare table blocktype.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "crafting-officetable", "crafting/officetable")
        .HiddenInHand()
        .Class<BlockOfficeTable>()
        .EntityClass<BlockEntityOfficeTable>()
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .SideVariant()
        .Attribute("placed", new { front = "south", worked = true })
        .Drop("block", $"{domain}:{DropCode}")
        .CreativeCommon("*-n")
        .ShapeSpunPerOrientation("iiex:crafting/ledger")
        .Material(EnumBlockMaterial.Wood)
        .MaxStackSize(1)
        .Resistance(2f)
        .Sound("walk", "game:walk/wood")
        .Sound("place", "game:block/planks")
        .MaterialDensity(600)
        .ShapeSelectiveElements("Frame/*")
        .HandbookPage("iiex-designtable")
        .Attribute(
          "infoLines",
          new[] { BoardInfo, BookInfo, ExlibLang.ConstructionInfoStack }
        )
        .Layout("iiex:crafting/officetable")
        .Construction(c =>
          c.Stage("frame", _ => { })
            .Stage(
              BlockEntityOfficeTable.TopStage,
              s =>
                s.RequirePlanks(domain, 4, TopWood)
                  .RequireMetalNails(domain, 1)
                  .Skipping("steel")
            )
            .Stage(
              "candles",
              s =>
                s.Require(
                    CandleCode,
                    CandleCount,
                    $"{domain}:rcc-ingredient-candle"
                  )
                  .Optional()
            )
        )
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  /// <inheritdoc/>
  protected override Vec3i CandleOffset => new(1, 1, 0);

  /// <inheritdoc/>
  protected override string? OpenHelpCode => null;

  /// <inheritdoc/>
  protected override bool TryChange(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos,
    BlockEntityCandleCounter counter,
    bool onCandles
  ) {
    if (byPlayer.InventoryManager.ActiveHotbarSlot?.Itemstack is not { } held)
      return false;
    if (held.Collectible is ItemOrderBook)
      return Finish(
        world,
        byPlayer,
        pos,
        counter,
        Counterpart(world, "crafting-ledger")
      );
    foreach ((string code, _, _) in Finishes) {
      Block target = Counterpart(world, code);
      if (TableChange.Takes(world, target, held))
        return Finish(world, byPlayer, pos, counter, target);
    }
    return false;
  }

  /// <inheritdoc/>
  protected override WorldInteraction[] ChangeHelp(
    IWorldAccessor world,
    BlockEntityCandleCounter counter
  ) =>
    [.. Finishes.SelectMany(f => FinishHelp(world, counter, f.Code, f.Help))];

  // One line for each material of the finish, as a construction stage lists them.
  private IEnumerable<WorldInteraction> FinishHelp(
    IWorldAccessor world,
    BlockEntityCandleCounter counter,
    string code,
    string help
  ) {
    Block target = Counterpart(world, code);
    ItemStack[] whole =
      target is BlockLedger
      && world.GetItem(new AssetLocation(Code.Domain, "orderbook")) is { } book
        ? [new ItemStack(book)]
        : [];
    WorldInteraction[] materials =
      TableChange
        .Construction(
          world.Api,
          target,
          counter.Pos,
          TableChange.Fitted(target) - 1,
          TableChange.WildCards(counter)
        )
        .GetInteractionHelp()
      ?? [];
    return materials.Select(material => new WorldInteraction {
      ActionLangCode = help,
      MouseButton = EnumMouseButton.Right,
      Itemstacks = [.. material.Itemstacks ?? [], .. whole],
    });
  }

  /// <summary>The block info, with what each finished table takes once the top is on.</summary>
  public override string GetPlacedBlockInfo(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer forPlayer
  ) {
    var text = new StringBuilder(
      base.GetPlacedBlockInfo(world, pos, forPlayer)
    );
    if (
      world.BlockAccessor.GetBlockEntity(pos)
      is not BlockEntityOfficeTable { IsConstructed: true }
    )
      return text.ToString();
    foreach ((string code, string info, _) in Finishes) {
      text.AppendLine(Lang.Get(info));
      Block target = Counterpart(world, code);
      foreach (
        ExConstructionIngredient ingredient in TableChange
          .Stages(target)[TableChange.Fitted(target)]
          .RequireStacks
          ?? []
      )
        text.Indented(
          ExlibLang.ConstructionInfoStack,
          ingredient.Quantity,
          Lang.Get(ingredient.Name)
        );
    }
    return text.ToString();
  }
}

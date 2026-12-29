using System.Collections.Generic;
using System.Text;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Crafting.Ledger;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Items;

/// <summary>
/// The orders of an order ledger, taken off its table: the book as the ledger saves it and the code of the
/// vanilla book it was paid with. Set on a bare office table it makes the ledger again.
/// </summary>
[ItemRegister]
public class ItemOrderBook : Item, IExItemDefProvider {
  /// <summary>The item's code, without a domain.</summary>
  public const string ItemCode = "orderbook";

  /// <summary>Stack attribute holding the tree <see cref="LedgerBook.ToTree"/> writes; absent on a book with
  /// nothing in it.</summary>
  public const string BookKey = "lg_book";

  /// <summary>Stack attribute holding the full code of the vanilla book paid.</summary>
  public const string PaidKey = "paidbook";

  /// <summary>The paid book of a stack or a ledger that stores none.</summary>
  public const string DefaultPaid = "game:book-normal-brickred";

  /// <summary>The order book item.</summary>
  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      ExItemDef
        .Create(domain, ItemCode, "tools/orderbook")
        .Class<ItemOrderBook>()
        .Shape("iiex:item/orderbook")
        .MaxStackSize(1)
        .Views(ItemViewKind.Plate),
    ];

  /// <summary>A stack holding a copy of <paramref name="book"/>.</summary>
  /// <param name="world">The world the item is loaded in.</param>
  /// <param name="domain">The domain of the item.</param>
  /// <param name="book">The book to copy; later changes to it do not reach the stack.</param>
  /// <param name="paid">The full code of the vanilla book paid.</param>
  public static ItemStack Of(
    IWorldAccessor world,
    string domain,
    LedgerBook book,
    string paid
  ) {
    var stack = new ItemStack(
      world.GetItem(new AssetLocation(domain, ItemCode))
    );
    var tree = new TreeAttribute();
    book.ToTree(tree);
    stack.Attributes[BookKey] = tree;
    stack.Attributes.SetString(PaidKey, paid);
    return stack;
  }

  /// <summary>The open orders written in <paramref name="stack"/>; 0 for a stack with no book.</summary>
  public static int OpenOrders(ItemStack stack) {
    ITreeAttribute? rows = stack
      .Attributes.GetTreeAttribute(BookKey)
      ?.GetTreeAttribute("orders");
    int open = 0;
    for (int i = 0; rows?.GetTreeAttribute(i.ToString()) is { } row; i++)
      if (!row.GetBool("done"))
        open++;
    return open;
  }

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
    dsc.AppendLine(
      Lang.Get("iiex:orderbook-open", OpenOrders(inSlot.Itemstack))
    );
  }
}

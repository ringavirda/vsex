using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Crafting.Blocks;

/// <summary>The order ledger: a three-cell counter built on site, built once its book is paid, with candles
/// fitted at any time after. Right-click opens <see cref="BlockEntityLedger"/>'s window.</summary>
[BlockRegister]
public class BlockLedger : BlockCandleCounter, IExBlockDefProvider {
  /// <summary>The order ledger blocktype.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "crafting-ledger", "crafting/ledger")
        .HiddenInHand()
        .Class<BlockLedger>()
        .EntityClass<BlockEntityLedger>()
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
        .ShapeSelectiveElements("Frame/*", "Top/*")
        .HandbookPage("iiex-ledger")
        .Attribute("infoLines", System.Array.Empty<string>())
        .Layout("iiex:crafting/ledger")
        .Construction(c =>
          c.Stage("frame", _ => { })
            .Stage(
              BlockEntityLedger.BookStage,
              s =>
                s.RequireAnyOf(
                  [BookCode],
                  1,
                  $"{domain}:rcc-ingredient-book",
                  storeAs: "book"
                )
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

  /// <summary>The item the book stage is paid in, a book of any colour; a change refuses one that
  /// <see cref="IsWritten"/>.</summary>
  public const string BookCode = "game:book-normal-*";

  private static readonly string[] Writing =
  [
    "text",
    "textCodes",
    "title",
    "signedby",
    "transcribedby",
  ];

  /// <summary>Whether a vanilla book holds writing, which a ledger does not take.</summary>
  public static bool IsWritten(ItemStack? book) =>
    book != null && Writing.Any(book.Attributes.HasAttribute);

  /// <inheritdoc/>
  protected override Vec3i CandleOffset => new(1, 1, 0);

  /// <inheritdoc/>
  protected override string OpenHelpCode => "iiex:blockhelp-ledger-open";

  /// <summary>The paid book for a book with nothing written; else the order book holding it.</summary>
  protected override ItemStack[] TakenOff(
    IWorldAccessor world,
    BlockEntityCandleCounter counter,
    Dictionary<string, string> wildCards
  ) {
    var ledger = (BlockEntityLedger)counter;
    return
    [
      ledger.Book.IsBlank
        ? new ItemStack(world.GetItem(new AssetLocation(ledger.PaidBook)))
        : ItemOrderBook.Of(world, Code.Domain, ledger.Book, ledger.PaidBook),
    ];
  }
}

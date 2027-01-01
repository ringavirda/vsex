using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Blocks;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Crafting.Ledger;

/// <summary>
/// The order ledger's block entity: the diagram or item whose bill is read, the drawing medium that writes
/// an order, the book the orders are kept in, and the drawn state of its book, candles and charcoal.
/// </summary>
[BlockEntityRegister]
public class BlockEntityLedger : BlockEntityCandleCounter {
  /// <summary>Inventory slots: the diagram or item to order from, and the drawing medium (charcoal/coal).</summary>
  public const int InputSlot = 0;
  public const int MediumSlot = 1;

  /// <summary>Drawing media one order consumes.</summary>
  public const int MediumCost = 1;

  /// <summary>The window's packet for a change to the book, its body a <see cref="LedgerRequest"/>.</summary>
  public const int PacketIdRequest = FirstMachinePacketId;

  /// <summary>The name of the construction stage that pays the book; the ledger is built once it is
  /// paid.</summary>
  public const string BookStage = "book";

  /// <inheritdoc/>
  protected override string BuiltStage => BookStage;

  protected override MachineSlotSpec[] SlotSpecs =>
    [
      MachineSlotSpec.Input(IsInput, "#8A6A3A"),
      MachineSlotSpec.Input(BlockEntityDesignTable.IsDrawingMedium, "#3A3A3A"),
    ];

  public override string InventoryClassName => "ledger";

  /// <summary>The full code of the vanilla book the ledger was paid with;
  /// <see cref="ItemOrderBook.DefaultPaid"/> where none is stored.</summary>
  public string PaidBook =>
    TableChange
      .WildCards(this)
      .GetValueOrDefault("book", ItemOrderBook.DefaultPaid);

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (GetBehavior<ExRightClickConstructable>() is not { } building)
      return;
    var admits = building.OnAttemptConstruct;
    building.OnAttemptConstruct = (player, selection) =>
      !RefusesWritten(player) && admits?.Invoke(player, selection) != false;
  }

  // The book a frame's click would pay with is the first in the held slot, then along the hotbar.
  private bool RefusesWritten(IPlayer player) {
    if (IsConstructed)
      return false;
    ItemStack? paying = player
      .InventoryManager.GetHotbarInventory()
      .Prepend(player.Entity.RightHandItemSlot)
      .Select(slot => slot.Itemstack)
      .FirstOrDefault(stack =>
        stack != null
        && WildcardUtil.Match(
          BlockLedger.BookCode,
          stack.Collectible.Code.ToString()
        )
      );
    if (!BlockLedger.IsWritten(paying))
      return false;
    Refuse(player, BlockCandleCounter.WrittenBookCode);
    return true;
  }

  /// <summary>Scatters the order book of a ledger with anything written in it and drops the paid book from the
  /// construction, so that the refund gives no second one.</summary>
  private void SpillBook() {
    if (Book.IsBlank)
      return;
    Api.World.SpawnItemEntity(
      ItemOrderBook.Of(Api.World, Block.Code.Domain, Book, PaidBook),
      Pos,
      null
    );
    TableChange.Forget(this, "book");
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    SpillBook();
    base.OnBlockBroken(byPlayer);
  }

  /// <summary>Whether the stack may enter <see cref="InputSlot"/>: any item that is not a drawing medium,
  /// which would otherwise fill the first slot on a Shift-click.</summary>
  /// <returns>False for a null stack or a drawing medium.</returns>
  public static bool IsInput(ItemStack? stack) =>
    stack?.Collectible != null
    && !BlockEntityDesignTable.IsDrawingMedium(stack);

  /// <summary>The element set for the built stages and the medium slot.</summary>
  /// <param name="built">The selective elements the paid stages have added; null reads as none.</param>
  /// <param name="medium">Whether the medium slot holds a drawing medium.</param>
  /// <param name="lit">Whether the candles are lit.</param>
  /// <returns>The built elements with the candles split into body and flames, and the charcoal added
  /// where the book is built.</returns>
  public static string[] Compose(string[]? built, bool medium, bool lit) {
    var elements = new List<string>();
    foreach (string element in built ?? []) {
      if (element != "Candles/*")
        elements.Add(element);
      else
        elements.AddRange(Candles(lit));
    }
    if (medium && elements.Contains("Book/*"))
      elements.Add("Charcoal/*");
    return [.. elements];
  }

  /// <inheritdoc/>
  protected override string[]? Compose(string[]? built) =>
    Compose(built, !Inventory[MediumSlot].Empty, Lit);

  /// <inheritdoc/>
  protected override string DrawnKey() =>
    $"{!Inventory[MediumSlot].Empty}|{Lit}";

  #region The book

  /// <summary>The orders, the history and the drafts. Only the server changes it; a client reads what the last
  /// tree brought.</summary>
  [Persist("lg_book")]
  public LedgerBook Book { get; } = new();

  /// <summary>Raised on the client after each tree is read, whether or not the book in it changed.</summary>
  public event Action? BookChanged;

  /// <summary>Open orders in the book.</summary>
  public int OpenCount => Book.Open.Count;

  /// <summary>Completed orders in the book.</summary>
  public int HistoryCount => Book.History.Count;

  /// <summary>The title of the order entered last, open or completed; empty when the book has no order.</summary>
  public string LastTitle =>
    Book.Open.Concat(Book.History).MaxBy(o => o.Number)?.Title ?? "";

  /// <summary>The tab a client's window was last closed on; not saved.</summary>
  public int ShownTab { get; set; }

  /// <summary>The number of the order a client's window last showed, 0 for none; not saved. The book may no
  /// longer have it.</summary>
  public int ShownOrder { get; set; }

  /// <summary>Whether a client's window last showed the bill as a chart; not saved.</summary>
  public bool ShownChart { get; set; }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api?.Side == EnumAppSide.Client)
      BookChanged?.Invoke();
  }

  // Every verb below runs on the server; an unbuilt ledger ignores them all.
  private void Ask(
    IPlayer player,
    LedgerVerb verb,
    System.Func<LedgerBook, LedgerOutcome> change
  ) {
    if (!IsConstructed)
      return;
    switch (change(Book)) {
      case LedgerOutcome.Changed:
        MarkDirty();
        break;
      case LedgerOutcome.Full:
        Refuse(player, "iiex-ledger-full");
        break;
      case LedgerOutcome.NoMedium:
        Refuse(player, "iiex-ledger-nomedium");
        break;
      case LedgerOutcome.Denied:
        Refuse(player, LedgerRights.Refusal(verb));
        break;
      case LedgerOutcome.ManyHeads:
        Refuse(player, "iiex-ledger-manyproducts");
        break;
      case LedgerOutcome.ManyChoices:
        Refuse(player, "iiex-ledger-manychoices");
        break;
    }
  }

  private static void Refuse(IPlayer player, string code) =>
    (player as IServerPlayer)?.SendIngameError(code);

  /// <summary>Whether the player may build at the ledger, as its claim's owner may; true on unclaimed
  /// land.</summary>
  public bool HasBuild(IPlayer player) =>
    Api.World.Claims.TestAccess(player, Pos, EnumBlockAccessFlags.BuildOrBreak)
    == EnumWorldAccessResponse.Granted;

  /// <summary>Adds a product to the player's draft, to its line if the draft has it. Ignored for a code no item
  /// or block has.</summary>
  /// <param name="player">The player whose draft it is.</param>
  /// <param name="code">A full collectible code.</param>
  /// <param name="count">1 to <see cref="LedgerBook.MaxCount"/>, else ignored.</param>
  public void AddHead(IPlayer player, string code, int count) =>
    Ask(
      player,
      LedgerVerb.AddHead,
      book =>
        IsLoaded(code)
          ? book.AddHead(player.PlayerUID, code, count)
          : LedgerOutcome.Ignored
    );

  private bool IsLoaded(string code) {
    if (code.Length == 0)
      return false;
    var at = new AssetLocation(code);
    return Api.World.GetItem(at) != null || Api.World.GetBlock(at) != null;
  }

  /// <summary>Sets the count of a product in the player's draft; 0 takes it out.</summary>
  public void SetCount(IPlayer player, string code, int count) =>
    Ask(
      player,
      LedgerVerb.SetCount,
      book => book.SetCount(player.PlayerUID, code, count)
    );

  /// <summary>Sets what the bill of an open order, or of the player's draft, takes in place of its
  /// defaults.</summary>
  /// <param name="player">The player who chooses.</param>
  /// <param name="number">The order; 0 for his draft.</param>
  /// <param name="choices">The choices, an empty <see cref="BillChoice.Take"/> for the default.</param>
  public void Choose(
    IPlayer player,
    int number,
    IReadOnlyList<BillChoice> choices
  ) =>
    Ask(
      player,
      LedgerVerb.Choose,
      book => book.Choose(player.PlayerUID, number, choices)
    );

  /// <summary>Sets the title and note of the player's draft, cut to what the book holds.</summary>
  public void SetText(IPlayer player, string title, string note) =>
    Ask(
      player,
      LedgerVerb.SetText,
      book => book.SetText(player.PlayerUID, title, note)
    );

  /// <summary>Drops the player's draft.</summary>
  public void ClearDraft(IPlayer player) =>
    Ask(
      player,
      LedgerVerb.ClearDraft,
      book => book.ClearDraft(player.PlayerUID)
    );

  /// <summary>Writes the player's draft into the book as an open order and takes one drawing medium; a full
  /// book, then an empty medium slot, refuses and takes nothing.</summary>
  public void Enter(IPlayer player) =>
    Ask(
      player,
      LedgerVerb.Enter,
      book => {
        ItemSlot medium = Inventory[MediumSlot];
        LedgerOutcome outcome = book.Enter(
          player.PlayerUID,
          player.PlayerName,
          Api.World.Calendar.TotalDays,
          BlockEntityDesignTable.IsDrawingMedium(medium.Itemstack)
            && medium.StackSize >= MediumCost
        );
        if (outcome == LedgerOutcome.Changed) {
          medium.TakeOut(MediumCost);
          medium.MarkDirty();
        }
        return outcome;
      }
    );

  /// <summary>Ticks or unticks a line of an open order by its key.</summary>
  public void Tick(IPlayer player, int number, string key) =>
    Ask(
      player,
      LedgerVerb.Tick,
      book => book.Tick(player.PlayerName, number, key)
    );

  /// <summary>Marks an open order as worked on by the player, if nobody else has it.</summary>
  public void Take(IPlayer player, int number) =>
    Ask(
      player,
      LedgerVerb.Take,
      book => book.Take(player.PlayerUID, player.PlayerName, number)
    );

  /// <summary>Clears who has taken an open order.</summary>
  public void Release(IPlayer player, int number) =>
    Ask(
      player,
      LedgerVerb.Release,
      book => book.Release(player.PlayerUID, number, HasBuild(player))
    );

  /// <summary>Moves an open order to the history.</summary>
  public void Complete(IPlayer player, int number) =>
    Ask(
      player,
      LedgerVerb.Complete,
      book =>
        book.Complete(
          player.PlayerUID,
          player.PlayerName,
          number,
          Api.World.Calendar.TotalDays
        )
    );

  /// <summary>Deletes an order, open or completed.</summary>
  public void Remove(IPlayer player, int number) =>
    Ask(
      player,
      LedgerVerb.Remove,
      book => book.Remove(player.PlayerUID, number, HasBuild(player))
    );

  /// <summary>Replaces the products and choices of the player's draft with an order's.</summary>
  public void CopyToDraft(IPlayer player, int number) =>
    Ask(
      player,
      LedgerVerb.CopyToDraft,
      book => book.CopyToDraft(player.PlayerUID, number)
    );

  /// <summary>Handles the window's <see cref="LedgerRequest"/>.</summary>
  protected override bool OnStationPacket(
    IPlayer player,
    int packetid,
    byte[] data
  ) {
    if (packetid != PacketIdRequest)
      return false;

    var request = SerializerUtil.Deserialize<LedgerRequest>(data);
    switch (request.Verb) {
      case LedgerVerb.AddHead:
        AddHead(player, request.Key, request.Count);
        break;
      case LedgerVerb.SetCount:
        SetCount(player, request.Key, request.Count);
        break;
      case LedgerVerb.Choose:
        Choose(
          player,
          request.Number,
          [
            .. request.Of.Zip(
              request.Takes,
              (of, take) => new BillChoice(of, take)
            ),
          ]
        );
        break;
      case LedgerVerb.SetText:
        SetText(player, request.Title, request.Note);
        break;
      case LedgerVerb.ClearDraft:
        ClearDraft(player);
        break;
      case LedgerVerb.Enter:
        Enter(player);
        break;
      case LedgerVerb.Tick:
        Tick(player, request.Number, request.Key);
        break;
      case LedgerVerb.Take:
        Take(player, request.Number);
        break;
      case LedgerVerb.Release:
        Release(player, request.Number);
        break;
      case LedgerVerb.Complete:
        Complete(player, request.Number);
        break;
      case LedgerVerb.Remove:
        Remove(player, request.Number);
        break;
      case LedgerVerb.CopyToDraft:
        CopyToDraft(player, request.Number);
        break;
    }
    return true;
  }

  #endregion

  /// <summary>Right-click on a built ledger: toggles the window.</summary>
  public override void OnInteract(IPlayer byPlayer) => ToggleWindow(byPlayer);

  protected override GuiDialogBlockEntity CreateDialog(ICoreClientAPI capi) =>
    new GuiDialogLedger(
      Lang.Get("iiex:ledger-title"),
      this,
      capi,
      new LedgerBills(capi)
    );
}

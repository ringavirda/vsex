using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Crafting.DesignTable;

/// <summary>
/// The drawing table's block entity: the drafting inventory and the draft logic, drawing a chosen
/// diagram onto parchment, and the drawn state of its candles and slot contents.
/// </summary>
[BlockEntityRegister]
public class BlockEntityDesignTable : BlockEntityCandleCounter, ICraftStation {
  /// <summary>Inventory slots: the drawing medium (charcoal/coal), the parchment, and the drafted output.</summary>
  public const int MediumSlot = 0;
  public const int ParchmentSlot = 1;
  public const int OutputSlot = 2;

  /// <summary>Materials one draft consumes.</summary>
  public const int MediumCost = 1;
  public const int ParchmentCost = 1;

  /// <summary>The Draw button's packet: the chosen diagram's code, drafted server-side.</summary>
  public const int PacketIdDraft = FirstMachinePacketId;

  protected override MachineSlotSpec[] SlotSpecs =>
    [
      MachineSlotSpec.Input(IsDrawingMedium, "#3A3A3A"),
      MachineSlotSpec.Input(IsParchment, "#D9C9A3"),
      MachineSlotSpec.Output(),
    ];

  public override string InventoryClassName => "designtable";

  /// <summary>The diagram code of the last Draw press a constructed table received, set before the draft is tried,
  /// so a refused press sets it too. Null until the first such press.</summary>
  [Persist("dt_selected")]
  public string? SelectedType { get; set; }

  /// <summary>The name of the construction stage that pays the board; the table is built once it is
  /// paid.</summary>
  public const string BoardStage = "board";

  /// <inheritdoc/>
  protected override string BuiltStage => BoardStage;

  #region Drawn state

  /// <summary>The drawing's element set for the built stages and the table's contents.</summary>
  /// <param name="built">The selective elements the paid stages have added; null reads as none.</param>
  /// <param name="medium">Whether the medium slot holds a drawing medium.</param>
  /// <param name="sheets">The parchment count in its slot; the drawing shows up to <see cref="MaxDrawnSheets"/>.</param>
  /// <param name="diagram">Whether the output slot holds a diagram.</param>
  /// <param name="lit">Whether the candles are lit.</param>
  /// <returns>The built elements with the candles split into body and flames, and the slot contents
  /// added where the board that carries them is built.</returns>
  public static string[] Compose(
    string[]? built,
    bool medium,
    int sheets,
    bool diagram,
    bool lit
  ) {
    var elements = new List<string>();
    foreach (string element in built ?? []) {
      if (element != "Candles/*") {
        elements.Add(element);
        continue;
      }
      elements.AddRange(Candles(lit));
    }

    if (elements.Contains("Board/*")) {
      elements.Add("Papers/*");
      if (medium)
        elements.Add("Charcoal/*");
      for (int i = 1; i <= Math.Min(sheets, MaxDrawnSheets); i++)
        elements.Add($"PaperStack/Sheet{i}/*");
      if (diagram)
        elements.Add("Scrolls/*");
    }
    return [.. elements];
  }

  /// <summary>Sheets of parchment the drawing shows in its stack.</summary>
  public const int MaxDrawnSheets = 5;

  /// <inheritdoc/>
  protected override string[]? Compose(string[]? built) =>
    Compose(
      built,
      !Inventory[MediumSlot].Empty,
      Inventory[ParchmentSlot].StackSize,
      !Inventory[OutputSlot].Empty,
      Lit
    );

  /// <inheritdoc/>
  protected override string DrawnKey() =>
    $"{!Inventory[MediumSlot].Empty}|{Math.Min(Inventory[ParchmentSlot].StackSize, MaxDrawnSheets)}|{!Inventory[OutputSlot].Empty}|{Lit}";

  #endregion

  #region Interaction

  /// <summary>Right-click: toggles the drafting window.</summary>
  public override void OnInteract(IPlayer byPlayer) => ToggleWindow(byPlayer);

  protected override GuiDialogBlockEntity CreateDialog(ICoreClientAPI capi) =>
    new GuiDialogDesignTable(
      Lang.Get("iiex:designtable-title"),
      Inventory,
      Pos,
      capi,
      SelectedType
    );

  /// <summary>Handles the Draw request; every other window packet is the station's own protocol.</summary>
  protected override bool OnStationPacket(
    IPlayer player,
    int packetid,
    byte[] data
  ) {
    if (packetid != PacketIdDraft || !IsConstructed)
      return false;

    string diagramCode = SerializerUtil.Deserialize<string>(data);
    if (
      Api.World.GetItem(new AssetLocation(diagramCode)) is { } drawn
      && IsDiagram(drawn)
    )
      SelectedType = diagramCode;
    if (!TryDraft(diagramCode) && player is IServerPlayer server)
      if (DraftRefusal(diagramCode) is { } code)
        server.SendIngameError(code);
    return true;
  }

  #endregion

  #region Draft logic (pure where it can be; unit-tested)

  /// <summary>One order for each loaded diagram item: a drawing medium in <see cref="MediumSlot"/> and
  /// parchment in <see cref="ParchmentSlot"/>, pressed through <see cref="PacketIdDraft"/> with the diagram's
  /// short code, the product taken from <see cref="OutputSlot"/>. Empty when parchment is not loaded.</summary>
  public IReadOnlyList<CraftOrder> Orders(IWorldAccessor world) {
    Item? parchment = world.GetItem(new AssetLocation(ParchmentCode));
    if (parchment == null)
      return [];

    var orders = new List<CraftOrder>();
    foreach (Item item in world.Items) {
      if (!IsDiagram(item))
        continue;
      var medium = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = new AssetLocation("game:*"),
        AllowedVariants = [.. DrawingMedia.Select(m => m["game:".Length..])],
        Quantity = MediumCost,
        MatchingType = IRecipeIngredient.GetMatchType("game:*", false),
      };
      var paper = new CraftingRecipeIngredient {
        Type = EnumItemClass.Item,
        Code = parchment.Code,
        Quantity = ParchmentCost,
        ResolvedItemStack = new ItemStack(parchment, ParchmentCost),
      };
      orders.Add(
        new CraftOrder(
          item.Code.ToShortString(),
          [
            new CraftInput(MediumSlot, "medium", medium),
            new CraftInput(ParchmentSlot, "parchment", paper),
          ],
          PacketIdDraft,
          SerializerUtil.Serialize(item.Code.ToShortString()),
          [OutputSlot],
          new ItemStack(item)
        )
      );
    }
    return orders;
  }

  /// <summary>Whether the item is a drafted plan.</summary>
  /// <returns>False for a null item or one that is not a diagram.</returns>
  public static bool IsDiagram(Item? item) => RecipeDiagram.IsDiagram(item);

  /// <summary>Codes of the drawing media: vanilla charcoal and the three coals mined from ore.</summary>
  public static readonly IReadOnlySet<string> DrawingMedia = new HashSet<string>
  {
    "game:charcoal",
    "game:ore-lignite",
    "game:ore-bituminouscoal",
    "game:ore-anthracite",
  };

  /// <summary>The code of vanilla parchment.</summary>
  public const string ParchmentCode = "game:paper-parchment";

  /// <summary>Whether the stack is a drawing medium, one of <see cref="DrawingMedia"/>.</summary>
  /// <returns>False for a null or empty stack.</returns>
  public static bool IsDrawingMedium(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
    && DrawingMedia.Contains(code.ToString());

  /// <summary>Whether the stack is vanilla parchment, <see cref="ParchmentCode"/>.</summary>
  /// <returns>False for a null or empty stack.</returns>
  public static bool IsParchment(ItemStack? stack) =>
    stack?.Collectible?.Code?.ToString() == ParchmentCode;

  /// <summary>Both inputs are present in sufficient quantity to draft one diagram.</summary>
  public bool HasInputs =>
    IsDrawingMedium(Inventory[MediumSlot].Itemstack)
    && Inventory[MediumSlot].StackSize >= MediumCost
    && IsParchment(Inventory[ParchmentSlot].Itemstack)
    && Inventory[ParchmentSlot].StackSize >= ParchmentCost;

  /// <summary>Items in the medium slot; 0 when it is empty.</summary>
  public int MediumCount => Inventory[MediumSlot].StackSize;

  /// <summary>Items in the parchment slot; 0 when it is empty.</summary>
  public int ParchmentCount => Inventory[ParchmentSlot].StackSize;

  /// <summary>Diagrams in the output slot; 0 when it is empty.</summary>
  public int DrawnCount => Inventory[OutputSlot].StackSize;

  /// <summary>Full code of the diagram in the output slot; empty when the slot is empty.</summary>
  public string DrawnCode =>
    Inventory[OutputSlot].Itemstack?.Collectible.Code.ToString() ?? "";

  /// <summary>Draws <paramref name="diagramCode"/> onto parchment: consumes one medium and one parchment and
  /// puts the diagram in the output slot. Server-side; mutates the inventory.</summary>
  /// <returns>False when the inputs are missing, the code resolves to no item or to one that is not a diagram
  /// (<see cref="IsDiagram"/>), or the output slot cannot take another.</returns>
  public bool TryDraft(string diagramCode) {
    if (!HasInputs)
      return false;

    Item? diagram = Api.World.GetItem(new AssetLocation(diagramCode));
    if (diagram == null || !IsDiagram(diagram))
      return false;

    ItemSlot output = Inventory[OutputSlot];
    if (OutputBlocks(diagram))
      return false;

    Inventory[MediumSlot].TakeOut(MediumCost);
    Inventory[ParchmentSlot].TakeOut(ParchmentCost);
    if (output.Empty)
      output.Itemstack = new ItemStack(diagram, 1);
    else
      output.Itemstack.StackSize++;

    Inventory[MediumSlot].MarkDirty();
    Inventory[ParchmentSlot].MarkDirty();
    output.MarkDirty();
    MarkDirty();
    return true;
  }

  // The output holds another diagram or a full stack of this one.
  private bool OutputBlocks(Item diagram) {
    ItemSlot output = Inventory[OutputSlot];
    return !output.Empty
      && (
        output.Itemstack.Collectible.Id != diagram.Id
        || output.StackSize >= output.Itemstack.Collectible.MaxStackSize
      );
  }

  // The error code for a refusal a player can reach; null when the code names no diagram.
  private string? DraftRefusal(string diagramCode) {
    if (!HasInputs)
      return "iiex-designtable-noinputs";
    Item? diagram = Api.World.GetItem(new AssetLocation(diagramCode));
    if (diagram == null || !IsDiagram(diagram))
      return null;
    return OutputBlocks(diagram) ? "iiex-designtable-outputfull" : null;
  }

  #endregion

  // The container base persists the inventory; only the selected diagram is carried here.
}

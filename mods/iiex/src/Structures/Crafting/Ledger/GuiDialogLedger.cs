using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using ExpandedLib;
using ExpandedLib.Bills;
using ExpandedLib.Machines;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Crafting.Ledger;

/// <summary>The order ledger's window: the diagram or item slot, the medium slot, and two tabs, the player's
/// draft with its bill and the open orders or the history, either bill as a list or as a
/// <see cref="LedgerChart"/>. Every change is a request to the server and shows when the book comes back; only
/// the title and the note are typed here and sent when the window is left, its tab is changed or the order is
/// entered. It owns <see cref="LedgerBills"/> and disposes it with the window.</summary>
public class GuiDialogLedger : GuiDialogBlockEntity {
  /// <summary>The tab of the bill, and of the orders.</summary>
  public const int BillTab = 0;
  public const int OrdersTab = 1;

  private const string LessZone = "less";
  private const string MoreZone = "more";
  private const string CountZone = "count";
  private const string RouteZone = "route";
  private const string SwitchZone = "switch";
  private const string RemoveZone = "remove";

  /// <summary>The widest a way's button is drawn, in GUI units.</summary>
  private const double WayWidth = 180;

  /// <summary>Where a bill line's button ends, in GUI units.</summary>
  private const double SwitchRight = 492;

  /// <summary>The content's size in GUI units, and the most it grows to on a large screen while it shows the
  /// chart.</summary>
  private const double ContentWidth = 900;
  private const double ContentHeight = 506;
  private const double MaxChartWidth = 1240;
  private const double MaxChartHeight = 820;

  /// <summary>What the screen keeps beside and above the content of a window with the chart, in GUI
  /// units.</summary>
  private const double ScreenBeside = 80;
  private const double ScreenAbove = 130;

  private readonly ICoreClientAPI _capi;
  private readonly BlockEntityLedger _ledger;
  private readonly string _title;
  private readonly LedgerBills _bills;
  private readonly StackHover _hover;

  private int _tab;
  private bool _disposed;
  private IReadOnlyList<IReadOnlyList<ItemStack>> _makes = [];
  private string _makesEmpty = "";
  private int _selected;
  private int _variant;
  private int _count = 1;
  private StationListPane? _listPane;
  private LedgerRowsPane? _headsPane;
  private LedgerRowsPane? _billPane;
  private LedgerRowsPane? _ordersPane;
  private LedgerRowsPane? _orderPane;
  private LedgerChartPane? _chartPane;

  private bool _chart;
  private (LedgerBill Bill, LedgerChart Chart)? _charted;
  private string _orderTitle = "";
  private string _orderNote = "";
  private (string Title, string Note) _sent = ("", "");
  private bool _hadDraft;
  private int? _entering;
  private LedgerBill? _draftBill;

  // Null until an order is chosen, which shows the first listed; 0 once none is selected.
  private int? _order;
  private bool _history;
  private (int Number, bool Done)? _shown;
  private IReadOnlyList<string> _orderKeys = [];
  private IReadOnlyList<IReadOnlyList<BillOption>> _orderOptions = [];
  private (int Number, LedgerBill Bill)? _orderBill;

  /// <param name="title">The title bar's text.</param>
  /// <param name="ledger">The counter whose slots the window shows.</param>
  /// <param name="capi">The client api.</param>
  /// <param name="bills">Reads of the bill engine; disposed with the window.</param>
  public GuiDialogLedger(
    string title,
    BlockEntityLedger ledger,
    ICoreClientAPI capi,
    LedgerBills bills
  )
    : base(title, ledger.Inventory, ledger.Pos, capi) {
    _capi = capi;
    _ledger = ledger;
    _title = title;
    _bills = bills;
    _hover = new StackHover(capi);

    if (IsDuplicate)
      return;

    if (Draft is { } draft) {
      _hadDraft = true;
      _sent = (draft.Title, draft.Note);
      (_orderTitle, _orderNote) = _sent;
    }
    _tab = ledger.ShownTab;
    _order = ledger.ShownOrder > 0 ? ledger.ShownOrder : null;
    _chart = ledger.ShownChart;
    Inventory.SlotModified += OnSlotModified;
    _ledger.BookChanged += OnBookChanged;
    Compose();
  }

  /// <summary>The products of each row of the list, one row a layout.</summary>
  public IReadOnlyList<IReadOnlyList<ItemStack>> Makes => _makes;

  /// <summary>What the list says while it is empty: that nothing can be ordered from the thing in the slot, or
  /// that the bill is being read; empty for an empty slot.</summary>
  public string MakesEmpty => _makesEmpty;

  /// <summary>The row the controls under the list act on, or -1 when the list is empty.</summary>
  public int Selected => _makes.Count == 0 ? -1 : _selected;

  /// <summary>The product the controls act on, or null when the list is empty.</summary>
  public ItemStack? Product =>
    _makes.Count == 0 ? null : _makes[_selected][_variant];

  /// <summary>How many of the product are to be ordered, 1 to <see cref="LedgerBook.MaxCount"/>.</summary>
  public int Count => _count;

  /// <summary>The tab shown.</summary>
  public int Tab => _tab;

  /// <summary>Whether the bill is shown as a chart instead of a list.</summary>
  public bool Chart => _chart;

  /// <summary>The title and the note as typed.</summary>
  public (string Title, string Note) Typed => (_orderTitle, _orderNote);

  /// <summary>The number of the order shown on the orders tab; 0 for none.</summary>
  public int Order => _order ?? 0;

  /// <summary>Whether the orders tab lists the history instead of the open orders.</summary>
  public bool History => _history;

  private string Uid => _capi.World.Player.PlayerUID;

  private LedgerDraft? Draft => _ledger.Book.Draft(Uid);

  private void OnSlotModified(int slotId) {
    if (slotId == BlockEntityLedger.InputSlot)
      ReadMakes();
    else
      ShowMedium();
  }

  private static CairoFont Font(float size = 14f) =>
    CairoFont.WhiteSmallText().WithFontSize(size);

  private void Compose() {
    SingleComposer?.Dispose();
    var labelFont = CairoFont.WhiteSmallText();
    var tabFont = CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold);

    ElementBounds bg = ElementBounds.Fill.WithFixedPadding(
      GuiStyle.ElementToDialogPadding
    );
    bg.BothSizing = ElementSizing.FitToChildren;
    (double width, double height) = ContentSize;
    bg.WithChild(ElementBounds.Fixed(0, 0, width, height));
    ElementBounds dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(
      EnumDialogArea.CenterMiddle
    );

    GuiTab[] tabs =
    [
      new GuiTab { Name = Lang.Get("iiex:ledger-tab-bill"), DataInt = BillTab },
      new GuiTab
      {
        Name = Lang.Get("iiex:ledger-tab-orders"),
        DataInt = OrdersTab,
      },
    ];

    GuiComposer composer = _capi
      .Gui.CreateCompo("ledger" + _ledger.Pos, dialog)
      .AddShadedDialogBG(bg, true)
      .AddDialogTitleBar(_title, CloseIconPressed)
      .AddHorizontalTabs(
        tabs,
        ElementBounds.Fixed(0, -25, 300, 25),
        OnTabClicked,
        tabFont,
        tabFont,
        "tabs"
      )
      .BeginChildElements(bg)
      .AddStaticText(
        Lang.Get("iiex:ledger-input"),
        labelFont,
        ElementBounds.Fixed(0, 37, 300, 18)
      )
      .AddItemSlotGrid(
        Inventory,
        DoSendPacket,
        1,
        [BlockEntityLedger.InputSlot],
        ElementStdBounds.SlotGrid(EnumDialogArea.LeftTop, 0, 59, 1, 1)
      )
      .AddDynamicText(
        "",
        Font(17f),
        ElementBounds.Fixed(58, 59, 300, 51),
        "inputname"
      )
      .AddStaticText(
        Lang.Get("iiex:ledger-medium"),
        labelFont,
        ElementBounds.Fixed(380, 37, 150, 18)
      )
      .AddItemSlotGrid(
        Inventory,
        DoSendPacket,
        1,
        [BlockEntityLedger.MediumSlot],
        ElementStdBounds.SlotGrid(EnumDialogArea.LeftTop, 380, 59, 1, 1)
      )
      .AddDynamicText(
        "",
        CairoFont.WhiteSmallText(),
        ElementBounds.Fixed(438, 59, 442, 51),
        "mediumhint"
      )
      .AddToggleButton(
        Lang.Get("iiex:ledger-list"),
        labelFont,
        _ => OnChartClicked(false),
        ElementBounds.Fixed(width - 200, 33, 86, 22),
        "list"
      )
      .AddToggleButton(
        Lang.Get("iiex:ledger-chart"),
        labelFont,
        _ => OnChartClicked(true),
        ElementBounds.Fixed(width - 106, 33, 86, 22),
        "chart"
      )
      .AddAutoSizeHoverText(
        Lang.Get("iiex:ledger-charthint"),
        CairoFont.WhiteDetailText(),
        300,
        ElementBounds.Fixed(width - 106, 33, 86, 22),
        "charttip"
      );

    _listPane = null;
    _headsPane = null;
    _billPane = null;
    _ordersPane = null;
    _orderPane = null;
    _chartPane = null;
    _shown = null;
    if (_chart)
      AddChart(composer, width, height);
    else if (_tab == BillTab) {
      _listPane = new StationListPane(
        _capi,
        ElementBounds.Fixed(3, 149, 317, 254),
        OnRowChosen,
        _hover
      );
      composer = composer
        .AddStaticText(
          Lang.Get("iiex:ledger-makes"),
          labelFont,
          ElementBounds.Fixed(0, 124, 340, 18)
        )
        .AddInset(StationListPane.InsetOf(_listPane.Bounds), 3)
        .AddInteractiveElement(_listPane, "makes")
        .AddVerticalScrollbar(
          offset => _listPane.ScrollOffset = offset,
          ElementBounds.Fixed(320, 146, 20, 260),
          "makesscroll"
        )
        .AddDynamicText(
          "",
          Font(17f),
          ElementBounds.Fixed(0, 417, 292, 22),
          "variantname"
        )
        .AddSmallButton(
          ">",
          OnVariantClicked,
          ElementBounds.Fixed(296, 412, 24, 28),
          EnumButtonStyle.Normal,
          "variant"
        )
        .AddSmallButton(
          "-",
          () => Step(-1),
          ElementBounds.Fixed(0, 444, 24, 28),
          EnumButtonStyle.Normal,
          "less"
        )
        .AddDynamicText(
          "",
          Font(17f).WithOrientation(EnumTextOrientation.Center),
          ElementBounds.Fixed(28, 449, 34, 22),
          "count"
        )
        .AddSmallButton(
          "+",
          () => Step(1),
          ElementBounds.Fixed(66, 444, 24, 28),
          EnumButtonStyle.Normal,
          "more"
        )
        .AddSmallButton(
          Lang.Get("iiex:ledger-add"),
          OnAddClicked,
          ElementBounds.Fixed(200, 444, 120, 28),
          EnumButtonStyle.Normal,
          "add"
        )
        .AddTextInput(
          ElementBounds.Fixed(364, 124, 516, 22),
          text => OnTyped(ref _orderTitle, text),
          labelFont,
          "title"
        )
        .AddTextInput(
          ElementBounds.Fixed(364, 150, 516, 22),
          text => OnTyped(ref _orderNote, text),
          labelFont,
          "note"
        );
      AddDraftButtons(composer, 364, 476);
      _headsPane = AddRows(
        composer,
        "heads",
        364,
        178,
        496,
        100,
        OnHeadClicked
      );
      _billPane = AddRows(composer, "bill", 364, 284, 496, 186, OnBillClicked);
    } else {
      composer = composer
        .AddToggleButton(
          Lang.Get("iiex:ledger-open"),
          labelFont,
          _ => OnListClicked(false),
          ElementBounds.Fixed(0, 124, 165, 22),
          "open"
        )
        .AddToggleButton(
          Lang.Get("iiex:ledger-history"),
          labelFont,
          _ => OnListClicked(true),
          ElementBounds.Fixed(175, 124, 165, 22),
          "history"
        );
      AddOrderButtons(composer, 364, 476);
      _ordersPane = AddRows(
        composer,
        "orders",
        0,
        150,
        320,
        320,
        OnOrderClicked
      );
      _orderPane = AddRows(
        composer,
        "order",
        364,
        124,
        496,
        346,
        OnOrderLineClicked
      );
    }

    SingleComposer = composer.EndChildElements().Compose();
    SingleComposer.GetHorizontalTabs("tabs").SetValue(_tab, false);
    SingleComposer.GetToggleButton("list").SetValue(!_chart);
    SingleComposer.GetToggleButton("chart").SetValue(_chart);
    if (_tab == BillTab && !_chart) {
      ComposeInput(
        "title",
        "ledger-title-hint",
        LedgerBook.MaxTitle,
        _orderTitle
      );
      ComposeInput("note", "ledger-note-hint", LedgerBook.MaxNote, _orderNote);
    }
    ReadMakes();
    ShowMedium();
    ShowBook();
  }

  private LedgerRowsPane AddRows(
    GuiComposer composer,
    string key,
    double x,
    double y,
    double width,
    double height,
    Action<int, string> onClick
  ) {
    var pane = new LedgerRowsPane(
      _capi,
      ElementBounds.Fixed(x + 3, y + 3, width - 3, height - 6),
      onClick,
      _hover
    );
    composer
      .AddInset(StationListPane.InsetOf(pane.Bounds), 3)
      .AddInteractiveElement(pane, key)
      .AddVerticalScrollbar(
        offset => pane.ScrollOffset = offset,
        ElementBounds.Fixed(x + width, y, 20, height),
        key + "scroll"
      );
    pane.Scrollbar = composer.GetScrollbar(key + "scroll");
    return pane;
  }

  private (double Width, double Height) ContentSize {
    get {
      double Grown(int screen, double beside, double least, double most) =>
        Math.Clamp(screen / RuntimeEnv.GUIScale - beside, least, most);

      return _chart
        ? (
          Grown(
            _capi.Render.FrameWidth,
            ScreenBeside,
            ContentWidth,
            MaxChartWidth
          ),
          Grown(
            _capi.Render.FrameHeight,
            ScreenAbove,
            ContentHeight,
            MaxChartHeight
          )
        )
        : (ContentWidth, ContentHeight);
    }
  }

  private void AddChart(GuiComposer composer, double width, double height) {
    double top = _tab == BillTab ? 120 : 146;
    ElementBounds bounds = ElementBounds.Fixed(
      0,
      top,
      width - 40,
      height - top - 36
    );
    if (_tab == BillTab)
      AddDraftButtons(composer, 0, height - 30);
    else {
      composer.AddDynamicText(
        "",
        CairoFont.WhiteSmallText().WithWeight(FontWeight.Bold),
        ElementBounds.Fixed(0, 122, width - 20, 20),
        "charttitle"
      );
      AddOrderButtons(composer, 0, height - 30);
    }
    _chartPane = new LedgerChartPane(_capi, bounds, OnChartNodeClicked, _hover);
    LedgerChartPane pane = _chartPane;
    composer
      .AddInteractiveElement(pane, "chartpane")
      .AddVerticalScrollbar(
        offset => pane.ScrollOffset = offset,
        ElementBounds.Fixed(width - 40, top, 20, height - top - 36),
        "chartscroll"
      );
    pane.Scrollbar = composer.GetScrollbar("chartscroll");
  }

  private void AddDraftButtons(GuiComposer composer, double x, double y) =>
    composer
      .AddSmallButton(
        Lang.Get("iiex:ledger-enter"),
        OnEnterClicked,
        ElementBounds.Fixed(x, y, 150, 30),
        EnumButtonStyle.Normal,
        "enter"
      )
      .AddSmallButton(
        Lang.Get("iiex:ledger-clear"),
        OnClearClicked,
        ElementBounds.Fixed(x + 166, y, 110, 30),
        EnumButtonStyle.Normal,
        "clear"
      );

  private void AddOrderButtons(GuiComposer composer, double x, double y) {
    AddOrderButton(composer, LedgerVerb.Take, x, y, 120);
    AddOrderButton(composer, LedgerVerb.Release, x, y, 120);
    AddOrderButton(composer, LedgerVerb.Complete, x + 130, y, 120);
    AddOrderButton(composer, LedgerVerb.Remove, x + 260, y, 120);
    AddOrderButton(composer, LedgerVerb.CopyToDraft, x + 390, y, 126);
  }

  private static string KeyOf(LedgerVerb verb) =>
    verb.ToString().ToLowerInvariant();

  private void AddOrderButton(
    GuiComposer composer,
    LedgerVerb verb,
    double x,
    double y,
    double width
  ) =>
    composer
      .AddSmallButton(
        Lang.Get("iiex:ledger-" + KeyOf(verb)),
        () => OnOrderButtonClicked(verb),
        ElementBounds.Fixed(x, y, width, 30),
        EnumButtonStyle.Normal,
        KeyOf(verb)
      )
      .AddAutoSizeHoverText(
        "",
        CairoFont.WhiteDetailText(),
        300,
        ElementBounds.Fixed(x, y, width, 30),
        KeyOf(verb) + "tip"
      );

  private void ComposeInput(string key, string hint, int length, string text) {
    GuiElementTextInput input = SingleComposer.GetTextInput(key);
    input.SetPlaceHolderText(Lang.Get("iiex:" + hint));
    input.SetMaxLength(length);
    input.SetValue(text);
  }

  private void OnTabClicked(int tab) {
    if (tab == _tab)
      return;
    SendText();
    _tab = tab;
    Compose();
  }

  private void OnChartClicked(bool chart) {
    if (chart != _chart) {
      _chart = chart;
      Compose();
      return;
    }
    SingleComposer.GetToggleButton("list").SetValue(!_chart);
    SingleComposer.GetToggleButton("chart").SetValue(_chart);
  }

  private void ReadMakes() {
    if (_disposed || SingleComposer == null)
      return;
    ItemSlot slot = Inventory[BlockEntityLedger.InputSlot];
    string empty = slot.Empty ? "" : Lang.Get("iiex:ledger-makes-none");
    if (slot.Empty) {
      _makes = [];
      SingleComposer
        .GetDynamicText("inputname")
        .SetNewText(Lang.Get("iiex:ledger-input-empty"));
    } else {
      ItemStack stack = slot.Itemstack;
      SingleComposer.GetDynamicText("inputname").SetNewText(stack.GetName());
      if (stack.Collectible is Item item && RecipeDiagram.IsDiagram(item))
        _makes =
        [
          .. DiagramCatalogue
            .Uses(_capi.World, item)
            .SelectMany(u => u.Products),
        ];
      else {
        bool? made = _bills.Made(stack.Collectible.Code.ToString(), ReadMakes);
        _makes =
          made == true
            ?
            [
              [new ItemStack(stack.Collectible)],
            ]
            : [];
        if (made == null)
          empty = Lang.Get("iiex:ledger-reading");
      }
    }
    _makesEmpty = empty;
    if (_tab != BillTab || _listPane == null)
      return;

    _selected = 0;
    _variant = 0;
    _listPane.SetEntries(
      [.. _makes.Select(products => new StationListEntry(products))],
      _makesEmpty
    );
    _listPane.Selected = _makes.Count == 0 ? -1 : 0;
    GuiElementScrollbar scroll = SingleComposer.GetScrollbar("makesscroll");
    scroll.SetHeights(
      (float)_listPane.Bounds.InnerHeight,
      _listPane.TotalHeight
    );
    scroll.CurrentYPosition = 0;
    ShowControls();
  }

  private void OnRowChosen(int row) {
    if (row < 0 || row >= _makes.Count)
      return;
    _selected = row;
    _variant = 0;
    _listPane!.Selected = row;
    ShowControls();
  }

  private bool OnVariantClicked() {
    if (_makes.Count == 0)
      return true;
    _variant = (_variant + 1) % _makes[_selected].Count;
    ShowControls();
    return true;
  }

  private bool Step(int by) {
    _count = Math.Clamp(_count + by, 1, LedgerBook.MaxCount);
    ShowControls();
    return true;
  }

  /// <summary>The text beside the variant button for a product: what its name adds to the layout's name,
  /// without the brackets round it. A name that opens with its brick gives the brick alone.</summary>
  /// <param name="stack">A product of a row.</param>
  internal static string VariantText(ItemStack stack) {
    string name = stack.GetName();
    string layout = StationListPane.RowText(stack).TrimEnd(')');
    if (name.StartsWith(layout, StringComparison.Ordinal))
      return name[layout.Length..].Trim(' ', ',', ':', '-', '(', ')');
    return stack.Block?.Variant["brick"] is { } brick
      ? Lang.GetIfExists($"{stack.Block.Code.Domain}:brickname-{brick}") ?? name
      : name;
  }

  private void ShowControls() {
    bool any = _makes.Count > 0;
    var variant = (GuiElementTextButton)SingleComposer["variant"];
    variant.Visible = any && _makes[_selected].Count > 1;
    SingleComposer
      .GetDynamicText("variantname")
      .SetNewText(any ? VariantText(Product!) : "");
    ((GuiElementTextButton)SingleComposer["less"]).Visible = any;
    ((GuiElementTextButton)SingleComposer["more"]).Visible = any;
    ((GuiElementTextButton)SingleComposer["add"]).Visible = any;
    SingleComposer
      .GetDynamicText("count")
      .SetNewText(any ? _count.ToString() : "");
  }

  private void ShowMedium() {
    if (_disposed || SingleComposer == null)
      return;
    SingleComposer
      .GetDynamicText("mediumhint")
      .SetNewText(
        Inventory[BlockEntityLedger.MediumSlot].Empty
          ? Lang.Get("game:ingameerror-iiex-ledger-nomedium")
          : ""
      );
  }

  #region Requests

  private void Send(
    LedgerVerb verb,
    string key = "",
    int count = 0,
    string title = "",
    string note = "",
    int number = 0
  ) =>
    _capi.Network.SendBlockEntityPacket(
      _ledger.Pos,
      BlockEntityLedger.PacketIdRequest,
      SerializerUtil.Serialize(
        new LedgerRequest {
          Verb = verb,
          Number = number,
          Key = key,
          Count = count,
          Title = title,
          Note = note,
        }
      )
    );

  private void SendChoices(int number, IReadOnlyList<BillChoice> choices) =>
    _capi.Network.SendBlockEntityPacket(
      _ledger.Pos,
      BlockEntityLedger.PacketIdRequest,
      SerializerUtil.Serialize(
        new LedgerRequest {
          Verb = LedgerVerb.Choose,
          Number = number,
          Of = [.. choices.Select(c => c.Of)],
          Takes = [.. choices.Select(c => c.Take)],
        }
      )
    );

  // Compared with the text last sent, not with the tree's: the tree still holds the old draft right after Enter.
  private void SendText() {
    if (Typed == _sent)
      return;
    _sent = Typed;
    Send(LedgerVerb.SetText, title: _orderTitle, note: _orderNote);
  }

  private bool OnAddClicked() {
    if (Product is not { } product)
      return true;
    Send(LedgerVerb.AddHead, product.Collectible.Code.ToString(), _count);
    _count = 1;
    ShowControls();
    return true;
  }

  private bool OnEnterClicked() {
    _entering = _ledger.Book.Next;
    SendText();
    Send(LedgerVerb.Enter);
    return true;
  }

  private bool OnClearClicked() {
    ClearText();
    Send(LedgerVerb.ClearDraft);
    return true;
  }

  private void OnTyped(ref string field, string text) {
    field = text;
    ShowDraftButtons();
  }

  private void ClearText() {
    _sent = ("", "");
    _orderTitle = "";
    _orderNote = "";
    if (_tab != BillTab || _chart)
      return;
    SingleComposer.GetTextInput("title").SetValue("");
    SingleComposer.GetTextInput("note").SetValue("");
  }

  private void OnHeadClicked(int row, string zone) {
    if (Draft is not { } draft || row >= draft.Heads.Count)
      return;
    LedgerHead head = draft.Heads[row];
    switch (zone) {
      case LessZone:
        Send(LedgerVerb.SetCount, head.Code, head.Count - 1);
        break;
      case MoreZone:
        Send(LedgerVerb.AddHead, head.Code, 1);
        break;
      case RouteZone:
        IReadOnlyList<BillWay> ways = WaysOf(head.Code);
        int next = (WayOf(ways, head) + 1) % ways.Count;
        SendChoices(
          0,
          [new BillChoice(head.Code, next == 0 ? "" : ways[next].Take)]
        );
        break;
      case RemoveZone:
        Send(LedgerVerb.SetCount, head.Code, 0);
        break;
    }
  }

  private void OnBillClicked(int row, string zone) {
    if (_draftBill is not { } bill || row >= bill.Lines.Count)
      return;
    if (zone == SwitchZone)
      SendChoices(0, NextOf(bill.Options[row]).Choices);
    else if (bill.Adds[row] > 0)
      Send(LedgerVerb.AddHead, bill.Lines[row].Line!.Code, bill.Adds[row]);
  }

  private void OnOrderClicked(int row, string zone) {
    _order = Listed[row].Number;
    ShowOrders();
  }

  private void OnListClicked(bool history) {
    if (history != _history) {
      _history = history;
      _order = null;
    }
    ShowOrders();
  }

  private void OnOrderLineClicked(int row, string zone) {
    if (zone == LedgerRowsPane.TickZone)
      Send(LedgerVerb.Tick, _orderKeys[row], number: Order);
    else if (zone == SwitchZone)
      SendChoices(Order, NextOf(_orderOptions[row]).Choices);
  }

  // An order's rows open with its title, note and products, which the chart's lines do not count.
  private void OnChartNodeClicked(int line, string zone) {
    if (_tab == BillTab)
      OnBillClicked(line, zone);
    else
      OnOrderLineClicked(
        _orderKeys.Count - _chartPane!.Rows.Count + line,
        zone
      );
  }

  private bool OnOrderButtonClicked(LedgerVerb verb) {
    Send(verb, number: Order);
    if (verb == LedgerVerb.CopyToDraft)
      OnTabClicked(BillTab);
    return true;
  }

  #endregion

  #region The book

  private void OnBookChanged() {
    if (_disposed || SingleComposer == null)
      return;
    LedgerOrder? entered = _entering is { } from
      ? _ledger.Book.Open.LastOrDefault(o =>
        o.AuthorUid == Uid && o.Number >= from
      )
      : null;
    bool has = Draft != null;
    if (entered != null)
      _order = entered.Number;
    // A draft of a title alone is made and entered within one tick, so no tree ever shows it.
    if (entered != null || (_hadDraft && !has)) {
      _entering = null;
      ClearText();
    }
    _hadDraft = has;
    ShowMedium();
    ShowBook();
  }

  private void ShowBook() {
    if (_tab == BillTab)
      ShowDraft();
    else
      ShowOrders();
  }

  private void SetRows(
    LedgerRowsPane pane,
    IReadOnlyList<LedgerRow> rows,
    string emptyText = ""
  ) {
    float visible = (float)pane.Bounds.InnerHeight;
    float offset = pane.ScrollOffset;
    pane.SetRows(rows, emptyText);
    offset = Math.Clamp(offset, 0, Math.Max(0, pane.TotalHeight - visible));
    pane.Scrollbar!.SetHeights(visible, pane.TotalHeight);
    pane.Scrollbar.CurrentYPosition = offset;
    pane.ScrollOffset = offset;
  }

  private void ShowChart(
    LedgerBill? bill,
    IReadOnlyList<LedgerRow> rows,
    IReadOnlyList<IReadOnlyList<BillOption>> options,
    string emptyText
  ) {
    LedgerChartPane pane = _chartPane!;
    BillLine?[] lines = bill == null ? [] : [.. bill.Lines.Select(l => l.Line)];
    if (bill == null)
      _charted = null;
    else if (_charted?.Bill != bill)
      _charted = (bill, LedgerChart.Of(lines));
    pane.Set(
      _charted?.Chart ?? LedgerChart.Of([]),
      [.. rows.Select((row, i) => ChartRow(row, options[i]))],
      lines,
      emptyText
    );
    float visible = (float)pane.Bounds.InnerHeight;
    float offset = Math.Clamp(
      pane.ScrollOffset,
      0,
      Math.Max(0, pane.TotalHeight - visible)
    );
    pane.Scrollbar!.SetHeights(visible, pane.TotalHeight);
    pane.Scrollbar.CurrentYPosition = offset;
    pane.ScrollOffset = offset;
  }

  /// <summary>A bill row as the chart takes it, all it says in its tooltip.</summary>
  private static LedgerRow ChartRow(
    LedgerRow row,
    IReadOnlyList<BillOption> options
  ) =>
    row with {
      Tooltip = Joined(
        row.Text,
        row.Tooltip,
        options.Count > 1
          ? Lang.Get(
            "iiex:ledger-chart-switch",
            CurrentOf(options) + 1,
            options.Count,
            options[CurrentOf(options)].Text,
            NextOf(options).Text
          )
          : "",
        row.Ticked == false ? Lang.Get("iiex:ledger-chart-tick") : ""
      ),
    };

  private ItemStack? StackOf(string code) {
    var at = new AssetLocation(code);
    CollectibleObject? made =
      (CollectibleObject?)_capi.World.GetItem(at) ?? _capi.World.GetBlock(at);
    return made == null ? null : new ItemStack(made);
  }

  private static string NameOf(string code, ItemStack? stack) =>
    stack?.GetName() ?? $"{code}: " + Lang.Get(ExlibLang.BillNoroute);

  private IReadOnlyList<BillWay> WaysOf(string code) =>
    _draftBill?.Ways.GetValueOrDefault(code) ?? [];

  private int WayOf(IReadOnlyList<BillWay> ways, LedgerHead head) {
    string? take = Draft?.Choices.FirstOrDefault(c => c.Of == head.Code)?.Take;
    return Math.Max(0, ways.IndexOf(w => w.IsNamedBy(take)));
  }

  private static int CurrentOf(IReadOnlyList<BillOption> options) =>
    options.IndexOf(o => o.Current);

  private static BillOption NextOf(IReadOnlyList<BillOption> options) =>
    options[(CurrentOf(options) + 1) % options.Count];

  private void ShowDraftButtons() {
    bool any =
      Draft is { Heads.Count: > 0 }
      || !string.IsNullOrWhiteSpace(_orderTitle)
      || !string.IsNullOrWhiteSpace(_orderNote);
    SingleComposer.GetButton("enter").Enabled = any;
    SingleComposer.GetButton("clear").Enabled = any;
  }

  // While a changed draft's bill is read the lines of the one before stay.
  private void ShowDraft() {
    if (_disposed || (_billPane == null && _chartPane == null))
      return;
    IReadOnlyList<LedgerHead> heads = Draft?.Heads ?? [];
    _draftBill =
      heads.Count == 0
        ? null
        : _bills.Get(heads, Draft!.Choices, ShowDraft) ?? _draftBill;
    LedgerRow[] rows =
      _draftBill == null
        ? []
        :
        [
          .. _draftBill.Lines.Select(
            (line, i) =>
              BillRow(line, _draftBill.Options[i]) is var row
                ? row with
                {
                  Live = _draftBill.Adds[i] > 0,
                  Tooltip = Joined(
                    row.Tooltip,
                    _draftBill.Adds[i] > 0
                      ? Lang.Get("iiex:ledger-addline")
                      : ""
                  ),
                }
                : row
          ),
        ];
    string reading =
      heads.Count == 0 || _draftBill != null
        ? ""
        : Lang.Get("iiex:ledger-reading");
    if (_chartPane != null)
      ShowChart(
        _draftBill,
        rows,
        _draftBill?.Options ?? [],
        heads.Count == 0 ? Lang.Get("iiex:ledger-chart-empty") : reading
      );
    else {
      SetRows(
        _headsPane!,
        [.. heads.Select(HeadRow)],
        Lang.Get("iiex:ledger-draft-empty")
      );
      SetRows(_billPane!, rows, reading);
    }
    ShowDraftButtons();
  }

  private LedgerRow HeadRow(LedgerHead head) {
    ItemStack? stack = StackOf(head.Code);
    var zones = new List<LedgerZone>
    {
      new(CountZone, 358, 38, head.Count.ToString()),
      new(RemoveZone, 470, 22, "x", true, Lang.Get("iiex:ledger-remove")),
    };
    if (head.Count > 1)
      zones.Add(new(LessZone, 334, 22, "-", true));
    if (head.Count < LedgerBook.MaxCount)
      zones.Add(new(MoreZone, 398, 22, "+", true));
    IReadOnlyList<BillWay> ways = WaysOf(head.Code);
    if (ways.Count > 1)
      zones.Add(WayButton(ways, WayOf(ways, head)));
    return new(
      stack == null ? [] : [stack],
      NameOf(head.Code, stack),
      Zones: zones
    );
  }

  /// <summary>The button of the way a product is made, its right edge beside the count. It reads the way, the
  /// material alone when the whole does not fit, and its number among the ways when neither does.</summary>
  private static LedgerZone WayButton(IReadOnlyList<BillWay> ways, int at) {
    BillWay way = ways[at];
    (string Label, double Width) button = new[]
    {
      way.Text,
      way.Material,
      $"{at + 1}/{ways.Count}",
    }
      .Where(label => label.Length > 0)
      .Select(label => (label, LedgerRowsPane.LabelWidth(label)))
      .SkipWhile(b => b.Item2 > WayWidth)
      .FirstOrDefault(($"{at + 1}/{ways.Count}", WayWidth));
    return new(
      RouteZone,
      328 - button.Width,
      button.Width,
      button.Label,
      true,
      Lang.Get("iiex:ledger-route", at + 1, ways.Count, way.Text)
    );
  }

  /// <summary>The button of a bill line with several sources, at its right edge: it reads the source a click
  /// changes the line to, or that one's number when its name does not fit.</summary>
  private static LedgerZone SwitchButton(IReadOnlyList<BillOption> options) {
    string next = NextOf(options).Text;
    int at = CurrentOf(options) + 1;
    string label =
      LedgerRowsPane.LabelWidth(next) <= WayWidth
        ? next
        : $"{at % options.Count + 1}/{options.Count}";
    double width = LedgerRowsPane.LabelWidth(label);
    return new(
      SwitchZone,
      SwitchRight - width,
      width,
      label,
      true,
      Lang.Get("iiex:ledger-switch", at, options.Count, next)
    );
  }

  private LedgerRow BillRow(
    BillTextLine line,
    IReadOnlyList<BillOption> options
  ) =>
    new(
      line.Stacks,
      line.Text,
      Zones: options.Count > 1 ? [SwitchButton(options)] : null,
      Tooltip: LedgerBills.Purpose(_capi.World, line.Line),
      Heading: line.Line == null,
      Pins: line.Line == null
    );

  private static string Joined(params string[] parts) =>
    string.Join('\n', parts.Where(p => p.Length > 0));

  private string TitleOf(LedgerOrder order) =>
    order.Title.Length > 0 ? order.Title
    : order.Heads.Count > 0
      ? NameOf(order.Heads[0].Code, StackOf(order.Heads[0].Code))
    : order.Note;

  private IReadOnlyList<LedgerOrder> Listed =>
    _history ? [.. _ledger.Book.History.Reverse()] : _ledger.Book.Open;

  private void ShowOrders() {
    if (_disposed || (_orderPane == null && _chartPane == null))
      return;
    LedgerOrder? order = _order is { } number
      ? _ledger.Book.Order(number)
      : Listed.FirstOrDefault();
    _order = order?.Number ?? 0;
    if (order != null)
      _history = order.Done;
    (int, bool) shown = (Order, _history);
    bool moved = shown != _shown;
    _shown = shown;
    ShowOrderButtons(order);

    List<(LedgerRow Row, string Key, IReadOnlyList<BillOption> Options)> lines =
      order == null ? [] : OrderRows(order);
    _orderKeys = [.. lines.Select(l => l.Key)];
    _orderOptions = [.. lines.Select(l => l.Options)];
    if (_chartPane != null) {
      ShowOrderChart(order, [.. lines.Select(l => l.Row)]);
      return;
    }
    SingleComposer.GetToggleButton("open").SetValue(!_history);
    SingleComposer.GetToggleButton("history").SetValue(_history);
    if (moved)
      _orderPane!.ScrollOffset = 0;
    SetRows(_orderPane!, [.. lines.Select(l => l.Row)]);

    IReadOnlyList<LedgerOrder> listed = Listed;
    SetRows(
      _ordersPane!,
      [.. listed.Select(ListRow)],
      Lang.Get("iiex:ledger-orders-none")
    );
    _ordersPane.Selected = listed.IndexOf(o => o.Number == Order);
    if (moved && _ordersPane.Selected >= 0)
      ScrollTo(_ordersPane, _ordersPane.Selected);
  }

  private void ShowOrderChart(LedgerOrder? order, LedgerRow[] rows) {
    LedgerBill? bill = order is { Heads.Count: > 0 } ? BillOf(order) : null;
    int before = rows.Length - (bill?.Lines.Count ?? 0);
    SingleComposer
      .GetDynamicText("charttitle")
      .SetNewText(order == null ? "" : $"{order.Number}. {TitleOf(order)}");
    ShowChart(
      bill,
      bill == null ? [] : rows[before..],
      bill == null ? [] : [.. _orderOptions.Skip(before)],
      bill != null
        ? ""
        : Lang.Get(
          order == null ? "iiex:ledger-orders-none"
          : order.Heads.Count == 0 ? "iiex:ledger-chart-empty"
          : "iiex:ledger-reading"
        )
    );
  }

  private static void ScrollTo(LedgerRowsPane pane, int row) {
    double top = pane.RowTop(row);
    double least = top + pane.RowHeight(row) - pane.Bounds.InnerHeight;
    var offset = (float)Math.Max(Math.Min(pane.ScrollOffset, top), least);
    pane.Scrollbar!.CurrentYPosition = offset;
    pane.ScrollOffset = offset;
  }

  private LedgerRow ListRow(LedgerOrder order) =>
    new(
      [],
      $"{order.Number}. {TitleOf(order)}",
      order.Done
          ? Lang.Get(
            "iiex:ledger-completedby",
            order.CompletedBy,
            DayOf(order.Completed)
          )
        : order.Taker.Length > 0 ? Lang.Get("iiex:ledger-takenby", order.Taker)
        : Lang.Get("iiex:ledger-by", order.Author),
      DoneText(order),
      Live: true
    );

  /// <summary>The day of the world, counted from 1 on the day it began, for a calendar's total days, which
  /// do not start at 0.</summary>
  private int DayOf(double totalDays) {
    IGameCalendar calendar = _capi.World.Calendar;
    double began = Math.Floor(calendar.TotalDays - calendar.ElapsedDays);
    return (int)(Math.Floor(totalDays) - began) + 1;
  }

  private string DoneText(LedgerOrder order) {
    if (
      order.Done
      || order.Heads.Count == 0
      || _bills.Get(order.Heads, order.Choices, ShowOrders) is not { } bill
    )
      return "";
    string[] boxes =
    [
      .. order.Heads.Select(h => LedgerBills.HeadKey(h.Code)),
      .. bill.Keys.Where(k => k.Length > 0),
    ];
    return Lang.Get(
      "iiex:ledger-ticked",
      boxes.Count(order.Ticks.ContainsKey),
      boxes.Length
    );
  }

  private void ShowOrderButtons(LedgerOrder? order) {
    bool taken = order is { TakerUid.Length: > 0 };
    ShowOrderButton(LedgerVerb.Take, order, !_history && !taken);
    ShowOrderButton(LedgerVerb.Release, order, !_history && taken);
    ShowOrderButton(LedgerVerb.Complete, order, !_history);
    ShowOrderButton(LedgerVerb.Remove, order, true);
    ShowOrderButton(LedgerVerb.CopyToDraft, order, true);
  }

  private void ShowOrderButton(
    LedgerVerb verb,
    LedgerOrder? order,
    bool visible
  ) {
    IClientPlayer player = _capi.World.Player;
    bool may =
      order == null
      || LedgerRights.May(
        verb,
        order,
        player.PlayerUID,
        _ledger.HasBuild(player)
      );
    bool copy = verb == LedgerVerb.CopyToDraft;
    GuiElementTextButton button = SingleComposer.GetButton(KeyOf(verb));
    button.Visible = visible;
    button.Enabled = order != null && may && (!copy || order.Heads.Count > 0);
    string tip =
      !visible ? ""
      : !may ? Lang.Get("game:ingameerror-" + LedgerRights.Refusal(verb))
      : copy && button.Enabled ? Lang.Get("iiex:ledger-copyhint")
      : "";
    GuiElementHoverText hover = SingleComposer.GetHoverText(
      KeyOf(verb) + "tip"
    );
    if (hover.Text != tip)
      hover.SetNewText(tip);
  }

  // While an order's bill is read again after a choice the lines of the one before stay.
  private LedgerBill? BillOf(LedgerOrder order) {
    if (_bills.Get(order.Heads, order.Choices, ShowOrders) is { } read)
      _orderBill = (order.Number, read);
    return _orderBill is { } held && held.Number == order.Number
      ? held.Bill
      : null;
  }

  /// <summary>The rows of an order, for each the key it is ticked by, empty for a row without a box, and the
  /// sources it may be switched between.</summary>
  private List<(LedgerRow, string, IReadOnlyList<BillOption>)> OrderRows(
    LedgerOrder order
  ) {
    var rows = new List<(LedgerRow, string, IReadOnlyList<BillOption>)>
    {
      (
        new(
          [],
          $"{order.Number}. {TitleOf(order)}",
          Lang.Get("iiex:ledger-by", order.Author),
          Heading: true
        ),
        "",
        []
      ),
    };
    if (order.Note.Length > 0 && order.Note != TitleOf(order))
      rows.Add((new([], order.Note), "", []));
    foreach (LedgerHead head in order.Heads) {
      ItemStack? stack = StackOf(head.Code);
      string name = NameOf(head.Code, stack);
      Add(
        stack == null
          ? new([], name)
          : new(
            [stack],
            Lang.Get(ExlibLang.ConstructionInfoStack, head.Count, name).Trim()
          ),
        LedgerBills.HeadKey(head.Code),
        []
      );
    }
    if (order.Heads.Count == 0)
      return rows;
    if (BillOf(order) is { } bill)
      for (int i = 0; i < bill.Lines.Count; i++) {
        IReadOnlyList<BillOption> options = order.Done ? [] : bill.Options[i];
        Add(BillRow(bill.Lines[i], options), bill.Keys[i], options);
      }
    else
      rows.Add((new([], Lang.Get("iiex:ledger-reading")), "", []));
    return rows;

    void Add(LedgerRow row, string key, IReadOnlyList<BillOption> options) {
      if (order.Done || key.Length == 0) {
        rows.Add((row, "", []));
        return;
      }
      string? by = order.Ticks.GetValueOrDefault(key);
      rows.Add(
        (
          row with {
            Ticked = by != null,
            Tooltip = Joined(
              row.Tooltip,
              by == null ? "" : Lang.Get("iiex:ledger-tickedby", by)
            ),
          },
          key,
          options
        )
      );
    }
  }

  #endregion

  public override void OnMouseMove(MouseEvent args) {
    _hover.Moved(args);
    base.OnMouseMove(args);
  }

  public override void OnMouseDown(MouseEvent args) {
    _hover.Pressed(args);
    base.OnMouseDown(args);
  }

  public override void OnMouseUp(MouseEvent args) {
    base.OnMouseUp(args);
    _hover.Released(args);
  }

  public override void OnRenderGUI(float deltaTime) {
    base.OnRenderGUI(deltaTime);
    _hover.Settle();
  }

  public override void OnGuiClosed() {
    _hover.Clear();
    SendText();
    _ledger.ShownTab = _tab;
    _ledger.ShownOrder = Order;
    _ledger.ShownChart = _chart;
    Leave();
    base.OnGuiClosed();
  }

  private void Leave() {
    Inventory.SlotModified -= OnSlotModified;
    _ledger.BookChanged -= OnBookChanged;
  }

  public override void Dispose() {
    _disposed = true;
    Leave();
    _bills.Dispose();
    base.Dispose();
  }
}

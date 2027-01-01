using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Machines;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Crafting.DesignTable;

/// <summary>The design table's drafting window: input and output slots, a Draw button, and three
/// panes: the trades, the diagrams of one or the matches of the search box, and the chosen diagram's
/// picture, name, text and products.</summary>
public class GuiDialogDesignTable : GuiDialogBlockEntity {
  /// <summary>Block-entity packet the Draw button sends, carrying the chosen diagram's code.</summary>
  public const int PacketIdDraft = Structures
    .Crafting
    .DesignTable
    .BlockEntityDesignTable
    .PacketIdDraft;

  // GUI units. The name and the fate stack from the panes' top; the info pane starts under the fate, no
  // higher than InfoTop, and ends at InfoBottom.
  private const double PaneY = 146;
  private const double NameHeight = 44;
  private const double FateHeight = 80;
  private const double InfoTop = 282;
  private const double InfoBottom = 449;

  private readonly ICoreClientAPI _capi;
  private readonly BlockPos _pos;
  private readonly string _title;

  private IReadOnlyList<string> _categories = [];
  private IReadOnlyList<Item> _diagrams = [];
  private int _category;
  private string _search = "";
  private DiagramSearch? _finder;
  private Item? _selected;
  private DiagramCategoryPane? _categoryPane;
  private StationListPane? _listPane;
  private DiagramInfoPane? _infoPane;
  private DiagramPicturePane? _picture;
  private readonly StackHover _hover;
  private ElementBounds? _nameBounds;
  private ElementBounds? _fateBounds;
  private ElementBounds? _infoBounds;
  private ElementBounds? _infoScrollBounds;

  public GuiDialogDesignTable(
    string title,
    InventoryBase inventory,
    BlockPos pos,
    ICoreClientAPI capi,
    string? preselected
  )
    : base(title, inventory, pos, capi) {
    _capi = capi;
    _pos = pos;
    _title = title;
    _hover = new StackHover(capi);

    if (IsDuplicate)
      return;

    IWorldAccessor world = capi.World;
    _categories = DiagramCatalogue.Entries(world);
    Item? saved =
      preselected == null
        ? null
        : world.Items.FirstOrDefault(i =>
          RecipeDiagram.IsDiagram(i) && i.Code.ToShortString() == preselected
        );
    if (saved != null)
      _category = CategoryOf(world, saved);
    _diagrams = DiagramCatalogue.InTrade(world, _categories[_category]);
    _selected = saved ?? _diagrams.FirstOrDefault();

    Compose();
  }

  private int CategoryOf(IWorldAccessor world, Item diagram) {
    string code = DiagramTypes.Trade(world, diagram);
    return Math.Max(0, _categories.ToList().IndexOf(code));
  }

  private static string DisplayName(Item diagram) =>
    new ItemStack(diagram).GetName();

  private void Compose() {
    double slot =
      GuiElementPassiveItemSlot.unscaledSlotSize
      + GuiElementItemSlotGridBase.unscaledSlotPadding;

    var labelFont = CairoFont.WhiteSmallText();
    var nameFont = CairoFont.WhiteSmallText().WithFontSize(17f);
    var fateFont = CairoFont.WhiteDetailText();

    double y = GuiStyle.TitleBarHeight + 6;
    double gridY = y + 22;
    const double paneHeight = InfoBottom - PaneY;

    ElementBounds inputLabel = ElementBounds.Fixed(0, y, 200, 18);
    ElementBounds outputLabel = ElementBounds.Fixed(270, y, 150, 18);
    ElementBounds inputGrid = ElementStdBounds.SlotGrid(
      EnumDialogArea.LeftTop,
      0,
      gridY,
      2,
      1
    );
    ElementBounds outputGrid = ElementStdBounds.SlotGrid(
      EnumDialogArea.LeftTop,
      270,
      gridY,
      1,
      1
    );
    ElementBounds drawBounds = ElementBounds.Fixed(120, 69, 130, 30);

    ElementBounds searchBounds = ElementBounds.Fixed(0, 112, 441, 30);
    ElementBounds categories = ElementBounds.Fixed(
      3,
      PaneY + 3,
      134,
      paneHeight - 6
    );
    ElementBounds categoryScroll = ElementBounds.Fixed(
      137,
      PaneY,
      16,
      paneHeight
    );
    ElementBounds list = ElementBounds.Fixed(
      161,
      PaneY + 3,
      260,
      paneHeight - 6
    );
    ElementBounds listScroll = ElementBounds.Fixed(421, PaneY, 20, paneHeight);
    ElementBounds picture = ElementBounds.Fixed(450, PaneY, 128, 128);
    ElementBounds nameBounds = _nameBounds = ElementBounds.Fixed(
      586,
      PaneY,
      140,
      NameHeight
    );
    ElementBounds fateBounds = _fateBounds = ElementBounds.Fixed(
      586,
      PaneY + NameHeight + 4,
      140,
      FateHeight
    );
    ElementBounds info = _infoBounds = ElementBounds.Fixed(
      450,
      InfoTop,
      252,
      InfoBottom - InfoTop
    );
    ElementBounds infoScroll = _infoScrollBounds = ElementBounds.Fixed(
      706,
      InfoTop,
      20,
      InfoBottom - InfoTop
    );

    ElementBounds bg = ElementBounds.Fill.WithFixedPadding(
      GuiStyle.ElementToDialogPadding
    );
    bg.BothSizing = ElementSizing.FitToChildren;
    ElementBounds dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(
      EnumDialogArea.CenterMiddle
    );

    _categoryPane = new DiagramCategoryPane(
      _capi,
      categories,
      OnCategoryChosen
    );
    _categoryPane.SetEntries(_categories);
    _listPane = new StationListPane(_capi, list, OnDiagramChosen, _hover);
    _infoPane = new DiagramInfoPane(_capi, info, _hover);
    _picture = new DiagramPicturePane(_capi, picture, _hover);

    SingleComposer = _capi
      .Gui.CreateCompo("designtable" + _pos, dialog)
      .AddShadedDialogBG(bg, true)
      .AddDialogTitleBar(_title, CloseIconPressed)
      .BeginChildElements(bg)
      .AddStaticText(Lang.Get("iiex:designtable-inputs"), labelFont, inputLabel)
      .AddStaticText(
        Lang.Get("iiex:designtable-result"),
        labelFont,
        outputLabel
      )
      .AddItemSlotGrid(Inventory, DoSendPacket, 2, [0, 1], inputGrid)
      .AddItemSlotGrid(Inventory, DoSendPacket, 1, [2], outputGrid)
      .AddButton(
        Lang.Get("iiex:designtable-draw"),
        OnDrawClicked,
        drawBounds,
        EnumButtonStyle.Normal,
        "draw"
      )
      .AddTextInput(
        searchBounds,
        OnSearchChanged,
        CairoFont.WhiteSmallishText(),
        "search"
      )
      .AddInset(StationListPane.InsetOf(categories), 3)
      .AddInteractiveElement(_categoryPane, "categories")
      .AddVerticalScrollbar(
        offset => _categoryPane.ScrollOffset = offset,
        categoryScroll,
        "categoryscroll"
      )
      .AddInset(StationListPane.InsetOf(list), 3)
      .AddInteractiveElement(_listPane, "list")
      .AddVerticalScrollbar(
        offset => _listPane.ScrollOffset = offset,
        listScroll,
        "listscroll"
      )
      .AddInteractiveElement(_picture, "picture")
      .AddDynamicText("", nameFont, nameBounds, "diagname")
      .AddDynamicText("", fateFont, fateBounds, "diagfate")
      .AddInteractiveElement(_infoPane, "info")
      .AddVerticalScrollbar(
        offset => _infoPane.ScrollOffset = offset,
        infoScroll,
        "infoscroll"
      )
      .EndChildElements()
      .Compose();

    SingleComposer
      .GetTextInput("search")
      .SetPlaceHolderText(Lang.Get("iiex:designtable-search"));
    _categoryPane.Selected = _category;
    SingleComposer
      .GetScrollbar("categoryscroll")
      .SetHeights((float)categories.InnerHeight, _categoryPane.TotalHeight);
    FillList();
    UpdateInfo();
  }

  private void FillList() {
    StationListPane pane = _listPane!;
    pane.SetEntries(
      [.. _diagrams.Select(d => new StationListEntry([new ItemStack(d)]))],
      ""
    );
    pane.Selected =
      _selected == null ? -1 : _diagrams.ToList().IndexOf(_selected);
    GuiElementScrollbar scroll = SingleComposer.GetScrollbar("listscroll");
    scroll.SetHeights((float)pane.Bounds.InnerHeight, pane.TotalHeight);
    scroll.CurrentYPosition = 0;
  }

  private void OnCategoryChosen(int index) {
    _category = index;
    if (_search.Length > 0)
      SingleComposer.GetTextInput("search").SetValue("");
    _search = "";
    ListDiagrams();
  }

  private void OnSearchChanged(string text) {
    _search = text;
    ListDiagrams();
  }

  private void ListDiagrams() {
    bool searching = _search.Trim().Length > 0;
    _diagrams = searching
      ? (_finder ??= new DiagramSearch(_capi.World)).Find(_search)
      : DiagramCatalogue.InTrade(_capi.World, _categories[_category]);
    _categoryPane!.Selected = searching ? -1 : _category;
    if (_selected == null || !_diagrams.Contains(_selected)) {
      _selected = _diagrams.FirstOrDefault();
      UpdateInfo();
    }
    FillList();
  }

  private void OnDiagramChosen(int index) {
    if (index < 0 || index >= _diagrams.Count)
      return;
    _selected = _diagrams[index];
    _listPane!.Selected = index;
    UpdateInfo();
  }

  private void UpdateInfo() {
    Item? diagram = _selected;
    _picture!.Stack = diagram == null ? null : new ItemStack(diagram);
    SingleComposer
      .GetDynamicText("diagname")
      .SetNewText(diagram == null ? "" : DisplayName(diagram));
    if (diagram == null) {
      SingleComposer.GetDynamicText("diagfate").SetNewText("");
      StackText();
      _infoPane!.SetContent("", "", []);
      return;
    }

    IWorldAccessor world = _capi.World;
    string desc =
      Lang.GetIfExists(
        diagram.Code.Domain + ":diagramdesc-" + diagram.Variant["type"]
      ) ?? Lang.Get("iiex:designtable-desc-generic");
    IReadOnlyList<DiagramMakesGroup> groups =
    [
      .. DiagramCatalogue
        .Uses(world, diagram)
        .Select(u => new DiagramMakesGroup(
          u.Station == null
            ? Lang.Get("iiex:designtable-made-handgrid")
            : new ItemStack(u.Station).GetName(),
          u.Products
        )),
    ];
    ItemStack[] refitted =
    [
      .. ExRefit
        .MachinesFor(_capi, diagram.Code.ToString())
        .Select(b => new ItemStack(b)),
    ];
    ItemStack[] laid =
    [
      .. DiagramCatalogue.Lays(world, diagram).Select(b => new ItemStack(b)),
    ];
    DiagramMakesGroup[] cut =
    [
      .. DiagramCatalogue
        .Cuts(world, diagram)
        .Select(u => new DiagramMakesGroup(
          new ItemStack(u.Station!).GetName(),
          u.Products
        )),
    ];
    string label =
      groups.Count > 0 ? Lang.Get("iiex:designtable-makes")
      : refitted.Length > 0 || laid.Length > 0 || cut.Length > 0 ? ""
      : Lang.Get("iiex:designtable-makes-none");
    string fate =
      groups.Count == 0 && refitted.Length > 0
        ? Lang.Get("iiex:designtable-kept-refit")
      : groups.Count == 0 && laid.Length > 0
        ? Lang.Get("iiex:designtable-kept-lay")
      : groups.Count == 0 && cut.Length > 0
        ? Lang.Get("iiex:designtable-kept-cut")
      : DiagramCatalogue.KeptOrSpent(world, diagram) switch {
        DiagramFate.Spent => Lang.Get("iiex:designtable-spent"),
        DiagramFate.Both => Lang.Get("iiex:designtable-kept")
          + "\n"
          + Lang.Get("iiex:designtable-spent"),
        _ => Lang.Get("iiex:designtable-kept"),
      };
    SingleComposer.GetDynamicText("diagfate").SetNewText(fate);
    StackText();
    groups = [.. groups, .. cut];
    if (laid.Length > 0)
      groups =
      [
        .. groups,
        new DiagramMakesGroup(
          Lang.Get("iiex:designtable-lays"),
          [.. laid.Select(s => new[] { s })]
        ),
      ];
    if (refitted.Length > 0)
      groups =
      [
        .. groups,
        new DiagramMakesGroup(
          Lang.Get("iiex:designtable-refits"),
          [.. refitted.Select(s => new[] { s })]
        ),
      ];
    _infoPane!.SetContent(desc, label, groups);
    GuiElementScrollbar scroll = SingleComposer.GetScrollbar("infoscroll");
    scroll.SetHeights(
      (float)_infoPane.Bounds.InnerHeight,
      _infoPane.TotalHeight
    );
    scroll.CurrentYPosition = 0;
  }

  /// <summary>Sizes the name to the lines it wraps to and moves the fate and the info pane down under
  /// it.</summary>
  private void StackText() {
    double Wrapped(string key) {
      GuiElementDynamicText text = SingleComposer.GetDynamicText(key);
      return Math.Ceiling(
        text.textUtil.GetMultilineTextHeight(
          text.Font,
          text.Text,
          text.Bounds.InnerWidth
        ) / RuntimeEnv.GUIScale
      );
    }

    bool moved = false;
    void Put(ElementBounds bounds, double y, double height) {
      if (bounds.fixedY == y && bounds.fixedHeight == height)
        return;
      bounds.fixedY = y;
      bounds.fixedHeight = height;
      bounds.CalcWorldBounds();
      moved = true;
    }

    double name = Math.Max(NameHeight, Wrapped("diagname"));
    double fateY = PaneY + name + 4;
    double infoY = Math.Max(InfoTop, fateY + Wrapped("diagfate") + 8);
    Put(_nameBounds!, PaneY, name);
    Put(_fateBounds!, fateY, Math.Min(FateHeight, infoY - 8 - fateY));
    Put(_infoBounds!, infoY, InfoBottom - infoY);
    Put(_infoScrollBounds!, infoY, InfoBottom - infoY);
    if (moved)
      SingleComposer.ReCompose();
  }

  private bool OnDrawClicked() {
    if (_selected != null)
      _capi.Network.SendBlockEntityPacket(
        _pos,
        PacketIdDraft,
        SerializerUtil.Serialize(_selected.Code.ToShortString())
      );
    return true;
  }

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
    base.OnGuiClosed();
  }
}

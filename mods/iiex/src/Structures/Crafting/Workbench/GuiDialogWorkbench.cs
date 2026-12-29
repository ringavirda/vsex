using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.Workbench;

/// <summary>The workbench window: the diagram slot with the list of what its diagram makes, the 5x5 grid
/// with the chosen recipe's shadows over it, a preview of what it currently makes, the Craft button, the
/// chosen recipe's steps and the output inventory.</summary>
public class GuiDialogWorkbench : GuiDialogBlockEntity {
  /// <summary>Seconds between repeats while the Craft button is held.</summary>
  private const float RepeatSeconds = 0.35f;

  /// <summary>Opacity of a shadow, from 0 to 255.</summary>
  private const int ShadowAlpha = 140;

  private const int StepRowHeight = 56;
  private const int StepGap = 4;

  /// <summary>Space between the Work label and the first row, which the row's tool icon reaches into.</summary>
  private const int IconRoom = 10;

  /// <summary>Least heights of the side column's texts; each grows to what its text wraps to.</summary>
  private const int WorkedHeight = 52;
  private const int WorkLabelHeight = 22;
  private const double StepDim = 0.45;
  private const int StepTextX = 58;
  private const int SideWidth = 230;
  private const int ListWidth = 430;

  private readonly ICoreClientAPI _capi;
  private readonly BlockPos _pos;
  private readonly string _title;

  // Holds the preview stack only, never part of the bench's own inventory.
  private readonly DummyInventory _previewInventory;
  private readonly DummySlot _drawSlot = new();
  private readonly StackHover _hover;
  private readonly TextDrawUtil _measure = new();
  private readonly Dictionary<string, LoadedTexture> _texts = [];

  // Rows the work list holds: the steps of the longest bench sequence.
  private readonly int _rows = CraftSequenceRegistry
    .Shared.Sequences(BlockEntityWorkbench.Machine)
    .Select(s => s.Steps.Length)
    .DefaultIfEmpty(0)
    .Max();
  private readonly CairoFont[] _stepFonts;
  private readonly CairoFont _descFont = CairoFont.WhiteDetailText();
  private readonly CairoFont _redFont = CairoFont
    .WhiteSmallText()
    .WithColor([1, 0.25, 0.2, 1]);

  private ElementBounds _craftBounds = ElementBounds.Fixed(0, 0, 0, 0);
  private ElementBounds _workedBounds = ElementBounds.Fixed(0, 0, 0, 0);
  private ElementBounds _workLabelBounds = ElementBounds.Fixed(0, 0, 0, 0);
  private ElementBounds _descBounds = ElementBounds.Fixed(0, 0, 0, 0);
  private ElementBounds _tipBounds = ElementBounds.Fixed(0, 0, 0, 0);
  private readonly CairoFont _labelFont = CairoFont.WhiteSmallText();
  private double _rowY;
  private ElementBounds _previewBounds = ElementBounds.Fixed(0, 0, 0, 0);
  private readonly ElementBounds[] _stepBounds;
  private int _shownStep = -2;
  private StationListPane? _pane;

  private const string Unshown = "\0";

  private string? _shownDiagram = Unshown;
  private string _description = "";
  private string _needs = "";
  private string? _needsDiagram = Unshown;
  private int _needsChosen = -2;
  private IReadOnlyList<IReadOnlyList<GridRecipe>> _groups = [];
  private int _chosen = -1;
  private string? _sentLayout;
  private IReadOnlyList<IReadOnlyList<WorkbenchCell>> _cellSets = [];
  private readonly Dictionary<int, IReadOnlyList<ItemStack>> _variants = [];
  private IReadOnlyList<WorkbenchStepLine> _steps = [];
  private bool _worked;
  private string? _mixed;

  private bool _holdingCraft;
  private float _sinceCraft;

  public GuiDialogWorkbench(
    string title,
    InventoryBase inventory,
    BlockPos pos,
    ICoreClientAPI capi
  )
    : base(title, inventory, pos, capi) {
    _capi = capi;
    _pos = pos;
    _title = title;
    _previewInventory = new DummyInventory(capi);
    _hover = new StackHover(capi);
    _stepFonts =
    [
      .. Enumerable.Range(0, _rows).Select(_ => CairoFont.WhiteDetailText()),
    ];
    _stepBounds = new ElementBounds[_rows];

    if (IsDuplicate)
      return;

    Inventory.SlotModified += OnSlotModified;
    _description = DescriptionOf(Bench?.DiagramCode);
    Compose();
  }

  /// <summary>How many times the window has composed its elements.</summary>
  internal int ComposeCount { get; private set; }

  private BlockEntityWorkbench? Bench =>
    _capi.World.BlockAccessor.GetBlockEntity<BlockEntityWorkbench>(_pos);

  #region Composition

  private void Compose() {
    ComposeCount++;
    double slot =
      GuiElementPassiveItemSlot.unscaledSlotSize
      + GuiElementItemSlotGridBase.unscaledSlotPadding;
    double gridWidth = slot * BlockEntityWorkbench.GridWidth;

    CairoFont labelFont = _labelFont;
    var nameFont = CairoFont.WhiteSmallText().WithFontSize(17f);
    CairoFont descFont = _descFont;

    double labelY = GuiStyle.TitleBarHeight + 6;
    double rowY = labelY + 22;
    _rowY = rowY;
    double gridX = ListWidth + 20 + 16;
    double sideX = gridX + gridWidth + 24;
    double total = sideX + SideWidth;

    ElementBounds diagramLabel = ElementBounds.Fixed(0, labelY, 200, 18);
    ElementBounds diagramSlot = ElementStdBounds.SlotGrid(
      EnumDialogArea.LeftTop,
      0,
      rowY,
      1,
      1
    );
    ElementBounds diagramName = ElementBounds.Fixed(
      58,
      rowY,
      ListWidth - 38,
      slot
    );
    ElementBounds makesLabel = ElementBounds.Fixed(0, rowY + slot + 8, 200, 18);
    double listY = rowY + slot + 30;
    ElementBounds list = ElementBounds.Fixed(3, listY + 3, ListWidth - 3, 187);
    ElementBounds scroll = ElementBounds.Fixed(ListWidth, listY, 20, 193);

    ElementBounds gridLabel = ElementBounds.Fixed(gridX, labelY, gridWidth, 18);
    ElementBounds grid = ElementStdBounds.SlotGrid(
      EnumDialogArea.LeftTop,
      gridX,
      rowY,
      BlockEntityWorkbench.GridWidth,
      BlockEntityWorkbench.GridHeight
    );

    ElementBounds previewLabel = ElementBounds.Fixed(
      sideX,
      labelY,
      SideWidth,
      18
    );
    ElementBounds preview = ElementBounds.Fixed(sideX, rowY, slot, slot);
    _previewBounds = preview;
    _craftBounds = ElementBounds.Fixed(sideX, rowY + 67, 130, 30);
    ElementBounds worked = ElementBounds.Fixed(
      sideX,
      rowY + 104,
      SideWidth,
      WorkedHeight
    );
    _workedBounds = worked;
    ElementBounds workLabel = ElementBounds.Fixed(
      sideX,
      rowY + 160,
      SideWidth,
      WorkLabelHeight
    );
    _workLabelBounds = workLabel;
    for (int i = 0; i < _rows; i++)
      _stepBounds[i] = ElementBounds.Fixed(
        sideX + StepTextX,
        rowY + 182 + IconRoom + (i * StepRowHeight),
        SideWidth - StepTextX,
        StepRowHeight - StepGap
      );

    double outY = rowY + (slot * BlockEntityWorkbench.GridHeight) + 14;
    ElementBounds outLabel = ElementBounds.Fixed(gridX, outY, gridWidth, 18);
    ElementBounds outGrid = ElementStdBounds.SlotGrid(
      EnumDialogArea.LeftTop,
      gridX,
      outY + 22,
      BlockEntityWorkbench.OutputSlots,
      1
    );
    ElementBounds desc = ElementBounds.Fixed(0, rowY + 360, total, 40);
    _descBounds = desc;
    _tipBounds = ElementBounds.Fixed(0, rowY + 360, total, 40);

    ElementBounds bg = ElementBounds.Fill.WithFixedPadding(
      GuiStyle.ElementToDialogPadding
    );
    bg.BothSizing = ElementSizing.FitToChildren;
    ElementBounds dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(
      EnumDialogArea.CenterMiddle
    );

    int[] gridSlotIds = Enumerable
      .Range(0, BlockEntityWorkbench.GridSlots)
      .ToArray();
    int[] outputSlotIds = Enumerable
      .Range(BlockEntityWorkbench.GridSlots, BlockEntityWorkbench.OutputSlots)
      .ToArray();

    _pane = new StationListPane(_capi, list, OnListSelected, _hover);
    _pane.SetEntries([], Lang.Get("iiex:workbench-nodiagram"));

    GuiComposer composer = _capi
      .Gui.CreateCompo("workbench" + _pos, dialog)
      .AddShadedDialogBG(bg, true)
      .AddDialogTitleBar(_title, CloseIconPressed)
      .BeginChildElements(bg)
      .AddStaticText(
        Lang.Get("iiex:workbench-diagram"),
        labelFont,
        diagramLabel
      )
      .AddItemSlotGrid(
        Inventory,
        DoSendPacket,
        1,
        [BlockEntityWorkbench.DiagramSlot],
        diagramSlot,
        "diagram"
      )
      .AddDynamicText("", nameFont, diagramName, "diagramname")
      .AddStaticText(Lang.Get("iiex:workbench-makes"), labelFont, makesLabel)
      .AddInset(StationListPane.InsetOf(list), 3)
      .AddInteractiveElement(_pane, "list")
      .AddVerticalScrollbar(OnListScrolled, scroll, "listscroll")
      .AddStaticText(Lang.Get("iiex:workbench-grid"), labelFont, gridLabel)
      .AddStaticText(Lang.Get("iiex:workbench-result"), labelFont, previewLabel)
      .AddItemSlotGrid(
        Inventory,
        DoSendPacket,
        BlockEntityWorkbench.GridWidth,
        gridSlotIds,
        grid,
        "grid"
      )
      .AddPassiveItemSlot(
        preview,
        _previewInventory,
        _previewInventory[0],
        key: "preview"
      )
      .AddButton(
        Lang.Get("iiex:workbench-craft"),
        OnCraftClicked,
        _craftBounds,
        EnumButtonStyle.Normal,
        "craft"
      )
      .AddStaticText(Lang.Get("iiex:workbench-output"), labelFont, outLabel)
      .AddItemSlotGrid(
        Inventory,
        DoSendPacket,
        BlockEntityWorkbench.OutputSlots,
        outputSlotIds,
        outGrid,
        "output"
      )
      .AddDynamicText("", descFont, worked, "worked")
      .AddDynamicText("", labelFont, workLabel, "worklabel")
      .AddDynamicText(_description, descFont, desc, "description")
      .AddAutoSizeHoverText("", descFont, 400, _tipBounds, "needstip");
    for (int i = 0; i < _rows; i++)
      composer.AddDynamicText("", _stepFonts[i], _stepBounds[i], "step" + i);
    SingleComposer = composer.EndChildElements().Compose();

    Refresh();
  }

  #endregion

  #region State

  private void OnSlotModified(int slotId) {
    if (
      slotId < BlockEntityWorkbench.GridSlots
      || slotId == BlockEntityWorkbench.DiagramSlot
    )
      Refresh();
  }

  private void OnListSelected(int index) {
    if (index < 0 || index >= _groups.Count)
      return;
    _chosen = index;
    Refresh();
  }

  private void OnListScrolled(float offset) {
    if (_pane != null)
      _pane.ScrollOffset = offset;
  }

  /// <summary>The list rows for a diagram: one per layout keyed to it, in the load order of its first
  /// recipe, showing the products of every variant the layout expands to.</summary>
  /// <param name="world">The world whose recipes are read.</param>
  /// <param name="diagram">The diagram's full code; null for an empty slot.</param>
  internal static IReadOnlyList<StationListEntry> ListEntries(
    IWorldAccessor world,
    string? diagram
  ) =>
    [
      .. WorkbenchPatterns
        .Groups(world, diagram)
        .Select(g => new StationListEntry([
          .. g.SelectMany(r => WorkbenchPatterns.Products(r, world)),
        ])),
    ];

  /// <summary>Whether the Craft button may craft a matched recipe: a recipe with a bench sequence is worked
  /// on the bench and never made from the button.</summary>
  internal static bool ButtonCrafts(IWorldAccessor world, GridRecipe? recipe) =>
    recipe != null && WorkbenchPatterns.Steps(recipe, world).Count == 0;

  /// <summary>Reads the bench again: the list when the diagram changed, then the preview, the shadows and
  /// the steps.</summary>
  private void Refresh() {
    BlockEntityWorkbench? bench = Bench;
    IPlayer? player = _capi.World.Player;
    if (bench == null || player == null || _pane == null)
      return;

    string? diagram = bench.DiagramCode;
    if (diagram != _shownDiagram) {
      string description = DescriptionOf(diagram);
      _description = description;
      _shownDiagram = diagram;
      _groups = WorkbenchPatterns.Groups(_capi.World, diagram);
      _chosen = Enumerable
        .Range(0, _groups.Count)
        .Where(i => _groups[i][0].Name?.ToString() == bench.Layout)
        .DefaultIfEmpty(-1)
        .First();
      _pane.SetEntries(
        ListEntries(_capi.World, diagram),
        Lang.Get("iiex:workbench-nodiagram")
      );
      UpdateDiagramInfo();
      SingleComposer
        .GetScrollbar("listscroll")
        .SetHeights((float)_pane.Bounds.InnerHeight, _pane.TotalHeight);
    }

    GridRecipe? laid = WorkbenchPatterns.Shown(
      _capi.World,
      bench.LaidRecipe(player),
      _chosen < 0 ? null : _groups[_chosen],
      bench.GridSlotArray
    );
    _previewInventory[0].Itemstack = laid?.Output?.ResolvedItemStack?.Clone();
    _previewInventory[0].MarkDirty();

    if (laid != null)
      for (int i = 0; i < _groups.Count; i++)
        if (_groups[i].Contains(laid))
          _chosen = i;
    _pane.Selected = _chosen;
    SendLayout(bench);
    UpdateNeeds();

    ItemSlot[] grid = bench.GridSlotArray;
    _cellSets = _chosen < 0 ? [] : BestCells(_groups[_chosen], grid);
    _variants.Clear();
    foreach (WorkbenchCell cell in _cellSets.SelectMany(c => c))
      if (cell.Mark == WorkbenchMark.Shadow && cell.Shows == null)
        _variants[cell.Slot] = WorkbenchPatterns.Variants(
          cell.Wants!,
          _capi.World
        );

    GridRecipe? shown = laid ?? (_chosen < 0 ? null : _groups[_chosen][0]);
    _steps = shown == null ? [] : WorkbenchPatterns.Steps(shown, _capi.World);
    _worked = laid != null && !ButtonCrafts(_capi.World, laid);
    _mixed =
      bench.TopLaid ? "iiex:workbench-topheld"
      : bench.ViceLoaded ? "iiex:workbench-viceheld"
      : laid == null ? bench.MixedBillKey()
      : null;
    SingleComposer.GetButton("craft").Enabled = !_worked;
    UpdateWork();
  }

  private void SendLayout(BlockEntityWorkbench bench) {
    string want = _chosen < 0 ? "" : _groups[_chosen][0].Name?.ToString() ?? "";
    if (want != (_sentLayout ?? bench.Layout))
      _capi.Network.SendBlockEntityPacket(
        _pos,
        BlockEntityWorkbench.PacketIdLayout,
        System.Text.Encoding.UTF8.GetBytes(want)
      );
    _sentLayout = want;
  }

  private int CurrentStep =>
    Math.Min(Bench?.SequenceStep ?? 0, Math.Max(_steps.Count - 1, 0));

  /// <summary>Writes the worked-on-the-bench line and the work list: every step, the current one
  /// bright.</summary>
  private void UpdateWork() {
    _shownStep = CurrentStep;
    string worked =
      _worked ? Lang.Get("iiex:workbench-worked")
      : _mixed != null ? Lang.Get(_mixed)
      : _chosen < 0 && _groups.Count > 0 ? Lang.Get("iiex:workbench-choose")
      : "";
    string label = _steps.Count == 0 ? "" : Lang.Get("iiex:workbench-work");
    string[] steps = new string[_rows];
    for (int i = 0; i < _rows; i++) {
      string text = "";
      if (i < _steps.Count) {
        WorkbenchStepLine line = _steps[i];
        text = string.Join(
          "\n",
          new[]
          {
            line.Help == null ? null : Lang.Get(line.Help),
            Lang.Get("iiex:workbench-step-hits", line.Hits),
          }.Where(t => t != null)
        );
        _stepFonts[i].Color[3] = i == _shownStep ? 1 : StepDim;
      }
      steps[i] = text;
    }

    bool moved = StackSide(worked, label, steps);
    SingleComposer.GetDynamicText("worked").SetNewText(worked);
    SingleComposer.GetDynamicText("worklabel").SetNewText(label);
    for (int i = 0; i < _rows; i++)
      SingleComposer
        .GetDynamicText("step" + i)
        .SetNewText(steps[i], false, true);
    // The dialog's height follows the bottom line.
    if (moved)
      SingleComposer.ReCompose();
  }

  /// <summary>Stacks the side column by the height each text wraps to in the font the client draws, and
  /// keeps the bottom line under it.</summary>
  /// <returns>Whether any element moved or changed height.</returns>
  private bool StackSide(string worked, string label, string[] steps) {
    bool moved = false;
    double y = _rowY + 104;

    void Put(ElementBounds bounds, double at, double height) {
      if (bounds.fixedY == at && bounds.fixedHeight == height)
        return;
      bounds.fixedY = at;
      bounds.fixedHeight = height;
      bounds.CalcWorldBounds();
      moved = true;
    }

    void Stack(
      ElementBounds bounds,
      string text,
      CairoFont font,
      double least,
      double gap
    ) {
      double wrapped = Math.Ceiling(
        _measure.GetMultilineTextHeight(
          font,
          text,
          GuiElement.scaled(bounds.fixedWidth)
        ) / RuntimeEnv.GUIScale
      );
      double height = Math.Max(least, wrapped);
      Put(bounds, y, height);
      y += height + gap;
    }

    Stack(_workedBounds, worked, _descFont, WorkedHeight, StepGap);
    Stack(_workLabelBounds, label, _labelFont, WorkLabelHeight, IconRoom);
    for (int i = 0; i < _rows; i++)
      if (steps[i].Length > 0)
        Stack(
          _stepBounds[i],
          steps[i],
          _stepFonts[i],
          StepRowHeight - StepGap,
          StepGap
        );
      else {
        // An unused row keeps one unit, so it neither overlaps the next nor lengthens the window.
        Put(_stepBounds[i], y, 1);
        y += 1;
      }

    double bottom = Math.Max(_rowY + 360, y);
    Put(_descBounds, bottom, _descBounds.fixedHeight);
    Put(_tipBounds, bottom, _tipBounds.fixedHeight);
    return moved;
  }

  /// <summary>The marks of the variants of a recipe the grid is closest to; every variant ties on an empty
  /// grid, and the window shows them in turn.</summary>
  private IReadOnlyList<IReadOnlyList<WorkbenchCell>> BestCells(
    IReadOnlyList<GridRecipe> group,
    ItemSlot[] grid
  ) {
    IReadOnlyList<WorkbenchCell>[] sets =
    [
      .. group.Select(r => WorkbenchPatterns.Cells(r, grid, _capi.World)),
    ];
    int fewest = sets.Min(c => c.Count(m => m.Mark != WorkbenchMark.Shadow));
    return
    [
      .. sets.Where(c =>
        c.Count(m => m.Mark != WorkbenchMark.Shadow) == fewest
      ),
    ];
  }

  private void UpdateDiagramInfo() {
    ItemStack? stack = Inventory[BlockEntityWorkbench.DiagramSlot].Itemstack;
    SingleComposer
      .GetDynamicText("diagramname")
      .SetNewText(stack?.GetName() ?? "");

    SingleComposer.GetDynamicText("description").SetNewText(_description);
  }

  /// <summary>Puts the chosen row's needs in the bottom line, cut to two lines, and whole in its hover tip;
  /// the diagram's description when no row is chosen. The text is read again only when the diagram or the
  /// chosen row changes.</summary>
  private void UpdateNeeds() {
    if (_shownDiagram != _needsDiagram || _chosen != _needsChosen) {
      _needsDiagram = _shownDiagram;
      _needsChosen = _chosen;
      _needs = _chosen < 0 ? "" : NeedsOf(_groups[_chosen]);
    }

    GuiElementDynamicText line = SingleComposer.GetDynamicText("description");
    string shown =
      _needs.Length == 0
        ? _description
        : TwoLines(_descFont, _needs, line.Bounds.InnerWidth);
    if (line.Text != shown)
      line.SetNewText(shown);
    GuiElementHoverText tip = SingleComposer.GetHoverText("needstip");
    if (tip.Text != _needs)
      tip.SetNewText(_needs);
  }

  /// <summary>The "Needs: ..." text of a row: one line per ingredient cell of its first recipe, the codes
  /// of the cell over the group's recipes of the same shape named as a kind where there are several, counts
  /// summed by code. Empty when the recipe takes nothing that is spent or kept.</summary>
  private string NeedsOf(IReadOnlyList<GridRecipe> group) {
    GridRecipe first = group[0];
    CraftingRecipeIngredient?[] cells = first.ResolvedIngredients ?? [];
    GridRecipe[] peers =
    [
      .. group.Where(r =>
        r.Width == first.Width && r.ResolvedIngredients?.Length == cells.Length
      ),
    ];
    var sums = new Dictionary<(string Code, BillLineKind Kind), double>();
    for (int i = 0; i < cells.Length; i++) {
      CraftingRecipeIngredient? cell = cells[i];
      if (cell == null)
        continue;
      string[] codes =
      [
        .. peers
          .SelectMany(r =>
            r.ResolvedIngredients![i] is { } c
              ? WorkbenchPatterns.Variants(c, _capi.World)
              : []
          )
          .Select(s => s.Collectible.Code.ToString())
          .Distinct(),
      ];
      bool kept = RecipeDiagram.IsKept(cell);
      if (
        codes.Length == 0
        || (
          kept
          && (
            cell.IsTool
            || WorkbenchPatterns
              .Variants(cell, _capi.World)
              .All(s => s.Collectible.Tool != null)
          )
        )
      )
        continue;
      string code =
        codes.Length == 1 ? codes[0] : $"@({string.Join('|', codes)})";
      BillLineKind kind =
        kept ? BillLineKind.Kept
        : codes.Length == 1 ? BillLineKind.Store
        : BillLineKind.Any;
      sums[(code, kind)] = sums.GetValueOrDefault((code, kind)) + cell.Quantity;
    }

    string[] texts =
    [
      .. BillText
        .Lines(
          _capi.World,
          [
            .. sums.Select(p => new BillLine(
              BillDepartment.Bench,
              p.Key.Kind,
              p.Key.Code,
              p.Value,
              ""
            )),
          ]
        )
        .Where(l => l.Line != null)
        .Select(l => l.Text),
    ];
    return texts.Length == 0
      ? ""
      : Lang.Get("iiex:workbench-needs", string.Join(", ", texts));
  }

  /// <summary>The first two lines of <paramref name="text"/> at <paramref name="width"/>, the second cut
  /// at a space and ended with "..." when more follows.</summary>
  /// <param name="font">The font the text is drawn in.</param>
  /// <param name="text">The text to fit.</param>
  /// <param name="width">The box width in pixels.</param>
  /// <returns>The text itself when it takes two lines or fewer; else the two lines joined with a line
  /// break.</returns>
  internal static string TwoLines(CairoFont font, string text, double width) {
    var draw = new TextDrawUtil();
    TextLine[] lines = draw.Lineize(font, text, width);
    if (lines.Length <= 2)
      return text;
    string second = lines[1].Text.Trim();
    while (
      font.GetTextExtents(second + "...").Width > width
      && second.LastIndexOf(' ') is var space
      && space > 0
    )
      second = second[..space];
    return lines[0].Text.Trim() + "\n" + second + "...";
  }

  private string DescriptionOf(string? diagram) {
    ItemStack? stack = Inventory[BlockEntityWorkbench.DiagramSlot].Itemstack;
    if (diagram == null || stack == null)
      return "";
    return Lang.GetIfExists(
        stack.Collectible.Code.Domain
          + ":diagramdesc-"
          + stack.Collectible.Variant["type"]
      ) ?? "";
  }

  #endregion

  #region Craft

  /// <summary>The button's own handler, which does not craft; crafting runs off the held-down clock
  /// instead.</summary>
  private static bool OnCraftClicked() => true;

  private void SendCraft() =>
    _capi.Network.SendBlockEntityPacket(
      _pos,
      BlockEntityWorkbench.PacketIdCraft
    );

  public override void OnMouseMove(MouseEvent args) {
    _hover.Moved(args);
    base.OnMouseMove(args);
  }

  public override void OnMouseDown(MouseEvent args) {
    _hover.Pressed(args);
    base.OnMouseDown(args);
    if (
      args.Button == EnumMouseButton.Left
      && !_worked
      && _craftBounds.PointInside(args.X, args.Y)
    ) {
      _holdingCraft = true;
      // Due immediately: crafts on the next frame, not after the first interval.
      _sinceCraft = RepeatSeconds;
    }
  }

  public override void OnMouseUp(MouseEvent args) {
    base.OnMouseUp(args);
    _hover.Released(args);
    _holdingCraft = false;
  }

  #endregion

  #region Overlay

  public override void OnRenderGUI(float deltaTime) {
    if (_steps.Count > 0 && CurrentStep != _shownStep)
      UpdateWork();
    base.OnRenderGUI(deltaTime);
    DrawShadows(deltaTime);
    DrawWork(deltaTime);
    _hover.Offer(
      _previewInventory[0].Itemstack,
      _previewBounds.renderX,
      _previewBounds.renderY,
      _previewBounds.OuterWidth,
      _previewBounds.OuterHeight,
      true
    );
    _hover.Settle();

    if (!_holdingCraft)
      return;

    _sinceCraft += deltaTime;
    if (_sinceCraft < RepeatSeconds)
      return;

    _sinceCraft = 0f;
    SendCraft();
  }

  private void DrawShadows(float deltaTime) {
    if (_cellSets.Count == 0)
      return;
    ElementBounds[] slots = SingleComposer.GetSlotGrid("grid").SlotBounds;
    long turn = _capi.ElapsedMilliseconds / StationListPane.CycleMilliseconds;
    int tint = ColorUtil.ToRgba(ShadowAlpha, 255, 255, 255);
    int red = ColorUtil.ToRgba(255, 230, 50, 40);

    foreach (WorkbenchCell cell in _cellSets[(int)(turn % _cellSets.Count)]) {
      ElementBounds b = slots[cell.Slot];
      switch (cell.Mark) {
        case WorkbenchMark.Shadow:
          ItemStack? stack =
            cell.Shows
            ?? (
              _variants.TryGetValue(cell.Slot, out var all) && all.Count > 0
                ? all[(int)(turn % all.Count)]
                : null
            );
          if (stack == null)
            break;
          _drawSlot.Itemstack = stack;
          _capi.Render.RenderItemstackToGui(
            _drawSlot,
            b.renderX + (b.OuterWidth / 2),
            b.renderY + (b.OuterHeight / 2),
            200,
            (float)
              GuiElement.scaled(GuiElementPassiveItemSlot.unscaledItemSize),
            tint,
            deltaTime
          );
          _hover.Offer(
            stack,
            b.renderX,
            b.renderY,
            b.OuterWidth,
            b.OuterHeight,
            true,
            Inventory[cell.Slot]
          );
          break;
        case WorkbenchMark.Wrong:
          Frame(b, red);
          break;
        case WorkbenchMark.Short:
          Text(
            cell.Wants!.Quantity.ToString(),
            _redFont,
            "red",
            b.renderX + b.OuterWidth - GuiElement.scaled(16),
            b.renderY + b.OuterHeight - GuiElement.scaled(18),
            1f
          );
          break;
      }
    }
  }

  private void Frame(ElementBounds b, int color) {
    float x = (float)b.renderX;
    float y = (float)b.renderY;
    float w = (float)b.OuterWidth;
    float h = (float)b.OuterHeight;
    float t = (float)GuiElement.scaled(2);
    _capi.Render.RenderRectangle(x, y, 210, w, t, color);
    _capi.Render.RenderRectangle(x, y + h - t, 210, w, t, color);
    _capi.Render.RenderRectangle(x, y, 210, t, h, color);
    _capi.Render.RenderRectangle(x + w - t, y, 210, t, h, color);
  }

  private void DrawWork(float deltaTime) {
    long turn = _capi.ElapsedMilliseconds / StationListPane.CycleMilliseconds;
    for (int i = 0; i < _rows && i < _steps.Count; i++) {
      WorkbenchStepLine line = _steps[i];
      float alpha = i == _shownStep ? 1f : (float)StepDim;
      int tint = ColorUtil.ToRgba((int)(alpha * 255), 255, 255, 255);
      ElementBounds b = _stepBounds[i];
      double x = b.renderX - GuiElement.scaled(StepTextX);
      DrawStack(
        WorkbenchStepLine.Shown(line.Tools, turn),
        x,
        b.renderY,
        tint,
        deltaTime
      );
      DrawStack(
        WorkbenchStepLine.Shown(line.Offhands, turn),
        x + GuiElement.scaled(28),
        b.renderY,
        tint,
        deltaTime
      );
    }
  }

  private void DrawStack(
    ItemStack? stack,
    double x,
    double y,
    int tint,
    float deltaTime
  ) {
    if (stack == null)
      return;
    double size = GuiElement.scaled(24);
    _drawSlot.Itemstack = stack;
    _capi.Render.RenderItemstackToGui(
      _drawSlot,
      x + (size / 2),
      y + (size / 2),
      200,
      (float)size,
      tint,
      deltaTime,
      true,
      false,
      false
    );
    _hover.Offer(stack, x, y, size, size, true);
  }

  private void Text(
    string text,
    CairoFont font,
    string fontKey,
    double x,
    double y,
    float alpha
  ) {
    if (text.Length == 0)
      return;
    string key = $"{fontKey}|{text}";
    if (!_texts.TryGetValue(key, out LoadedTexture? texture)) {
      texture = _capi.Gui.TextTexture.GenTextTexture(text, font);
      _texts[key] = texture;
    }
    _capi.Render.Render2DTexturePremultipliedAlpha(
      texture.TextureId,
      x,
      y,
      texture.Width,
      texture.Height,
      210,
      new Vec4f(1, 1, 1, alpha)
    );
  }

  #endregion

  public override void OnGuiClosed() {
    _holdingCraft = false;
    _hover.Clear();
    base.OnGuiClosed();
  }

  public override void Dispose() {
    Inventory.SlotModified -= OnSlotModified;
    foreach (LoadedTexture texture in _texts.Values)
      texture.Dispose();
    _texts.Clear();
    base.Dispose();
  }
}

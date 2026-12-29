using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting;

/// <summary>One row of a <see cref="StationListPane"/>.</summary>
/// <param name="Stacks">The stacks the row shows, one at a time in turn; empty for a row with nothing to draw.</param>
public sealed record StationListEntry(IReadOnlyList<ItemStack> Stacks);

/// <summary>A scrolled list of stacks with their names, one entry selectable by click. Rows are
/// <see cref="CellHeight"/> high; the owner feeds a scrollbar from <see cref="TotalHeight"/> and
/// <see cref="ScrollOffset"/>.</summary>
public sealed class StationListPane : GuiElement {
  /// <summary>The height of one row in GUI units.</summary>
  public const int CellHeight = 34;

  /// <summary>The font size of a row's name in GUI units.</summary>
  public const float RowFontSize = 14f;

  private const double TextX = 38;

  /// <summary>The fill of the row under the mouse, the ledger rows' hover fill; the selected row's is
  /// stronger.</summary>
  internal static readonly int HoverColor = ColorUtil.ToRgba(26, 255, 255, 255);

  /// <summary>Milliseconds a row shows each of its stacks.</summary>
  public const long CycleMilliseconds = 1500;

  private readonly Action<int> _onSelect;
  private readonly StackHover? _hover;
  private readonly CairoFont _font = CairoFont
    .WhiteSmallText()
    .WithFontSize(RowFontSize);
  private readonly Dictionary<string, LoadedTexture> _texts = [];
  private readonly DummySlot _slot = new();

  private IReadOnlyList<StationListEntry> _entries = [];
  private string _emptyText = "";

  /// <param name="capi">The client api.</param>
  /// <param name="bounds">The list's bounds, without its scrollbar.</param>
  /// <param name="onSelect">Called with the row index when a row is clicked.</param>
  /// <param name="hover">Shows the stack of the row under the mouse; null for none.</param>
  public StationListPane(
    ICoreClientAPI capi,
    ElementBounds bounds,
    Action<int> onSelect,
    StackHover? hover = null
  )
    : base(capi, bounds) {
    _onSelect = onSelect;
    _hover = hover;
  }

  /// <summary>The selected row, or -1 for none.</summary>
  public int Selected { get; set; } = -1;

  /// <summary>The number of rows.</summary>
  public int Count => _entries.Count;

  /// <summary>How far the rows are scrolled up, in screen pixels.</summary>
  public float ScrollOffset { get; set; }

  /// <summary>The height of all rows in screen pixels.</summary>
  public float TotalHeight => (float)scaled(CellHeight * _entries.Count);

  /// <summary>The font a row's name is drawn in.</summary>
  internal CairoFont Font => _font;

  /// <summary>The width a row's name may take before it wraps, in screen pixels; a row holds two lines.</summary>
  internal double TextWidth => Bounds.InnerWidth - scaled(TextX + 4);

  /// <summary>The name a row shows for one of its stacks, without the stack's variant; the count is drawn on
  /// the icon.</summary>
  internal static string RowText(ItemStack stack) =>
    WorkbenchPatterns.LayoutName(stack);

  /// <summary>The bounds of a sunk border round a list, which grows 3 GUI units past it on every side.</summary>
  /// <param name="list">The list's bounds.</param>
  internal static ElementBounds InsetOf(ElementBounds list) =>
    list.FlatCopy().FixedGrow(6).WithFixedOffset(-3, -3);

  /// <summary>The row under a point.</summary>
  /// <param name="x">Screen x in pixels.</param>
  /// <param name="y">Screen y in pixels.</param>
  /// <returns>The row's index, or -1 when the point is outside the pane or below the last row.</returns>
  internal int RowAt(double x, double y) {
    if (!Bounds.PointInside(x, y))
      return -1;
    int row = (int)
      Math.Floor((y - Bounds.absY + ScrollOffset) / scaled(CellHeight));
    return row >= 0 && row < _entries.Count ? row : -1;
  }

  /// <summary>Replaces the rows and clears the selection and the scroll.</summary>
  /// <param name="entries">The rows, in order.</param>
  /// <param name="emptyText">What the pane says while it has no rows.</param>
  public void SetEntries(
    IReadOnlyList<StationListEntry> entries,
    string emptyText
  ) {
    _entries = entries;
    _emptyText = emptyText;
    Selected = -1;
    ScrollOffset = 0;
  }

  public override void RenderInteractiveElements(float deltaTime) {
    api.Render.PushScissor(Bounds, true);
    if (_entries.Count == 0)
      DrawText(
        _emptyText,
        Bounds.renderX,
        Bounds.renderY,
        (int)Bounds.InnerWidth
      );

    double cell = scaled(CellHeight);
    int hover = RowAt(api.Input.MouseX, api.Input.MouseY);
    long turn = api.ElapsedMilliseconds / CycleMilliseconds;
    for (int i = 0; i < _entries.Count; i++) {
      double y = Bounds.renderY + (i * cell) - ScrollOffset;
      if (y + cell < Bounds.renderY || y > Bounds.renderY + Bounds.InnerHeight)
        continue;
      if (i == Selected || i == hover)
        api.Render.RenderRectangle(
          (float)Bounds.renderX,
          (float)y,
          60,
          (float)Bounds.InnerWidth,
          (float)cell,
          i == Selected ? ColorUtil.ToRgba(90, 255, 255, 255) : HoverColor
        );
      IReadOnlyList<ItemStack> stacks = _entries[i].Stacks;
      if (stacks.Count == 0)
        continue;
      ItemStack stack = stacks[(int)(turn % stacks.Count)];
      _slot.Itemstack = stack;
      api.Render.RenderItemstackToGui(
        _slot,
        Bounds.renderX + scaled(16),
        y + (cell / 2),
        100,
        (float)scaled(24),
        ColorUtil.WhiteArgb,
        deltaTime
      );
      if (i == hover)
        _hover?.Offer(stack, Bounds.renderX, y, Bounds.InnerWidth, cell);
      DrawText(
        RowText(stack),
        Bounds.renderX + scaled(TextX),
        y + (cell / 2),
        (int)TextWidth,
        true
      );
    }
    api.Render.PopScissor();
  }

  public override void OnMouseDownOnElement(ICoreClientAPI api, MouseEvent args) {
    base.OnMouseDownOnElement(api, args);
    int row = RowAt(args.X, args.Y);
    if (row >= 0)
      _onSelect(row);
  }

  private void DrawText(
    string text,
    double x,
    double y,
    int width,
    bool centered = false
  ) {
    if (text.Length == 0)
      return;
    if (!_texts.TryGetValue(text, out LoadedTexture? texture)) {
      texture = DiagramInfoPane.TextTexture(api, text, _font, width);
      _texts[text] = texture;
    }
    api.Render.Render2DTexturePremultipliedAlpha(
      texture.TextureId,
      x,
      centered ? y - (texture.Height / 2) : y,
      texture.Width,
      texture.Height,
      100
    );
  }

  public override void Dispose() {
    foreach (LoadedTexture texture in _texts.Values)
      texture.Dispose();
    _texts.Clear();
    base.Dispose();
  }
}

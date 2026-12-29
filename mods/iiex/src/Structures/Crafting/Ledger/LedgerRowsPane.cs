using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cairo;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.Ledger;

/// <summary>A named stretch of a row that a click can land on.</summary>
/// <param name="Name">What the click reports.</param>
/// <param name="X">The left edge, in GUI units from the row's left.</param>
/// <param name="Width">The width in GUI units.</param>
/// <param name="Label">What is drawn in it, centred; empty for nothing. The row's own text stops before the
/// first labelled zone.</param>
/// <param name="Button">Whether it is drawn as a button, else its label stands alone.</param>
/// <param name="Tooltip">Shown over the zone in place of the row's; empty for the row's.</param>
public sealed record LedgerZone(
  string Name,
  double X,
  double Width,
  string Label = "",
  bool Button = false,
  string Tooltip = ""
);

/// <summary>One row of a <see cref="LedgerRowsPane"/>.</summary>
/// <param name="Stacks">The stacks the row shows, one at a time in turn; empty for none.</param>
/// <param name="Text">The row's first line, wrapped to the pane.</param>
/// <param name="Second">A second, smaller line under the first; empty for none.</param>
/// <param name="Right">Smaller text at the right edge of the last of the two lines; empty for none.</param>
/// <param name="Ticked">Null for a row without a box, else whether its box is ticked.</param>
/// <param name="Zones">Stretches that report their own name when clicked; null for none.</param>
/// <param name="Tooltip">Shown beside the pointer over the row; empty for none.</param>
/// <param name="Heading">Whether the row is a heading, drawn in bold.</param>
/// <param name="Live">Whether a click on the row itself does something; such a row lights under the
/// pointer.</param>
/// <param name="Pins">Whether the row stays at the top of the pane while the rows after it scroll, until the next
/// pinned row takes its place.</param>
public sealed record LedgerRow(
  IReadOnlyList<ItemStack> Stacks,
  string Text,
  string Second = "",
  string Right = "",
  bool? Ticked = null,
  IReadOnlyList<LedgerZone>? Zones = null,
  string Tooltip = "",
  bool Heading = false,
  bool Live = false,
  bool Pins = false
);

/// <summary>The ledger's scrolled rows: head lines, the bill, the order list and an order. A row is
/// <see cref="MinHeight"/> high at least and grows with its wrapped text; the owner feeds a scrollbar
/// from <see cref="TotalHeight"/> and <see cref="ScrollOffset"/>.</summary>
public sealed class LedgerRowsPane : GuiElement {
  /// <summary>The least height of a row in GUI units.</summary>
  public const int MinHeight = 25;

  /// <summary>The name of the zone a click on a row's box reports.</summary>
  public const string TickZone = "tick";

  /// <summary>The name of the zone a click on the rest of a row reports.</summary>
  public const string RowZone = "row";

  private const double Padding = 3;
  private const double BoxSize = 16;
  private const double BoxX = 4;
  private const double IconSize = 20;
  private const double ButtonHeight = 22;

  private static readonly double[] HoverFill = [1, 1, 1, 0.1];
  private static readonly double[] SelectedFill = [1, 1, 1, 0.2];
  private static readonly double[] BoxFill = [0.05, 0.06, 0.08, 0.55];
  private static readonly double[] TickFill = [0.78, 0.67, 0.35, 1];
  private static readonly double[] TooltipFill = [0.12, 0.09, 0.07, 0.95];
  private static readonly double[] PinnedFill = [0.12, 0.09, 0.07, 1];

  private sealed record Made(
    LoadedTexture Text,
    LoadedTexture? Second,
    LoadedTexture? Right,
    IReadOnlyList<LoadedTexture> Zones,
    double Top,
    double Height
  );

  private readonly Action<int, string> _onClick;
  private readonly StackHover? _hover;
  private readonly CairoFont _font = CairoFont.WhiteSmallText();
  private readonly CairoFont _headingFont = CairoFont
    .WhiteSmallText()
    .WithWeight(FontWeight.Bold);
  private readonly CairoFont _detailFont = CairoFont.WhiteDetailText();
  private readonly List<LoadedTexture> _textures = [];
  private readonly Dictionary<double[], LoadedTexture> _fills = [];
  private readonly DummySlot _slot = new();

  private IReadOnlyList<LedgerRow> _rows = [];
  private List<Made> _made = [];
  private LoadedTexture? _empty;
  private LoadedTexture? _tooltip;
  private string _tooltipText = "";
  private float _total;

  /// <param name="capi">The client api.</param>
  /// <param name="bounds">The pane's bounds, without its scrollbar.</param>
  /// <param name="onClick">Called with the row index and the name of the zone clicked: <see cref="TickZone"/>,
  /// a row's own zone, or <see cref="RowZone"/>.</param>
  /// <param name="hover">Shows the stack of the row under the mouse, its box and zones aside; null for
  /// none.</param>
  public LedgerRowsPane(
    ICoreClientAPI capi,
    ElementBounds bounds,
    Action<int, string> onClick,
    StackHover? hover = null
  )
    : base(capi, bounds) {
    _onClick = onClick;
    _hover = hover;
  }

  /// <summary>How far the rows are scrolled up, in screen pixels.</summary>
  public float ScrollOffset { get; set; }

  /// <summary>The selected row, or -1 for none.</summary>
  public int Selected { get; set; } = -1;

  /// <summary>The scrollbar the mouse wheel turns while the pointer is over the pane; null for none.</summary>
  public GuiElementScrollbar? Scrollbar { get; set; }

  /// <summary>The height of all rows in screen pixels.</summary>
  public float TotalHeight => _total;

  /// <summary>The rows, as last set.</summary>
  public IReadOnlyList<LedgerRow> Rows => _rows;

  /// <summary>What the pane says while it has no rows.</summary>
  public string EmptyText { get; private set; } = "";

  /// <summary>The number of rows.</summary>
  public int Count => _rows.Count;

  /// <summary>The top of a row below the pane's top, in screen pixels, scroll not applied.</summary>
  /// <param name="index">A row index below <see cref="Count"/>.</param>
  public double RowTop(int index) => _made[index].Top;

  /// <summary>The height of a row in screen pixels.</summary>
  /// <param name="index">A row index below <see cref="Count"/>.</param>
  public double RowHeight(int index) => _made[index].Height;

  /// <summary>Replaces the rows and clears the selection and the scroll.</summary>
  /// <param name="rows">The rows, in order.</param>
  /// <param name="emptyText">What the pane says while it has no rows.</param>
  public void SetRows(IReadOnlyList<LedgerRow> rows, string emptyText) {
    ClearTextures();
    _rows = rows;
    EmptyText = emptyText;
    Selected = -1;
    _empty = Make(emptyText, _font, (int)Bounds.InnerWidth);
    double top = 0;
    _made = [];
    foreach (LedgerRow row in rows) {
      double right = 0;
      LoadedTexture? rightText = null;
      if (row.Right.Length > 0) {
        rightText = Make(row.Right, _detailFont, 10000);
        right = rightText.Width + scaled(8);
      }
      double buttons = 0;
      var zones = new List<LoadedTexture>();
      foreach (LedgerZone zone in row.Zones ?? []) {
        zones.Add(MakeZone(zone));
        if (zone.Label.Length > 0)
          buttons = Math.Max(buttons, Bounds.InnerWidth - scaled(zone.X - 4));
      }
      double width = Bounds.InnerWidth - scaled(TextX(row)) - scaled(4);
      double beside = width - Math.Max(buttons, right);
      LoadedTexture text = Make(
        row.Text,
        row.Heading ? _headingFont : _font,
        (int)(row.Second.Length > 0 ? width - buttons : beside)
      );
      LoadedTexture? second =
        row.Second.Length > 0
          ? Make(row.Second, _detailFont, (int)beside)
          : null;
      double height = Math.Max(
        scaled(MinHeight),
        text.Height + (second?.Height ?? 0) + scaled(2 * Padding)
      );
      _made.Add(new Made(text, second, rightText, zones, top, height));
      top += height;
    }
    _total = (float)top;
    ScrollOffset = 0;
  }

  private static double TextX(LedgerRow row) =>
    (row.Ticked == null ? 6 : BoxX + BoxSize + 8)
    + (row.Stacks.Count == 0 ? 0 : IconSize + 6);

  /// <summary>The width of a button that holds a label, in GUI units.</summary>
  internal static double LabelWidth(string label) =>
    (CairoFont.WhiteSmallText().GetTextExtents(label).Width / scaled(1)) + 14;

  // The game's own wrapping cuts an overlong word only at the start of a text.
  private static string BreakWords(string text, CairoFont font, int width) {
    double Width(string part) => font.GetTextExtents(part).Width;

    if (text.Split(' ', '\n').All(word => Width(word) < width))
      return text;
    var broken = new StringBuilder();
    string line = "";
    foreach (string word in text.Split(' ')) {
      string start = line.Length == 0 ? "" : line + " ";
      if (broken.Length > 0)
        broken.Append(' ');
      if (Width(word) < width) {
        line = Width(start + word) < width ? start + word : word;
        broken.Append(word);
        continue;
      }
      line = start;
      foreach (char letter in word) {
        if (line.Length > 0 && Width(line + letter) >= width) {
          broken.Append('\n');
          line = "";
        }
        line += letter;
        broken.Append(letter);
      }
    }
    return broken.ToString();
  }

  private LoadedTexture Make(string text, CairoFont font, int width) {
    width = Math.Max(width, 1);
    string broken = BreakWords(text, font, width);
    // The one-width overload shrinks to the widest line, which would cut the broken word again.
    LoadedTexture texture =
      text.Length == 0 ? new LoadedTexture(api)
      : broken == text ? DiagramInfoPane.TextTexture(api, text, font, width)
      : api.Gui.TextTexture.GenTextTexture(
        broken,
        font,
        width,
        (int)new TextDrawUtil().GetMultilineTextHeight(font, broken, width) + 1,
        orientation: EnumTextOrientation.Left
      );
    _textures.Add(texture);
    return texture;
  }

  private LoadedTexture MakeZone(LedgerZone zone) {
    var texture = new LoadedTexture(api);
    _textures.Add(texture);
    if (zone.Label.Length == 0)
      return texture;
    int width = (int)scaled(zone.Width);
    int height = (int)scaled(ButtonHeight);
    using var surface = new ImageSurface(Format.Argb32, width, height);
    using Context ctx = genContext(surface);
    if (zone.Button) {
      ctx.SetSourceRGBA(GuiStyle.ButtonBackColor);
      ctx.Paint();
      EmbossRoundRectangleElement(ctx, 0, 0, width, height, false, 2, 1);
    }
    _font.SetupContext(ctx);
    TextExtents text = _font.GetTextExtents(zone.Label);
    FontExtents font = _font.GetFontExtents();
    ctx.MoveTo(
      ((width - text.Width) / 2) - text.XBearing,
      (height + font.Ascent - font.Descent) / 2
    );
    ctx.ShowText(zone.Label);
    generateTexture(surface, ref texture);
    _textures[^1] = texture;
    return texture;
  }

  private void Fill(
    double[] color,
    double x,
    double y,
    double width,
    double height,
    float z
  ) {
    if (!_fills.TryGetValue(color, out LoadedTexture? texture)) {
      texture = new LoadedTexture(api);
      using var surface = new ImageSurface(Format.Argb32, 2, 2);
      using Context ctx = genContext(surface);
      ctx.SetSourceRGBA(color);
      ctx.Paint();
      generateTexture(surface, ref texture, false);
      _fills[color] = texture;
    }
    api.Render.Render2DTexturePremultipliedAlpha(
      texture.TextureId,
      x,
      y,
      width,
      height,
      z
    );
  }

  public override void RenderInteractiveElements(float deltaTime) {
    api.Render.PushScissor(Bounds, true);
    if (_rows.Count == 0 && _empty != null)
      Draw(_empty, Bounds.renderX, Bounds.renderY);

    long turn = api.ElapsedMilliseconds / StationListPane.CycleMilliseconds;
    int hover = HoverRow();
    bool item = false;
    for (int i = 0; i < _rows.Count; i++) {
      Made made = _made[i];
      double y = Bounds.renderY + made.Top - ScrollOffset;
      if (
        y + made.Height < Bounds.renderY
        || y > Bounds.renderY + Bounds.InnerHeight
      )
        continue;
      LedgerRow row = _rows[i];
      if (i == Selected || (i == hover && row.Live))
        Fill(
          i == Selected ? SelectedFill : HoverFill,
          Bounds.renderX,
          y,
          Bounds.InnerWidth,
          made.Height,
          60
        );
      double left = Bounds.renderX;
      if (row.Ticked is { } ticked) {
        double box = scaled(BoxSize);
        double boxY = y + scaled(Padding) + 1;
        Fill(BoxFill, left + scaled(BoxX), boxY, box, box, 60);
        if (ticked)
          Fill(
            TickFill,
            left + scaled(BoxX + 3),
            boxY + scaled(3),
            box - scaled(6),
            box - scaled(6),
            61
          );
        if (i == hover && TickHovered())
          Fill(HoverFill, left + scaled(BoxX), boxY, box, box, 62);
        left += scaled(BoxX + BoxSize + 8);
      } else
        left += scaled(6);
      if (row.Stacks.Count > 0) {
        _slot.Itemstack = row.Stacks[(int)(turn % row.Stacks.Count)];
        api.Render.RenderItemstackToGui(
          _slot,
          left + scaled(IconSize / 2),
          y + scaled(Padding) + scaled(IconSize / 2),
          100,
          (float)scaled(IconSize),
          ColorUtil.WhiteArgb,
          deltaTime
        );
        if (
          i == hover
          && (row.Ticked == null || !TickHovered())
          && HoverZone(row) == null
        )
          item =
            _hover?.Offer(
              row.Stacks[(int)(turn % row.Stacks.Count)],
              Bounds.renderX,
              y,
              Bounds.InnerWidth,
              made.Height
            ) == true;
      }
      double textX = Bounds.renderX + scaled(TextX(row));
      Draw(made.Text, textX, y + scaled(Padding));
      if (made.Second != null)
        Draw(made.Second, textX, y + scaled(Padding) + made.Text.Height);
      if (made.Right != null)
        Draw(
          made.Right,
          Bounds.renderX + Bounds.InnerWidth - made.Right.Width - scaled(4),
          y + scaled(Padding) + (made.Second == null ? 0 : made.Text.Height)
        );
      for (int z = 0; z < made.Zones.Count; z++) {
        LedgerZone zone = row.Zones![z];
        double x = Bounds.renderX + scaled(zone.X);
        double top = y + scaled((MinHeight - ButtonHeight) / 2);
        Draw(made.Zones[z], x, top);
        if (zone.Button && i == hover && zone == HoverZone(row))
          Fill(
            HoverFill,
            x,
            top,
            made.Zones[z].Width,
            made.Zones[z].Height,
            101
          );
      }
    }
    if (Pinned() is { } pin) {
      Made made = _made[pin.Index];
      double y = Bounds.renderY + pin.Top;
      Fill(PinnedFill, Bounds.renderX, y, Bounds.InnerWidth, made.Height, 150);
      Draw(
        made.Text,
        Bounds.renderX + scaled(TextX(_rows[pin.Index])),
        y + scaled(Padding),
        151
      );
    }
    api.Render.PopScissor();

    if (hover < 0)
      return;
    LedgerRow over = _rows[hover];
    string tooltip = HoverZone(over) is { Tooltip.Length: > 0 } at
      ? at.Tooltip
      : over.Tooltip;
    if (tooltip.Length > 0)
      DrawTooltip(tooltip, item);
  }

  // The last pinned row scrolled above the pane's top, and where its copy is drawn from the pane's top: pushed
  // up by the next pinned row as that one arrives.
  private (int Index, double Top)? Pinned() {
    int at = -1;
    for (int i = 0; i < _rows.Count && _made[i].Top < ScrollOffset; i++)
      if (_rows[i].Pins)
        at = i;
    if (at < 0)
      return null;
    int next = at + 1;
    while (next < _rows.Count && !_rows[next].Pins)
      next++;
    double push =
      next == _rows.Count
        ? 0
        : Math.Min(0, _made[next].Top - ScrollOffset - _made[at].Height);
    return (at, push);
  }

  private int RowUnder(double paneY) =>
    Pinned() is { } pin
    && paneY >= pin.Top
    && paneY < pin.Top + _made[pin.Index].Height
      ? pin.Index
      : RowAt(paneY + ScrollOffset);

  private bool TickHovered() =>
    api.Input.MouseX - Bounds.absX < scaled(BoxX + BoxSize + 4);

  private LedgerZone? HoverZone(LedgerRow row) =>
    ZoneAt(row, api.Input.MouseX - Bounds.absX);

  private static LedgerZone? ZoneAt(LedgerRow row, double x) {
    foreach (LedgerZone zone in row.Zones ?? [])
      if (x >= scaled(zone.X) && x < scaled(zone.X + zone.Width))
        return zone;
    return null;
  }

  private int HoverRow() {
    if (!Bounds.PointInside(api.Input.MouseX, api.Input.MouseY))
      return -1;
    return RowUnder(api.Input.MouseY - Bounds.absY);
  }

  private int RowAt(double y) {
    for (int i = 0; i < _made.Count; i++)
      if (y >= _made[i].Top && y < _made[i].Top + _made[i].Height)
        return i;
    return -1;
  }

  // The item tooltip hangs below the pointer, the text beside it goes above.
  private void DrawTooltip(string text, bool above) {
    if (_tooltip == null || _tooltipText != text) {
      _tooltip?.Dispose();
      _tooltip = DiagramInfoPane.TextTexture(
        api,
        text,
        _detailFont,
        (int)scaled(300)
      );
      _tooltipText = text;
    }
    double pad = scaled(4);
    double width = _tooltip.Width + (2 * pad);
    double x = Math.Max(
      0,
      Math.Min(api.Input.MouseX + scaled(12), api.Render.FrameWidth - width)
    );
    double height = _tooltip.Height + (2 * pad);
    double y = above
      ? Math.Max(0, api.Input.MouseY - scaled(12) - height)
      : api.Input.MouseY + scaled(12);
    Fill(TooltipFill, x, y, width, height, 200);
    Draw(_tooltip, x + pad, y + pad, 201);
  }

  public override void OnMouseDownOnElement(ICoreClientAPI api, MouseEvent args) {
    base.OnMouseDownOnElement(api, args);
    int row = RowUnder(args.Y - Bounds.absY);
    if (row < 0)
      return;
    double x = args.X - Bounds.absX;
    LedgerRow made = _rows[row];
    string zone =
      made.Ticked != null && x < scaled(BoxX + BoxSize + 4)
        ? TickZone
        : ZoneAt(made, x)?.Name ?? RowZone;
    _onClick(row, zone);
  }

  public override void OnMouseWheel(
    ICoreClientAPI api,
    MouseWheelEventArgs args
  ) {
    if (!Bounds.PointInside(api.Input.MouseX, api.Input.MouseY))
      return;
    Scrollbar?.OnMouseWheel(api, args);
    args.SetHandled(true);
  }

  private void Draw(LoadedTexture texture, double x, double y, float z = 100) {
    if (texture.TextureId == 0)
      return;
    api.Render.Render2DTexturePremultipliedAlpha(
      texture.TextureId,
      x,
      y,
      texture.Width,
      texture.Height,
      z
    );
  }

  private void ClearTextures() {
    foreach (LoadedTexture texture in _textures)
      texture.Dispose();
    _textures.Clear();
  }

  public override void Dispose() {
    ClearTextures();
    foreach (LoadedTexture fill in _fills.Values)
      fill.Dispose();
    _fills.Clear();
    _tooltip?.Dispose();
    base.Dispose();
  }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cairo;
using ExpandedLib.Bills;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.Ledger;

/// <summary>The ledger's bill as a <see cref="LedgerChart"/>: an icon with its count for each thing and thin
/// links behind them. Pointing at a thing lights its own links and dims the rest. It scrolls down by the
/// owner's scrollbar and across by its own bar, by the wheel with Shift, and both ways by dragging the ground
/// between the things.</summary>
public sealed class LedgerChartPane : GuiElement {
  private const double Margin = 10;
  private const double ItemSize = 20;
  private const double BoxSize = 10;
  private const double BarHeight = 8;
  private const double MinColumn = 104;
  private const double MaxColumn = 320;
  private const double MinRow = 41;
  private const double MaxRow = 56;

  private static readonly double[] NodeFill = [0.05, 0.04, 0.03, 0.75];
  private static readonly double[] PointedFill = [0.42, 0.34, 0.22, 1];
  private static readonly double[] DimFill = [0.2, 0.16, 0.12, 0.72];
  private static readonly double[] LinkFill = [0.62, 0.55, 0.45, 0.55];
  private static readonly double[] DimLinkFill = [0.62, 0.55, 0.45, 0.16];
  private static readonly double[] LitFill = [0.95, 0.8, 0.42, 1];
  private static readonly double[] BoxFill = [0.3, 0.26, 0.2, 1];
  private static readonly double[] TickFill = [0.78, 0.67, 0.35, 1];
  private static readonly double[] BarFill = [0, 0, 0, 0.3];
  private static readonly double[] HandleFill = [0.45, 0.37, 0.27, 1];
  private static readonly double[] TooltipFill = [0.12, 0.09, 0.07, 0.95];

  private readonly Action<int, string> _onClick;
  private readonly StackHover? _hover;
  private bool _itemShown;
  private readonly CairoFont _font = CairoFont.WhiteSmallText();
  private readonly CairoFont _detailFont = CairoFont.WhiteDetailText();
  private readonly CairoFont _countFont = CairoFont
    .WhiteDetailText()
    .WithStroke([0, 0, 0, 1], 2);
  private readonly Dictionary<double[], LoadedTexture> _fills = [];
  private readonly List<LoadedTexture> _counts = [];
  private readonly DummySlot _slot = new();

  private LedgerChart? _chart;
  private IReadOnlyList<LedgerRow> _rows = [];
  private IReadOnlyList<IReadOnlyList<LedgerStroke>> _routes = [];
  private LedgerStroke[] _strokes = [];
  private LoadedTexture? _empty;
  private double _column;
  private double _row;
  private float _across;

  private int _pointed = -1;
  private bool[] _litNodes = [];
  private LedgerStroke[] _litStrokes = [];
  private LoadedTexture? _tooltip;

  private (int X, int Y, float Across, float Down)? _drag;
  private bool _barDrag;

  /// <param name="capi">The client api.</param>
  /// <param name="bounds">The pane's bounds, without its scrollbar.</param>
  /// <param name="onClick">Called with the bill line of the thing clicked and what the click does:
  /// <see cref="LedgerRowsPane.TickZone"/> for a left click on a row with a box,
  /// <see cref="LedgerRowsPane.RowZone"/> for one on a row without, the name of the row's zone for a right
  /// click.</param>
  /// <param name="hover">Shows the stack of the thing under the mouse; null for none.</param>
  public LedgerChartPane(
    ICoreClientAPI capi,
    ElementBounds bounds,
    Action<int, string> onClick,
    StackHover? hover = null
  )
    : base(capi, bounds) {
    _onClick = onClick;
    _hover = hover;
  }

  /// <summary>The chart shown, or null before the first.</summary>
  public LedgerChart? Chart => _chart;

  /// <summary>The bill's rows, as last set.</summary>
  public IReadOnlyList<LedgerRow> Rows => _rows;

  /// <summary>What the pane says while the chart has no things.</summary>
  public string EmptyText { get; private set; } = "";

  /// <summary>The scrollbar that turns the chart up and down; null for none.</summary>
  public GuiElementScrollbar? Scrollbar { get; set; }

  /// <summary>How far the chart is scrolled up, in screen pixels.</summary>
  public float ScrollOffset { get; set; }

  /// <summary>How far the chart is scrolled left, in screen pixels, 0 to the width out of sight.</summary>
  public float Across {
    get => _across;
    set =>
      _across = (float)
        Math.Clamp(value, 0, Math.Max(0, TotalWidth - Bounds.InnerWidth));
  }

  /// <summary>The height of the whole chart in screen pixels, its bar across included.</summary>
  public float TotalHeight =>
    _chart is not { Rows: > 0 }
      ? 0
      : (float)scaled(
        (2 * Margin)
          + ((_chart.Rows - 1) * _row)
          + LedgerChart.NodeSize
          + BarHeight
      );

  /// <summary>The width of the whole chart in screen pixels.</summary>
  public float TotalWidth =>
    _chart is not { Columns: > 0 }
      ? 0
      : (float)scaled(
        (2 * Margin) + ((_chart.Columns - 1) * _column) + LedgerChart.NodeSize
      );

  /// <summary>The thing under the pointer when the last frame was drawn, or -1.</summary>
  public int Pointed => _pointed;

  /// <summary>Shows a bill. The scroll stays where it was as far as the new chart reaches; the first chart opens
  /// at its products.</summary>
  /// <param name="chart">The bill's layout; the one shown already keeps its links.</param>
  /// <param name="rows">The bill's rows by line: their stacks, ticks and zones, the tooltip whole.</param>
  /// <param name="lines">The bill's lines, null for a heading.</param>
  /// <param name="emptyText">What the pane says while the chart has no things.</param>
  public void Set(
    LedgerChart chart,
    IReadOnlyList<LedgerRow> rows,
    IReadOnlyList<BillLine?> lines,
    string emptyText
  ) {
    Point(-1);
    _rows = rows;
    if (EmptyText != emptyText || _empty == null) {
      _empty?.Dispose();
      _empty = Text(emptyText, _font);
      EmptyText = emptyText;
    }
    if (chart == _chart)
      return;

    bool first = _chart is not { Columns: > 0 };
    _chart = chart;
    ClearCounts();
    foreach (LedgerNode node in chart.Nodes)
      _counts.Add(Text(CountOf(lines[node.Line]!), _countFont));
    double width = (Bounds.InnerWidth / scaled(1)) - (2 * Margin);
    double height = (Bounds.InnerHeight / scaled(1)) - (2 * Margin) - BarHeight;
    _column = Math.Clamp(
      (width - LedgerChart.NodeSize) / Math.Max(1, chart.Columns - 1),
      MinColumn,
      MaxColumn
    );
    _row = Math.Clamp(
      (height - LedgerChart.NodeSize) / Math.Max(1, chart.Rows - 1),
      MinRow,
      MaxRow
    );
    _routes = chart.Strokes(_column, _row);
    _strokes = Joined(_routes.SelectMany(r => r));
    Across = first ? TotalWidth : Across;
    if (first)
      ScrollOffset = (float)Math.Max(0, (TotalHeight - Bounds.InnerHeight) / 2);
  }

  /// <summary>The count drawn on a thing: what its line reads, or the first figure of the notes a line reads in
  /// its place, short from ten thousand up.</summary>
  internal static string CountOf(BillLine line) {
    double count =
      line.Kind != BillLineKind.Work ? line.Count
      : line.Notes is { Count: > 0 } notes && notes[0].Figures.Count > 0
        ? notes[0].Figures[0]
      : line.Pieces;
    return count >= 10000
      ? (count / 1000).ToString("0.#", CultureInfo.InvariantCulture) + "k"
      : count.ToString(
        count >= 100 ? "0" : "0.##",
        CultureInfo.InvariantCulture
      );
  }

  /// <summary>The strokes with those that lie on each other joined into one.</summary>
  private static LedgerStroke[] Joined(IEnumerable<LedgerStroke> strokes) {
    var joined = new List<LedgerStroke>();
    foreach (
      var line in strokes
        .Distinct()
        .GroupBy(s =>
          (Level: s.Height == 0, At: Math.Round(s.Height == 0 ? s.Y : s.X, 2))
        )
    ) {
      bool level = line.Key.Level;
      double from = double.NaN;
      double to = double.NaN;
      foreach (LedgerStroke stroke in line.OrderBy(s => level ? s.X : s.Y)) {
        double start = level ? stroke.X : stroke.Y;
        double end = start + stroke.Width + stroke.Height;
        if (start <= to) {
          to = Math.Max(to, end);
          continue;
        }
        Add();
        (from, to) = (start, end);
      }
      Add();

      void Add() {
        if (to > from)
          joined.Add(
            level
              ? new(from, line.Key.At, to - from, 0)
              : new(line.Key.At, from, 0, to - from)
          );
      }
    }
    return [.. joined];
  }

  private void Point(int node) {
    if (node == _pointed)
      return;
    _pointed = node;
    _tooltip?.Dispose();
    _tooltip = null;
    if (node < 0)
      return;
    (_litNodes, bool[] links) = _chart!.Lit(node);
    _litStrokes = Joined(_routes.Where((_, i) => links[i]).SelectMany(r => r));
    string tooltip = _rows[_chart.Nodes[node].Line].Tooltip;
    if (tooltip.Length > 0)
      _tooltip = DiagramInfoPane.TextTexture(
        api,
        tooltip,
        _detailFont,
        (int)scaled(300)
      );
  }

  private LoadedTexture Text(string text, CairoFont font) =>
    text.Length == 0
      ? new LoadedTexture(api)
      : DiagramInfoPane.TextTexture(
        api,
        text,
        font,
        (int)Math.Max(1, Bounds.InnerWidth)
      );

  private double Left => Bounds.renderX + scaled(Margin) - Across;

  private double Top => Bounds.renderY + scaled(Margin) - ScrollOffset;

  private double BarTop =>
    Bounds.renderY + Bounds.InnerHeight - scaled(BarHeight);

  private bool HasBar => TotalWidth > Bounds.InnerWidth + 0.5;

  /// <summary>The left top corner of a node on the screen, in pixels.</summary>
  /// <param name="node">A node index of <see cref="Chart"/>.</param>
  public (double X, double Y) NodeAt(int node) =>
    (
      Left + scaled(_chart!.Nodes[node].Column * _column),
      Top + scaled(_chart.Nodes[node].Row * _row)
    );

  private int NodeUnder(int x, int y) {
    if (_chart == null || !Bounds.PointInside(x, y) || (HasBar && y >= BarTop))
      return -1;
    double size = scaled(LedgerChart.NodeSize);
    for (int i = 0; i < _chart.Nodes.Count; i++) {
      (double left, double top) = NodeAt(i);
      if (x >= left && x < left + size && y >= top && y < top + size)
        return i;
    }
    return -1;
  }

  public override void RenderInteractiveElements(float deltaTime) {
    api.Render.PushScissor(Bounds, true);
    _itemShown = false;
    if (_chart is { Columns: > 0 }) {
      Point(
        _drag == null && !_barDrag
          ? NodeUnder(api.Input.MouseX, api.Input.MouseY)
          : -1
      );
      DrawStrokes(_strokes, _pointed < 0 ? LinkFill : DimLinkFill, 1, 55);
      if (_pointed >= 0)
        DrawStrokes(_litStrokes, LitFill, 2, 56);
      for (int i = 0; i < _chart.Nodes.Count; i++)
        DrawNode(i, deltaTime);
      if (HasBar)
        DrawBar();
    } else if (_empty != null)
      Draw(_empty, Bounds.renderX, Bounds.renderY, 100);
    api.Render.PopScissor();
    if (_tooltip != null)
      DrawTooltip(_tooltip);
  }

  private void DrawStrokes(
    LedgerStroke[] strokes,
    double[] color,
    double thickness,
    float z
  ) {
    double thick = Math.Max(1, Math.Round(scaled(thickness)));
    foreach (LedgerStroke stroke in strokes) {
      double x = Math.Round(Left + scaled(stroke.X));
      double y = Math.Round(Top + scaled(stroke.Y));
      double width = Math.Round(scaled(stroke.Width)) + thick;
      double height = Math.Round(scaled(stroke.Height)) + thick;
      if (Seen(x, y, width, height))
        Fill(color, x, y, width, height, z);
    }
  }

  private bool Seen(double x, double y, double width, double height) =>
    x + width > Bounds.renderX
    && x < Bounds.renderX + Bounds.InnerWidth
    && y + height > Bounds.renderY
    && y < Bounds.renderY + Bounds.InnerHeight;

  private void DrawNode(int node, float deltaTime) {
    (double x, double y) = NodeAt(node);
    double size = scaled(LedgerChart.NodeSize);
    if (!Seen(x, y, size, size))
      return;
    LedgerRow row = _rows[_chart!.Nodes[node].Line];
    Fill(node == _pointed ? PointedFill : NodeFill, x, y, size, size, 60);
    if (row.Stacks.Count > 0) {
      long turn = api.ElapsedMilliseconds / StationListPane.CycleMilliseconds;
      _slot.Itemstack = row.Stacks[(int)(turn % row.Stacks.Count)];
      api.Render.RenderItemstackToGui(
        _slot,
        x + (size / 2),
        y + (size / 2),
        100,
        (float)scaled(ItemSize),
        ColorUtil.WhiteArgb,
        deltaTime,
        showStackSize: false
      );
      if (node == _pointed)
        _itemShown =
          _hover?.Offer(
            row.Stacks[(int)(turn % row.Stacks.Count)],
            x,
            y,
            size,
            size
          ) == true;
    }
    LoadedTexture count = _counts[node];
    Draw(
      count,
      x + size - count.Width + scaled(2),
      y + size - count.Height + scaled(2),
      160
    );
    if (row.Ticked is { } ticked) {
      double box = scaled(BoxSize);
      Fill(BoxFill, x, y, box, box, 160);
      if (ticked)
        Fill(
          TickFill,
          x + scaled(2),
          y + scaled(2),
          box - scaled(4),
          box - scaled(4),
          161
        );
    }
    if (_pointed >= 0 && !_litNodes[node])
      Fill(DimFill, x, y, size + scaled(2), size + scaled(2), 170);
  }

  private (double X, double Width) Handle {
    get {
      double width = Bounds.InnerWidth * Bounds.InnerWidth / TotalWidth;
      return (
        Bounds.renderX + (Across * Bounds.InnerWidth / TotalWidth),
        width
      );
    }
  }

  private void DrawBar() {
    double height = scaled(BarHeight);
    Fill(BarFill, Bounds.renderX, BarTop, Bounds.InnerWidth, height, 180);
    (double x, double width) = Handle;
    Fill(HandleFill, x, BarTop, width, height, 181);
  }

  private void DrawTooltip(LoadedTexture tooltip) {
    double pad = scaled(4);
    double width = tooltip.Width + (2 * pad);
    double height = tooltip.Height + (2 * pad);
    double x = Math.Max(
      0,
      Math.Min(api.Input.MouseX + scaled(12), api.Render.FrameWidth - width)
    );
    // The item tooltip hangs below the pointer, the text beside it goes above.
    double y = Math.Max(
      0,
      _itemShown
        ? api.Input.MouseY - scaled(12) - height
        : Math.Min(
          api.Input.MouseY + scaled(12),
          api.Render.FrameHeight - height
        )
    );
    Fill(TooltipFill, x, y, width, height, 200);
    Draw(tooltip, x + pad, y + pad, 201);
  }

  public override void OnMouseDownOnElement(ICoreClientAPI api, MouseEvent args) {
    base.OnMouseDownOnElement(api, args);
    if (_chart == null)
      return;
    int node = NodeUnder(args.X, args.Y);
    if (node < 0) {
      if (HasBar && args.Y >= BarTop) {
        _barDrag = true;
        (double x, double width) = Handle;
        if (args.X < x || args.X >= x + width)
          Across = (float)(
            (args.X - Bounds.renderX - (width / 2))
            * TotalWidth
            / Bounds.InnerWidth
          );
      }
      _drag = (args.X, args.Y, Across, ScrollOffset);
      return;
    }
    int line = _chart.Nodes[node].Line;
    LedgerRow row = _rows[line];
    if (args.Button == EnumMouseButton.Left)
      _onClick(
        line,
        row.Ticked != null ? LedgerRowsPane.TickZone : LedgerRowsPane.RowZone
      );
    else if (
      args.Button == EnumMouseButton.Right
      && row.Zones is [{ } zone, ..]
    )
      _onClick(line, zone.Name);
  }

  public override void OnMouseMove(ICoreClientAPI api, MouseEvent args) {
    if (_drag is not { } drag)
      return;
    if (_barDrag) {
      Across =
        drag.Across
        + (float)((args.X - drag.X) * TotalWidth / Bounds.InnerWidth);
      return;
    }
    Across = drag.Across - (args.X - drag.X);
    Down(drag.Down - (args.Y - drag.Y));
  }

  /// <summary>Scrolls the chart to a height and takes the scrollbar along.</summary>
  private void Down(float offset) {
    ScrollOffset = (float)
      Math.Clamp(offset, 0, Math.Max(0, TotalHeight - Bounds.InnerHeight));
    if (Scrollbar != null)
      Scrollbar.CurrentYPosition = ScrollOffset;
  }

  public override void OnMouseUp(ICoreClientAPI api, MouseEvent args) {
    _drag = null;
    _barDrag = false;
  }

  public override void OnMouseWheel(
    ICoreClientAPI api,
    MouseWheelEventArgs args
  ) {
    if (!Bounds.PointInside(api.Input.MouseX, api.Input.MouseY))
      return;
    if (
      api.Input.KeyboardKeyState[(int)GlKeys.ShiftLeft]
      || TotalHeight <= Bounds.InnerHeight
    )
      Across -= (float)scaled(102) * args.deltaPrecise;
    else
      Scrollbar?.OnMouseWheel(api, args);
    args.SetHandled(true);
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
      using var surface = new ImageSurface(Format.Argb32, 64, 64);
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

  private void Draw(LoadedTexture texture, double x, double y, float z) {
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

  private void ClearCounts() {
    foreach (LoadedTexture count in _counts)
      count.Dispose();
    _counts.Clear();
  }

  public override void Dispose() {
    ClearCounts();
    foreach (LoadedTexture fill in _fills.Values)
      fill.Dispose();
    _fills.Clear();
    _empty?.Dispose();
    _tooltip?.Dispose();
    base.Dispose();
  }
}

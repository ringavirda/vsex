using System;
using System.Collections.Generic;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.DesignTable;

/// <summary>The design table's trade column, one selectable, each row an insignia and the trade's name. Rows are <see cref="CellHeight"/> high; the owner feeds a scrollbar from
/// <see cref="TotalHeight"/> and <see cref="ScrollOffset"/>.</summary>
public sealed class DiagramCategoryPane : GuiElement {
  /// <summary>The height of one row in GUI units.</summary>
  public const int CellHeight = 30;

  /// <summary>The side of a drawn insignia in GUI units; the 5 x 5 texture is scaled up unsmoothed.</summary>
  public const int InsigniaSize = 20;

  /// <summary>The font size of a row's name in GUI units; two lines fill a row.</summary>
  public const float FontSize = 12f;

  private readonly Action<int> _onSelect;
  private readonly CairoFont _font = CairoFont
    .WhiteSmallText()
    .WithFontSize(FontSize);
  private readonly Dictionary<string, LoadedTexture> _texts = [];
  private readonly Dictionary<string, int> _insignia = [];

  private IReadOnlyList<string> _entries = [];

  /// <param name="capi">The client api.</param>
  /// <param name="bounds">The column's bounds, without its scrollbar.</param>
  /// <param name="onSelect">Called with the entry index when a row is clicked.</param>
  public DiagramCategoryPane(
    ICoreClientAPI capi,
    ElementBounds bounds,
    Action<int> onSelect
  )
    : base(capi, bounds) {
    _onSelect = onSelect;
  }

  /// <summary>The selected entry, or -1 for none.</summary>
  public int Selected { get; set; } = -1;

  /// <summary>How far the rows are scrolled up, in screen pixels.</summary>
  public float ScrollOffset { get; set; }

  /// <summary>The height of all rows and the divider in screen pixels.</summary>
  public float TotalHeight => (float)scaled(CellHeight * _entries.Count);

  /// <summary>The font a row's name is drawn in.</summary>
  internal CairoFont Font => _font;

  /// <summary>The width a trade's name may take, in screen pixels, with or without an
  /// insignia.</summary>
  internal int TextWidth => (int)(Bounds.InnerWidth - scaled(30));

  /// <summary>The asset of a trade's insignia: a 5 x 5 texture named by the trade's code, in the domain
  /// that names the trade.</summary>
  /// <param name="trade">A trade code.</param>
  /// <returns>The full path, <c>{domain}:textures/gui/diagram/insignia/trade/{name}.png</c>; the texture need not
  /// exist, and a trade without one is listed without a mark.</returns>
  public static AssetLocation InsigniaAsset(string trade) {
    AssetLocation code = DiagramCatalogue.TradeLocation(trade);
    return new(
      code.Domain,
      "textures/gui/diagram/insignia/trade/" + code.Path + ".png"
    );
  }

  /// <summary>Replaces the rows.</summary>
  /// <param name="entries">Trade codes, in row order.</param>
  public void SetEntries(IReadOnlyList<string> entries) {
    _entries = entries;
  }

  public override void RenderInteractiveElements(float deltaTime) {
    api.Render.PushScissor(Bounds, true);
    double cell = scaled(CellHeight);
    int hover = RowAt(api.Input.MouseX, api.Input.MouseY);
    for (int i = 0; i < _entries.Count; i++) {
      double y = Bounds.renderY + Top(i) - ScrollOffset;
      if (y + cell < Bounds.renderY || y > Bounds.renderY + Bounds.InnerHeight)
        continue;
      if (i == Selected || i == hover)
        api.Render.RenderRectangle(
          (float)Bounds.renderX,
          (float)y,
          60,
          (float)Bounds.InnerWidth,
          (float)cell,
          i == Selected
            ? ColorUtil.ToRgba(90, 255, 255, 255)
            : StationListPane.HoverColor
        );
      int insignia = Insignia(_entries[i]);
      if (insignia > 0) {
        double side = scaled(InsigniaSize);
        api.Render.Render2DTexturePremultipliedAlpha(
          insignia,
          Bounds.renderX + scaled(3),
          y + ((cell - side) / 2),
          side,
          side,
          100
        );
      }
      DrawText(
        DiagramCatalogue.TradeName(_entries[i]),
        Bounds.renderX + scaled(26),
        y,
        cell,
        TextWidth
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

  private double Top(int index) => scaled(CellHeight) * index;

  private int Insignia(string trade) {
    if (!_insignia.TryGetValue(trade, out int id)) {
      AssetLocation asset = InsigniaAsset(trade);
      id = api.Assets.Exists(asset) ? api.Render.GetOrLoadTexture(asset) : 0;
      _insignia[trade] = id;
    }
    return id;
  }

  private void DrawText(
    string text,
    double x,
    double y,
    double cell,
    int maxWidth
  ) {
    if (!_texts.TryGetValue(text, out LoadedTexture? texture)) {
      texture = DiagramInfoPane.TextTexture(api, text, _font, maxWidth);
      _texts[text] = texture;
    }
    api.Render.Render2DTexturePremultipliedAlpha(
      texture.TextureId,
      x,
      y + ((cell - texture.Height) / 2),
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

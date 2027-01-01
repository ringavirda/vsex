using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Crafting.DesignTable;

/// <summary>What a diagram makes at one place, as the info pane shows it.</summary>
/// <param name="Title">The station's name, or the hand grid's.</param>
/// <param name="Products">The tiles under the title; a tile holds the stacks it shows one at a time in turn.</param>
public sealed record DiagramMakesGroup(
  string Title,
  IReadOnlyList<IReadOnlyList<ItemStack>> Products
);

/// <summary>The design table's lower right pane: a diagram's description, then what it makes in tiles
/// five to a row. It scrolls as one; the owner feeds a scrollbar
/// from <see cref="TotalHeight"/> and <see cref="ScrollOffset"/>.</summary>
public sealed class DiagramInfoPane : GuiElement {
  /// <summary>Tiles in a row.</summary>
  public const int Columns = 5;

  /// <summary>The side of a product tile in GUI units, its gap included.</summary>
  public const int TileSize = 51;

  private const int Gap = 8;
  private const int LineHeight = 20;

  private readonly CairoFont _descFont = CairoFont.WhiteDetailText();
  private readonly CairoFont _labelFont = CairoFont.WhiteSmallText();
  private readonly List<LoadedTexture> _texts = [];
  private readonly DummySlot _slot = new();
  private readonly StackHover? _hover;

  private LoadedTexture? _description;
  private LoadedTexture? _label;
  private List<(LoadedTexture Title, DiagramMakesGroup Group)> _groups = [];
  private float _total;

  /// <param name="capi">The client api.</param>
  /// <param name="bounds">The pane's bounds, without its scrollbar.</param>
  /// <param name="hover">Shows the product under the mouse and opens its page on a click; null for none.</param>
  public DiagramInfoPane(
    ICoreClientAPI capi,
    ElementBounds bounds,
    StackHover? hover = null
  )
    : base(capi, bounds) {
    _hover = hover;
  }

  /// <summary>How far the content is scrolled up, in screen pixels.</summary>
  public float ScrollOffset { get; set; }

  /// <summary>The height of the content in screen pixels.</summary>
  public float TotalHeight => _total;

  internal string Label { get; private set; } = "";

  internal IEnumerable<DiagramMakesGroup> Groups =>
    _groups.Select(g => g.Group);

  /// <summary>Replaces the content and scrolls back to the top.</summary>
  /// <param name="description">The diagram's text, wrapped to the pane.</param>
  /// <param name="label">The line above the tiles, or the sentence that says nothing is made when
  /// <paramref name="groups"/> is empty; an empty text takes no room.</param>
  /// <param name="groups">What the diagram makes, one group per place.</param>
  public void SetContent(
    string description,
    string label,
    IReadOnlyList<DiagramMakesGroup> groups
  ) {
    foreach (LoadedTexture text in _texts)
      text.Dispose();
    _texts.Clear();
    int width = (int)Bounds.InnerWidth;
    _description = Make(description, _descFont, width);
    _label = Make(label, _labelFont, width);
    Label = label;
    _groups = [.. groups.Select(g => (Make(g.Title, _labelFont, width), g))];

    double height = _description.Height + scaled(Gap) + LabelHeight;
    foreach ((LoadedTexture title, DiagramMakesGroup group) in _groups)
      height +=
        scaled(Gap) + scaled(LineHeight) + (Rows(group) * scaled(TileSize));
    _total = (float)height;
    ScrollOffset = 0;
  }

  public override void RenderInteractiveElements(float deltaTime) {
    if (_description == null || _label == null)
      return;
    api.Render.PushScissor(Bounds, true);
    double x = Bounds.renderX;
    double y = Bounds.renderY - ScrollOffset;
    Draw(_description, x, y);
    y += _description.Height + scaled(Gap);
    Draw(_label, x, y);
    y += LabelHeight;

    bool inside = Bounds.PointInside(api.Input.MouseX, api.Input.MouseY);
    double tile = scaled(TileSize);
    double slot = scaled(GuiElementPassiveItemSlot.unscaledSlotSize);
    long turn = api.ElapsedMilliseconds / StationListPane.CycleMilliseconds;
    foreach ((LoadedTexture title, DiagramMakesGroup group) in _groups) {
      y += scaled(Gap);
      Draw(title, x, y);
      y += scaled(LineHeight);
      for (int i = 0; i < group.Products.Count; i++) {
        double tx = x + (i % Columns * tile);
        double ty = y + (i / Columns * tile);
        api.Render.RenderRectangle(
          (float)tx,
          (float)ty,
          60,
          (float)slot,
          (float)slot,
          ColorUtil.ToRgba(60, 255, 255, 255)
        );
        ItemStack shown = group.Products[i][
          (int)(turn % group.Products[i].Count)
        ];
        _slot.Itemstack = shown;
        SlotStack.Draw(
          api,
          _slot,
          tx,
          ty,
          slot,
          slot,
          100,
          (float)scaled(GuiElementPassiveItemSlot.unscaledItemSize),
          ColorUtil.WhiteArgb,
          deltaTime
        );
        if (inside)
          _hover?.Offer(shown, tx, ty, slot, slot, true);
      }
      y += Rows(group) * tile;
    }
    api.Render.PopScissor();
  }

  private double LabelHeight => Label.Length > 0 ? _label!.Height : 0;

  private static int Rows(DiagramMakesGroup group) =>
    (group.Products.Count + Columns - 1) / Columns;

  /// <summary>Text drawn on one line when it fits <paramref name="maxWidth"/> and wrapped to it
  /// when it does not. The wrapping overload alone breaks a line that is exactly as wide as the
  /// texture it was given, which is any line shorter than the width.</summary>
  /// <param name="api">The client api.</param>
  /// <param name="text">The text.</param>
  /// <param name="font">The font.</param>
  /// <param name="maxWidth">The widest the text may be, in screen pixels.</param>
  /// <returns>The texture; the caller disposes it.</returns>
  internal static LoadedTexture TextTexture(
    ICoreClientAPI api,
    string text,
    CairoFont font,
    int maxWidth
  ) =>
    font.GetTextExtents(text).Width < maxWidth && !text.Contains('\n')
      ? api.Gui.TextTexture.GenTextTexture(text, font)
      : api.Gui.TextTexture.GenTextTexture(text, font, maxWidth);

  private LoadedTexture Make(string text, CairoFont font, int width) {
    LoadedTexture texture = TextTexture(api, text, font, width);
    _texts.Add(texture);
    return texture;
  }

  private void Draw(LoadedTexture texture, double x, double y) =>
    api.Render.Render2DTexturePremultipliedAlpha(
      texture.TextureId,
      x,
      y,
      texture.Width,
      texture.Height,
      100
    );

  public override void Dispose() {
    foreach (LoadedTexture text in _texts)
      text.Dispose();
    _texts.Clear();
    base.Dispose();
  }
}

/// <summary>The design table's picture of a diagram: exlib's paper sheet with the type's drawing over it,
/// both 32 px textures scaled up unsmoothed to the bounds.</summary>
public sealed class DiagramPicturePane : GuiElement {
  private readonly Dictionary<string, int> _textures = [];
  private readonly StackHover? _hover;

  /// <param name="capi">The client api.</param>
  /// <param name="bounds">The square the picture fills.</param>
  /// <param name="hover">Shows the diagram while the mouse is on the picture; null for none.</param>
  public DiagramPicturePane(
    ICoreClientAPI capi,
    ElementBounds bounds,
    StackHover? hover = null
  )
    : base(capi, bounds) {
    _hover = hover;
  }

  /// <summary>The diagram drawn, or null for none.</summary>
  public ItemStack? Stack { get; set; }

  public override void RenderInteractiveElements(float deltaTime) {
    if (Stack?.Collectible is not { } diagram)
      return;
    string? type = diagram.Variant?["type"];
    if (type == null)
      return;
    Draw("exlib:textures/item/diagram/paper.png");
    Draw($"{diagram.Code.Domain}:textures/item/diagram/diag-{type}.png");
    _hover?.Offer(
      Stack,
      Bounds.renderX,
      Bounds.renderY,
      Bounds.OuterWidth,
      Bounds.OuterHeight
    );
  }

  private void Draw(string texture) {
    if (!_textures.TryGetValue(texture, out int id)) {
      id = api.Render.GetOrLoadTexture(new AssetLocation(texture));
      _textures[texture] = id;
    }
    api.Render.Render2DTexturePremultipliedAlpha(
      id,
      Bounds.renderX,
      Bounds.renderY,
      Bounds.OuterWidth,
      Bounds.OuterHeight,
      100
    );
  }
}

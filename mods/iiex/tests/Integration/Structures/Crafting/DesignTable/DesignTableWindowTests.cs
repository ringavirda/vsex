using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;
using ImageSurface = Cairo.ImageSurface;

namespace IronIndustryExpanded.Tests;

/// <summary>The drawing table's window composed and drawn offline: its three panes, their lists, and the
/// layout gate at two GUI scales.</summary>
[Collection(SharedIiex.Name)]
public class DesignTableWindowTests(SharedIiex shared) {
  private const string Canal = "molten-canal";

  /// <summary>Where the renders are written when set; the shared build output folder otherwise.</summary>
  private static string OutDir =>
    Environment.GetEnvironmentVariable("EXMOD_WINDOW_OUT")
    ?? Path.Combine(AppContext.BaseDirectory, "window-renders");

  private IWorldAccessor World => shared.World.World;

  private static string Lang(string locale) =>
    Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json");

  private sealed record Opened(
    WindowRig Rig,
    GuiDialogDesignTable Dialog,
    List<(int Packet, string Code)> Sent
  ) : IDisposable {
    public GuiComposer Composer => Dialog.SingleComposer;

    public void Dispose() => Rig.Dispose();
  }

  private Opened Open(float scale, string? saved, string locale = "en") {
    var sent = new List<(int, string)>();
    WindowRig rig = WindowTestRig.Open(
      World,
      scale,
      locale,
      (packet, data) => {
        if (data != null)
          sent.Add(
            (
              packet,
              Vintagestory.API.Util.SerializerUtil.Deserialize<string>(data)
            )
          );
      }
    );
    ICoreClientAPI capi = rig.Api;
    var dialog = new GuiDialogDesignTable(
      "Drawing Table",
      new DummyInventory(capi, 3),
      new BlockPos(0, 1, 0),
      capi,
      saved
    );
    return new Opened(rig, dialog, sent);
  }

  private static void Click(GuiElement element, double dx, double dy) {
    ElementBounds b = element.Bounds;
    var args = new MouseEvent((int)(b.absX + dx), (int)(b.absY + dy));
    element.OnMouseDownOnElement(null!, args);
  }

  // Fails when the list is filled from every diagram: choosing a trade lists the same rows as the
  // first one.
  [Fact]
  public void Choosing_a_trade_fills_the_list_with_its_diagrams() {
    using Opened open = Open(1f, null);
    var categories = (DiagramCategoryPane)open.Composer["categories"];
    var list = (StationListPane)open.Composer["list"];
    IReadOnlyList<string> entries = DiagramCatalogue.Entries(World);
    int casting = entries.ToList().IndexOf("casting");

    Click(categories, 10, (casting * DiagramCategoryPane.CellHeight) + 10);

    int expected = DiagramCatalogue.InTrade(World, "casting").Count;
    Assert.True(expected > 0);
    Assert.Equal(expected, list.Count);
    Assert.Equal(casting, categories.Selected);
    Assert.NotEqual(World.Items.Count(RecipeDiagram.IsDiagram), list.Count);
  }

  // Fails when the search box filters only the chosen trade: a name from another trade is not listed.
  // Fails when clearing the box leaves the matches: the trade's own list does not come back.
  [Fact]
  public void The_search_box_lists_matches_across_trades() {
    using Opened open = Open(1f, null);
    var categories = (DiagramCategoryPane)open.Composer["categories"];
    var list = (StationListPane)open.Composer["list"];
    var box = open.Composer.GetTextInput("search");
    int first = list.Count;

    box.SetValue("lathe");

    Assert.Equal(new DiagramSearch(World).Find("lathe").Count, list.Count);
    Assert.NotEqual(first, list.Count);
    Assert.Equal(-1, categories.Selected);

    box.SetValue("sole plate");

    Assert.True(list.Count >= 4);
    using (WindowFrame frame = open.Rig.Render(open.Dialog))
      Save(frame, "designtable-search-soleplate-en");

    box.SetValue("");

    Assert.Equal(first, list.Count);
    Assert.Equal(0, categories.Selected);
  }

  private static void Draw(Opened open) {
    var button = (GuiElementTextButton)open.Composer["draw"];
    var args = new MouseEvent(
      (int)(button.Bounds.absX + 5),
      (int)(button.Bounds.absY + 5),
      EnumMouseButton.Left,
      0
    );
    button.OnMouseDownOnElement(open.Rig.Api, args);
    button.OnMouseUpOnElement(open.Rig.Api, args);
  }

  // Fails when a trade chosen under a search leaves the words in the box, or its list on the matches (mutant: the
  // box not cleared in the trade's click).
  [Fact]
  public void Choosing_a_trade_ends_the_search() {
    using Opened open = Open(1f, null);
    var categories = (DiagramCategoryPane)open.Composer["categories"];
    var list = (StationListPane)open.Composer["list"];
    GuiElementTextInput box = open.Composer.GetTextInput("search");
    int casting = DiagramCatalogue.Entries(World).ToList().IndexOf("casting");
    box.SetValue("lathe");

    Click(categories, 10, (casting * DiagramCategoryPane.CellHeight) + 10);

    Assert.Equal("", box.GetText());
    Assert.Equal(casting, categories.Selected);
    Assert.Equal(DiagramCatalogue.InTrade(World, "casting").Count, list.Count);
  }

  // Fails when the right side keeps a diagram the search does not list (mutant: the choice left alone in
  // ListDiagrams).
  [Theory]
  [InlineData("lathe", true)]
  [InlineData("zzzz", false)]
  public void The_chosen_diagram_is_one_the_search_lists(
    string search,
    bool any
  ) {
    using Opened open = Open(1f, "iiex:diagram-" + Canal);

    open.Composer.GetTextInput("search").SetValue(search);
    Draw(open);

    Assert.Equal(
      any
        ? [new DiagramSearch(World).Find(search)[0].Code.ToShortString()]
        : [],
      open.Sent.Select(s => s.Code)
    );
  }

  // Fails when the window opens on the first trade: the saved canal diagram is not in the list.
  [Fact]
  public void The_window_opens_on_the_saved_diagram_in_its_trade() {
    using Opened open = Open(1f, "iiex:diagram-" + Canal);
    var categories = (DiagramCategoryPane)open.Composer["categories"];
    var list = (StationListPane)open.Composer["list"];
    Item canal = World.GetItem(new AssetLocation("iiex:diagram-" + Canal));
    IReadOnlyList<string> entries = DiagramCatalogue.Entries(World);

    Assert.Equal(
      DiagramTypes.Trade(World, canal),
      entries[categories.Selected]
    );
    Assert.True(list.Selected >= 0);
  }

  // Fails when Draw sends the first listed diagram instead of the chosen one.
  [Fact]
  public void Draw_sends_the_chosen_diagram() {
    using Opened open = Open(1f, "iiex:diagram-" + Canal);
    var button = (GuiElementTextButton)open.Composer["draw"];
    Item canal = World.GetItem(new AssetLocation("iiex:diagram-" + Canal));

    var args = new MouseEvent(
      (int)(button.Bounds.absX + 5),
      (int)(button.Bounds.absY + 5),
      EnumMouseButton.Left,
      0
    );
    button.OnMouseDownOnElement(open.Rig.Api, args);
    button.OnMouseUpOnElement(open.Rig.Api, args);

    Assert.Equal(
      [(GuiDialogDesignTable.PacketIdDraft, canal.Code.ToShortString())],
      open.Sent
    );
  }

  // Fails when a row is filled without the mouse over it, or the row under the mouse is not: the fill is on
  // the row below the pointer only, and none while the mouse is outside the pane.
  [Fact]
  public void The_row_under_the_mouse_is_filled_and_none_outside_the_pane() {
    using Opened open = Open(1f, null);
    var list = (StationListPane)open.Composer["list"];
    var categories = (DiagramCategoryPane)open.Composer["categories"];
    Assert.True(list.Count > 3);
    int row = list.Selected == 1 ? 2 : 1;
    double cell = GuiElement.scaled(StationListPane.CellHeight);
    double listX = list.Bounds.absX;
    double listY = list.Bounds.absY;

    IReadOnlyList<float> Frame(double x, double y) {
      WindowTestRig.MouseAt(open.Rig, x, y);
      return WindowTestRig.HoverFills(
        open.Rig,
        () => open.Rig.Render(open.Dialog).Dispose()
      );
    }

    Assert.Equal(
      [(float)(list.Bounds.renderY + (row * cell))],
      Frame(listX + 20, listY + (row * cell) + 5)
    );
    Assert.Empty(
      Frame(listX + list.Bounds.OuterWidth + 30, listY + (row * cell) + 5)
    );
    Assert.Empty(Frame(listX + 20, listY - 10));
    Assert.Empty(Frame(listX + 20, listY + list.Bounds.OuterHeight + 10));

    double catCell = GuiElement.scaled(DiagramCategoryPane.CellHeight);
    int other = categories.Selected == 1 ? 2 : 1;
    Assert.Equal(
      [(float)(categories.Bounds.renderY + (other * catCell))],
      Frame(
        categories.Bounds.absX + 20,
        categories.Bounds.absY + (other * catCell) + 5
      )
    );
    Assert.Empty(
      Frame(categories.Bounds.absX + 20, categories.Bounds.absY - 10)
    );

    WindowTestRig.MouseAt(open.Rig, listX + 20, listY + (row * cell) + 5);
    using WindowFrame frame = open.Rig.Render(open.Dialog);
    Save(frame, "designtable-hover");
  }

  // Fails when the search field is lower than a line of its text, which cuts the tails of p and y (mutant: 22 high).
  [Theory]
  [InlineData(1f)]
  [InlineData(1.5f)]
  public void The_search_field_holds_a_whole_line(float scale) {
    using Opened open = Open(scale, null);
    GuiElementTextInput box = open.Composer.GetTextInput("search");

    double line = box.Font.GetFontExtents().Height;
    Assert.True(
      box.Bounds.InnerHeight >= line,
      $"{box.Bounds.InnerHeight} high for a line of {line}"
    );
  }

  // Fails when a product is drawn past its slot over the next one (mutant: no scissor in SlotStack).
  [Theory]
  [InlineData(1f)]
  [InlineData(1.5f)]
  public void A_product_is_cut_at_its_slot(float scale) {
    using Opened open = Open(scale, "iiex:diagram-" + Canal);
    using WindowFrame frame = open.Rig.Render(open.Composer);
    double slot = GuiElement.scaled(48);

    open.Rig.Api.Render.Received()
      .PushScissor(
        Arg.Is<ElementBounds>(b =>
          Math.Abs(b.OuterWidth - slot) < 1
          && Math.Abs(b.OuterHeight - slot) < 1
          && b.renderX >= open.Composer["info"].Bounds.renderX - 1
        ),
        true
      );
  }

  // Fails when a list or the trade column is drawn without its sunk border, or its border is cut close to
  // the rows: each inset reaches 3 units past its pane on every side.
  [Fact]
  public void The_lists_sit_in_a_border() {
    using Opened open = Open(1f, null);
    IReadOnlyList<ElementBounds> insets = WindowTestRig.Insets(open.Composer);
    double edge = GuiElement.scaled(3) - 0.5;

    foreach (string key in new[] { "categories", "list" }) {
      ElementBounds pane = open.Composer[key].Bounds;
      Assert.Contains(
        insets,
        i =>
          i.absX <= pane.absX - edge
          && i.absY <= pane.absY - edge
          && i.absX + i.OuterWidth >= pane.absX + pane.OuterWidth + edge
          && i.absY + i.OuterHeight >= pane.absY + pane.OuterHeight + edge
      );
    }
  }

  // Fails when the search field is narrower than the columns, a border is not flush with its scrollbar, the
  // columns differ in height, or the field stands closer than 4 units over them (mutation: the field 418 wide).
  [Theory]
  [InlineData(1f)]
  [InlineData(1.5f)]
  public void The_search_field_and_the_columns_share_their_edges(float scale) {
    using Opened open = Open(scale, "iiex:diagram-" + Canal);
    ElementBounds search = open.Composer["search"].Bounds;
    var trades = WindowTestRig.Box(
      open.Composer,
      "categories",
      "categoryscroll"
    );
    var diagrams = WindowTestRig.Box(open.Composer, "list", "listscroll");
    ElementBounds info = open.Composer["infoscroll"].Bounds;

    Assert.Equal(trades.Left, search.absX, 2);
    Assert.Equal(diagrams.Right, search.absX + search.OuterWidth, 2);
    Assert.Equal(trades.Top, diagrams.Top, 2);
    Assert.Equal(trades.Bottom, diagrams.Bottom, 2);
    Assert.Equal(diagrams.Bottom, info.absY + info.OuterHeight, 2);
    Assert.Equal(
      GuiElement.scaled(4),
      trades.Top - (search.absY + search.OuterHeight),
      2
    );
    Assert.True(trades.Right < diagrams.Left);
    if (scale > 1f)
      return;
    using WindowFrame frame = open.Rig.Render(open.Dialog);
    Save(frame, "designtable-aligned");
  }

  // Fails when a tile, the picture or a row hovers nothing, when the hover stays once the mouse is off it, or
  // when a tile opens no page (mutation: Offer returning false).
  [Fact]
  public void The_tiles_the_picture_and_the_rows_hover_their_stacks() {
    using Opened open = Open(1f, "iiex:diagram-" + Canal);
    Item canal = World.GetItem(new AssetLocation("iiex:diagram-" + Canal));
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(open.Rig, open.Dialog);
    ElementBounds info = open.Composer["info"].Bounds;
    var list = (StationListPane)open.Composer["list"];
    WindowDraw tile;
    using (WindowFrame frame = open.Rig.Render(open.Dialog))
      tile = frame.Draws.First(d =>
        d.Kind == "stack"
        && d.X >= info.renderX - frame.OriginX
        && d.Y >= info.renderY - frame.OriginY
      );
    ElementBounds dialog = open.Composer.Bounds;

    mouse.Move(
      dialog.renderX + tile.X + (tile.Width / 2),
      dialog.renderY + tile.Y + (tile.Height / 2)
    );
    string made = mouse.Hovered!.Collectible.Code.Path;
    Assert.StartsWith("molten-canal", made);
    mouse.Click();
    Assert.Contains(made, Assert.Single(mouse.Pages));

    mouse.Move(info.absX + info.OuterWidth - 2, info.absY + 2);
    Assert.Null(mouse.Hovered);

    mouse.Move(open.Composer["picture"].Bounds);
    Assert.Equal(canal.Code, mouse.Hovered!.Collectible.Code);

    int row = list.Selected == 0 ? 1 : 0;
    mouse.Move(
      list.Bounds.absX + 50,
      list.Bounds.absY
        + (row * GuiElement.scaled(StationListPane.CellHeight))
        + 5
    );
    Assert.NotNull(mouse.Hovered);
    Assert.NotEqual(canal.Code, mouse.Hovered.Collectible.Code);
    mouse.Click();
    Assert.Equal(row, list.Selected);
    Assert.Single(mouse.Pages);

    open.Dialog.OnGuiClosed();
    Assert.Null(mouse.Slots.CurrentHoveredSlot);
  }

  // Fails when a label or pane is laid out past its box or onto a sibling at either scale.
  [Theory]
  [InlineData(1f, null, "en")]
  [InlineData(1.5f, null, "en")]
  [InlineData(1f, "iiex:diagram-" + Canal, "en")]
  [InlineData(1.5f, "iiex:diagram-" + Canal, "en")]
  [InlineData(1f, "iiex:diagram-furnace-hollowfire-flue", "en")]
  [InlineData(1f, "iiex:diagram-furnace-hollowfire-flue", "ru")]
  [InlineData(1f, "iiex:diagram-furnace-hollowfire-flue", "uk")]
  [InlineData(1f, "iiex:diagram-" + Canal, "ru")]
  [InlineData(1f, "iiex:diagram-" + Canal, "uk")]
  public void The_window_lays_out_without_findings(
    float scale,
    string? saved,
    string locale
  ) {
    using Opened open = Open(scale, saved, locale);

    Assert.Empty(WindowLayout.Check(open.Composer));

    using WindowFrame frame = open.Rig.Render(open.Dialog);
    Save(
      frame,
      $"designtable-{scale:0.0}-{(saved == null ? "empty" : "canal")}-{locale}"
    );
  }

  // Fails when a refit's diagram is said to make nothing or to stay at a bench, or its machine is not shown, or shown
  // once a side (mutants: the refit group dropped from the pane; the bench's line kept for a refit).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void A_refits_diagram_shows_the_machine_it_is_for(string locale) {
    using Opened open = Open(
      1f,
      "iiex:diagram-furnace-hollowfire-flue",
      locale
    );
    var pane = (DiagramInfoPane)open.Composer["info"];

    DiagramMakesGroup group = Assert.Single(pane.Groups);
    Assert.Equal(
      Vintagestory.API.Config.Lang.Get("iiex:designtable-refits"),
      group.Title
    );
    Assert.Equal(
      "iiex:furnace-hollowfire-n",
      Assert.Single(Assert.Single(group.Products)).Collectible.Code.ToString()
    );
    Assert.Equal("", pane.Label);
    Assert.Equal(
      Vintagestory.API.Config.Lang.Get("iiex:designtable-kept-refit"),
      open.Composer.GetDynamicText("diagfate").GetText()
    );
    using LoadedTexture title = DiagramInfoPane.TextTexture(
      open.Rig.Api,
      group.Title,
      CairoFont.WhiteSmallText(),
      (int)pane.Bounds.InnerWidth
    );
    Assert.True(title.Height <= ElementBounds.scaled(20), group.Title);

    using WindowFrame frame = open.Rig.Render(open.Dialog);
    Save(frame, $"designtable-1.0-refit-{locale}");
  }

  // Fails when a shipped diagram's name, fate or a neighbour of them is laid out past its box or onto
  // another: a long name runs into the text below it.
  [Theory]
  [InlineData(1f, "en")]
  [InlineData(1.5f, "en")]
  [InlineData(1f, "ru")]
  [InlineData(1.5f, "ru")]
  [InlineData(1f, "uk")]
  [InlineData(1.5f, "uk")]
  public void Every_shipped_diagram_lays_out_without_findings(
    float scale,
    string locale
  ) {
    using Opened open = Open(scale, null, locale);
    var categories = (DiagramCategoryPane)open.Composer["categories"];
    var list = (StationListPane)open.Composer["list"];
    IReadOnlyList<string> trades = DiagramCatalogue.Entries(World);
    var seen = new HashSet<string>();
    var findings = new List<string>();

    for (int t = 0; t < trades.Count; t++) {
      Click(
        categories,
        10,
        (t * ElementBounds.scaled(DiagramCategoryPane.CellHeight)) + 10
      );
      IReadOnlyList<Item> diagrams = DiagramCatalogue.InTrade(World, trades[t]);
      for (int row = 0; row < diagrams.Count; row++) {
        list.ScrollOffset = (float)(
          row * ElementBounds.scaled(StationListPane.CellHeight)
        );
        Click(list, 50, 5);
        Assert.Equal(row, list.Selected);
        if (!Shipped(diagrams[row]))
          continue;
        seen.Add(diagrams[row].Code.Path);
        findings.AddRange(
          WindowLayout
            .Check(open.Composer)
            .Select(f => $"{diagrams[row].Code.Path}: {f}")
        );
      }
    }

    Assert.Equal(
      World.Items.Count(i => RecipeDiagram.IsDiagram(i) && Shipped(i)),
      seen.Count
    );
    Assert.True(findings.Count == 0, string.Join(" | ", findings));
  }

  private static bool Shipped(Item diagram) =>
    !IiexReleases.LaterCodes.Any(w => WildcardUtil.Match(w, diagram.Code.Path));

  // Fails when the window is not composed again after the move: the name is drawn in a two-line texture.
  // Fails when a short name leaves the info pane where a long one put it.
  [Fact]
  public void A_long_name_moves_what_stands_below_and_a_short_one_moves_it_back() {
    using Opened open = Open(1f, "iiex:diagram-furnace-twintubblower", "uk");
    ElementBounds name = open.Composer["diagname"].Bounds;
    ElementBounds info = open.Composer["info"].Bounds;
    var list = (StationListPane)open.Composer["list"];

    var texture = (LoadedTexture)
      typeof(GuiElementDynamicText)
        .GetField(
          "textTexture",
          BindingFlags.Instance | BindingFlags.NonPublic
        )!
        .GetValue(open.Composer["diagname"])!;
    Assert.Equal((int)name.InnerHeight, texture.Height);
    Assert.True(name.fixedHeight > 44);
    Assert.True(info.fixedY > 282);
    Assert.Equal(449, info.fixedY + info.fixedHeight);

    open.Composer.GetTextInput("search").SetValue("Креслення опок");
    Click(list, 50, 5);

    Assert.Equal(44, name.fixedHeight);
    Assert.Equal(282, info.fixedY);
  }

  private static void Save(WindowFrame frame, string name) {
    Directory.CreateDirectory(OutDir);
    frame.Save(Path.Combine(OutDir, name + ".png"));
    File.WriteAllText(
      Path.Combine(OutDir, name + ".json"),
      JsonSerializer.Serialize(
        new {
          frame.OriginX,
          frame.OriginY,
          frame.Draws,
        }
      )
    );
  }

  // Fails when a trade name wraps to more lines than a row holds: it is drawn over the row above.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_trade_name_fits_its_row(string locale) {
    using Opened open = Open(1f, null, locale);
    var pane = (DiagramCategoryPane)open.Composer["categories"];
    double row = ElementBounds.scaled(DiagramCategoryPane.CellHeight);

    foreach (string trade in DiagramCatalogue.Entries(World)) {
      string name = Vintagestory.API.Config.Lang.Get(
        "iiex:diagramtrade-" + trade
      );
      using LoadedTexture texture = DiagramInfoPane.TextTexture(
        open.Rig.Api,
        name,
        pane.Font,
        pane.TextWidth
      );
      Assert.True(
        texture.Height <= row,
        $"{locale} \"{name}\" is {texture.Height} tall in a {row} row"
      );
    }
  }

  private static IEnumerable<WindowDraw> Insignia(
    WindowFrame frame,
    DiagramCategoryPane pane
  ) =>
    frame.Draws.Where(d =>
      d.Kind == "texture"
      && Math.Abs(
        d.X - (pane.Bounds.renderX - frame.OriginX + ElementBounds.scaled(3))
      ) < 0.01
      && Math.Abs(
        d.Width - (ElementBounds.scaled(DiagramCategoryPane.InsigniaSize))
      ) < 0.01
    );

  // Fails when the pane draws no insignia, one for only the selected row, or one outside its row, or the search state drops them:
  // no trade is selected and the marks go with the highlight.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Every_trade_row_draws_its_insignia(bool searching) {
    using Opened open = Open(1f, null);
    var pane = (DiagramCategoryPane)open.Composer["categories"];
    if (searching)
      open.Composer.GetTextInput("search").SetValue("lathe");
    double row = ElementBounds.scaled(DiagramCategoryPane.CellHeight);
    double side = ElementBounds.scaled(DiagramCategoryPane.InsigniaSize);

    using WindowFrame frame = open.Rig.Render(open.Dialog);
    List<WindowDraw> marks = Insignia(frame, pane).OrderBy(d => d.Y).ToList();

    if (searching)
      Save(frame, "designtable-1.0-search-en");

    Assert.Equal(searching ? -1 : 0, pane.Selected);
    Assert.Equal(DiagramCatalogue.Entries(World).Count, marks.Count);
    double top = pane.Bounds.renderY - frame.OriginY;
    for (int i = 0; i < marks.Count; i++) {
      Assert.Equal(side, marks[i].Height, 0.01);
      Assert.Equal(top + (i * row) + ((row - side) / 2), marks[i].Y, 0.01);
    }
  }

  // Fails when a trade without a texture draws a box, or its name leaves the column of the other names.
  [Fact]
  public void A_trade_without_an_insignia_leaves_the_icon_place_empty() {
    using Opened open = Open(1f, null);
    var pane = (DiagramCategoryPane)open.Composer["categories"];
    pane.SetEntries(["furnaces", "guildhall"]);
    double inner = pane.Bounds.InnerWidth;

    using WindowFrame frame = open.Rig.Render(open.Dialog);
    double left = pane.Bounds.renderX - frame.OriginX;
    var texts = frame
      .Draws.Where(d =>
        d.Kind == "texture"
        && d.Y >= pane.Bounds.renderY - frame.OriginY
        && d.X >= left + ElementBounds.scaled(5)
        && d.X < left + ElementBounds.scaled(30)
        && d.Width != ElementBounds.scaled(DiagramCategoryPane.InsigniaSize)
      )
      .OrderBy(d => d.Y)
      .ToList();

    Assert.Single(Insignia(frame, pane));
    Assert.Equal(2, texts.Count);
    Assert.Equal(left + ElementBounds.scaled(26), texts[0].X, 0.01);
    Assert.Equal(left + ElementBounds.scaled(26), texts[1].X, 0.01);
    Assert.Equal((int)(inner - ElementBounds.scaled(30)), pane.TextWidth);
  }

  // Fails when a trade's texture is missing or is not 5 x 5: the row shows no mark or a stretched one.
  [Fact]
  public void Every_trade_has_a_shipped_5x5_insignia() {
    foreach (string trade in DiagramTypes.TradeCodes) {
      string file = WindowTestRig.InsigniaFile(trade);
      Assert.True(File.Exists(file), $"{trade} has no {file}");
      byte[] head = File.ReadAllBytes(file).Take(24).ToArray();
      int width =
        (head[16] << 24) | (head[17] << 16) | (head[18] << 8) | head[19];
      int height =
        (head[20] << 24) | (head[21] << 16) | (head[22] << 8) | head[23];
      Assert.True(width == 5 && height == 5, $"{trade} is {width} x {height}");
    }
  }

  // Fails when another mod's insignia is sought in iiex's folder: its row in the column has no mark.
  [Fact]
  public void Another_mods_trade_draws_the_insignia_of_its_own_domain() {
    using Opened open = Open(1f, null);
    open.Rig.LoadLang(
      "bbm",
      Path.Combine(RepoPaths.Assets("bbm"), "lang", "en.json")
    );
    var pane = (DiagramCategoryPane)open.Composer["categories"];
    pane.SetEntries([.. DiagramTypes.TradeCodes, "bbm:blowing"]);
    pane.Selected = DiagramTypes.TradeCodes.Count;

    using WindowFrame frame = open.Rig.Render(open.Dialog);
    Save(frame, "designtable-1.0-blowing-en");

    Assert.Equal(
      DiagramTypes.TradeCodes.Count + 1,
      Insignia(frame, pane).Count()
    );
  }

  // Fails when forming, machine tools or benches is given the file of a system mark: it would read as that system.
  [Fact]
  public void The_three_new_trade_marks_differ_from_every_other_insignia() {
    string folder = Path.GetDirectoryName(
      Path.GetDirectoryName(WindowTestRig.InsigniaFile("x"))
    )!;
    var others = DiagramTypes
      .SystemCodes.Select(s =>
        File.ReadAllBytes(Path.Combine(folder, s + ".png"))
      )
      .ToList();
    foreach (string trade in new[] { "forming", "machinetools", "benches" }) {
      byte[] mine = File.ReadAllBytes(WindowTestRig.InsigniaFile(trade));
      Assert.DoesNotContain(others, o => o.SequenceEqual(mine));
    }
  }

  // Fails when a diagram name takes more than two lines of the list's text column, or two lines stand taller than a row.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_diagram_row_fits_the_list(string locale) {
    using Opened open = Open(1f, null, locale);
    var pane = (StationListPane)open.Composer["list"];
    var text = new TextDrawUtil();
    var wrapped = new List<string>();

    foreach (string trade in DiagramCatalogue.Entries(World))
      foreach (Item diagram in DiagramCatalogue.InTrade(World, trade)) {
        string row = StationListPane.RowText(new ItemStack(diagram));
        int lines = text.Lineize(pane.Font, row, pane.TextWidth).Length;
        if (
          lines > 2
          || lines * pane.Font.GetFontExtents().Height
            > GuiElement.scaled(StationListPane.CellHeight)
        )
          wrapped.Add(
            $"{trade}: {row} ({pane.Font.GetTextExtents(row).Width:0} of {pane.TextWidth:0})"
          );
      }

    Assert.Empty(wrapped);
  }

  // Fails when one trade name or the search hint is missing in a locale: the column would print its key.
  [Fact]
  public void Every_trade_has_its_name_in_every_locale() {
    foreach (string locale in new[] { "en", "ru", "uk" }) {
      using JsonDocument doc = JsonDocument.Parse(
        File.ReadAllText(Lang(locale))
      );
      foreach (string code in DiagramTypes.TradeCodes)
        Assert.True(
          doc.RootElement.TryGetProperty("diagramtrade-" + code, out _),
          $"{locale} lacks diagramtrade-{code}"
        );
      Assert.True(
        doc.RootElement.TryGetProperty("designtable-search", out _),
        $"{locale} lacks designtable-search"
      );
    }
  }

  // Fails when a diagram that only lays a station in a pit is said to make nothing (mutant: Lays left out of the pane).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void A_pits_diagram_shows_the_station_it_lays(string locale) {
    using Opened open = Open(1f, "iiex:diagram-molten-sandbed", locale);
    var pane = (DiagramInfoPane)open.Composer["info"];

    DiagramMakesGroup group = Assert.Single(pane.Groups);
    Assert.Equal(
      Vintagestory.API.Config.Lang.Get("iiex:designtable-lays"),
      group.Title
    );
    Assert.Equal(
      "iiex:casting-sandbed-n",
      Assert.Single(Assert.Single(group.Products)).Collectible.Code.ToString()
    );
    Assert.Equal("", pane.Label);
    Assert.Equal(
      Vintagestory.API.Config.Lang.Get("iiex:designtable-kept-lay"),
      open.Composer.GetDynamicText("diagfate").GetText()
    );
    Assert.Empty(WindowLayout.Check(open.Composer));
  }

  // Fails when a diagram that only a machine tool cuts to is said to make nothing (mutant: Cuts left out of the pane).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void A_rolls_diagram_shows_what_the_lathe_turns(string locale) {
    using Opened open = Open(1f, "iiex:diagram-item-rollersflat-top", locale);
    var pane = (DiagramInfoPane)open.Composer["info"];

    DiagramMakesGroup group = Assert.Single(pane.Groups);
    Block lathe = World.Blocks.First(b =>
      b?.Code?.ToString().StartsWith("iiex:forming-lathe") == true
    );
    Assert.Equal(new ItemStack(lathe).GetName(), group.Title);
    Assert.Equal(
      "iiex:roll-flat-top",
      Assert.Single(Assert.Single(group.Products)).Collectible.Code.ToString()
    );
    Assert.Equal("", pane.Label);
    Assert.Equal(
      Vintagestory.API.Config.Lang.Get("iiex:designtable-kept-cut"),
      open.Composer.GetDynamicText("diagfate").GetText()
    );
    Assert.Empty(WindowLayout.Check(open.Composer));
  }

  // Fails when a diagram of the running release has no use the table can name (mutant: Lays answers an empty list).
  [Fact]
  public void Every_diagram_names_a_use() {
    using Opened open = Open(1f, null);
    Item[] idle =
    [
      .. World
        .Items.Where(RecipeDiagram.IsDiagram)
        .Where(d =>
          !ExReleases.WithheldCodes.Contains(d.Code.ToString())
          && DiagramCatalogue.Uses(World, d).Count == 0
          && DiagramCatalogue.Lays(World, d).Count == 0
          && DiagramCatalogue.Cuts(World, d).Count == 0
          && ExRefit.MachinesFor(open.Rig.Api, d.Code.ToString()).Count == 0
        ),
    ];

    Assert.True(idle.Length == 0, string.Join(", ", idle.Select(d => d.Code)));
  }
}

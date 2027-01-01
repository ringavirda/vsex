using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib;
using ExpandedLib.Bills;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The order ledger's window composed and drawn offline: what the slot makes, the controls under the
/// list, the order list, the pane that scrolls its rows, and the reads of the bill engine.</summary>
[Collection(SharedIiex.Name)]
public partial class LedgerWindowTests(SharedIiex shared) {
  private const string Canal = "iiex:diagram-molten-canal";
  private const string Bearing = "iiex:diagram-bearing-plain";

  private static string OutDir =>
    Environment.GetEnvironmentVariable("EXMOD_WINDOW_OUT")
    ?? Path.Combine(AppContext.BaseDirectory, "window-renders");

  private IWorldAccessor World => shared.World.World;

  private ItemStack Stack(string code) =>
    new(World.GetItem(new AssetLocation(code)));

  private ItemStack BearingProduct() =>
    DiagramCatalogue
      .Uses(World, World.GetItem(new AssetLocation(Bearing)))
      .SelectMany(u => u.Products)
      .Single(row => StationListPane.RowText(row[0]) == "Plain bearing")
      .Single();

  private sealed record Opened(
    WindowRig Rig,
    GuiDialogLedger Dialog,
    BlockEntityLedger Ledger,
    HeldJobs Jobs,
    LedgerBills Bills
  ) : IDisposable {
    public GuiComposer Composer => Dialog.SingleComposer;

    public StationListPane List => (StationListPane)Composer["makes"];

    public void Put(ItemStack? stack) {
      ItemSlot slot = Ledger.Inventory[BlockEntityLedger.InputSlot];
      slot.Itemstack = stack;
      slot.MarkDirty();
    }

    public void Press(string key) {
      var button = (GuiElementTextButton)Composer[key];
      var args = new MouseEvent(
        (int)(button.Bounds.absX + 5),
        (int)(button.Bounds.absY + 5),
        EnumMouseButton.Left,
        0
      );
      button.OnMouseDownOnElement(Rig.Api, args);
      button.OnMouseUpOnElement(Rig.Api, args);
    }

    public void Dispose() {
      Dialog.Dispose();
      Rig.Dispose();
    }
  }

  private Opened Open(
    float scale = 1f,
    string locale = "en",
    string? input = null,
    bool deferred = false,
    int tab = GuiDialogLedger.BillTab,
    BlockEntityLedger? ledger = null,
    Action<int, byte[]>? onPacket = null,
    string uid = "ann",
    bool owner = true
  ) {
    WindowRig rig = WindowTestRig.Open(World, scale, locale, onPacket);
    rig.Api.Side.Returns(EnumAppSide.Client);
    rig.Api.World.Player.PlayerUID.Returns(uid);
    if (!owner)
      ((ICoreAPI)rig.Api)
        .World.Claims.TestAccess(
          Arg.Any<IPlayer>(),
          Arg.Any<BlockPos>(),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(EnumWorldAccessResponse.LandClaimed);
    ledger ??= new BlockEntityLedger { Pos = new BlockPos(0, 1, 0) };
    ledger.Api = rig.Api;
    var jobs = new HeldJobs { Deferred = deferred };
    ledger.Inventory.LateInitialize("ledger-test", rig.Api);
    if (input != null)
      ledger.Inventory[BlockEntityLedger.InputSlot].Itemstack = Stack(input);
    LedgerBills bills = jobs.Bills(rig);
    var dialog = new GuiDialogLedger(
      Say("ledger-title"),
      ledger,
      rig.Api,
      bills
    );
    var opened = new Opened(rig, dialog, ledger, jobs, bills);
    if (tab != GuiDialogLedger.BillTab)
      Tab(opened, tab);
    return opened;
  }

  private static void Tab(Opened open, int tab) =>
    open.Composer.GetHorizontalTabs("tabs").SetValue(tab, true);

  private static string Say(string key) =>
    Vintagestory.API.Config.Lang.Get("iiex:" + key);

  #region Makes

  // Fails when the list drops a layout of the diagram, lists a layout twice, or selects no row.
  [Fact]
  public void The_plain_bearing_diagram_lists_its_three_layouts_of_one_product_each() {
    using Opened open = Open(input: Bearing);

    Assert.Equal(
      ["Bearing block pattern", "Brass bush blank pattern", "Plain bearing"],
      open.Dialog.Makes.Select(row => StationListPane.RowText(row[0]))
    );
    Assert.All(open.Dialog.Makes, row => Assert.Single(row));
    Assert.Equal(0, open.List.Selected);
    Assert.Same(open.Dialog.Makes[0][0], open.Dialog.Product);
  }

  // Fails when a row holds one product of a layout instead of the layout's products: the canal is sixty-four rows.
  [Fact]
  public void A_row_is_a_layout_and_the_variant_button_cycles_its_products() {
    using Opened open = Open(input: Canal);
    int rows = DiagramCatalogue
      .Uses(World, World.GetItem(new AssetLocation(Canal)))
      .Sum(u => u.Products.Count);
    IReadOnlyList<ItemStack> layout = open.Dialog.Makes[0];

    Assert.Equal(rows, open.List.Count);
    Assert.True(layout.Count > 1);
    var variant = (GuiElementTextButton)open.Composer["variant"];
    Assert.True(variant.Visible);
    Assert.Same(layout[0], open.Dialog.Product);

    open.Press("variant");
    Assert.Same(layout[1], open.Dialog.Product);

    for (int i = 1; i < layout.Count; i++)
      open.Press("variant");
    Assert.Same(layout[0], open.Dialog.Product);
  }

  // Fails when the variant button shows on a row with one product: it cycles nothing.
  [Fact]
  public void A_row_with_one_product_has_no_variant_button() {
    using Opened open = Open(input: Bearing);

    Assert.False(((GuiElementTextButton)open.Composer["variant"]).Visible);
  }

  // Fails when the count goes under 1 or over 999.
  [Fact]
  public void The_count_stays_within_one_and_999() {
    using Opened open = Open(input: Bearing);

    open.Press("less");
    Assert.Equal(1, open.Dialog.Count);
    for (int i = 0; i < 1005; i++)
      open.Press("more");
    Assert.Equal(999, open.Dialog.Count);
    Assert.Equal("999", open.Composer.GetDynamicText("count").Text);
    open.Press("less");
    Assert.Equal(998, open.Dialog.Count);
  }

  // Fails when the list is read once at opening: a diagram put in later lists nothing, and one taken out stays.
  [Fact]
  public void Changing_the_slot_refills_the_list() {
    using Opened open = Open();
    Assert.Equal(0, open.List.Count);
    Assert.Equal(
      Say("ledger-input-empty"),
      open.Composer.GetDynamicText("inputname").Text
    );

    open.Put(Stack(Canal));
    Assert.True(open.List.Count > 1);

    open.Put(Stack(Bearing));
    Assert.Equal(3, open.List.Count);
    Assert.Equal(
      Stack(Bearing).GetName(),
      open.Composer.GetDynamicText("inputname").Text
    );

    open.Put(null);
    Assert.Equal(0, open.List.Count);
    Assert.Null(open.Dialog.Product);
    Assert.False(((GuiElementTextButton)open.Composer["more"]).Visible);
    Assert.Equal("", open.Composer.GetDynamicText("count").Text);
  }

  // Fails when an item nothing makes lists itself or says nothing, or an empty slot says that line too.
  [Fact]
  public void An_item_nothing_makes_says_so() {
    using Opened open = Open(input: "game:ingot-iron");
    Assert.Equal(0, open.List.Count);
    Assert.Equal(Say("ledger-makes-none"), open.Dialog.MakesEmpty);

    open.Put(null);
    Assert.Equal("", open.Dialog.MakesEmpty);
  }

  // Fails when an item the engine makes is not listed, or is listed before the engine has answered, or the
  // window is blank while the answer is worked out.
  [Fact]
  public void An_item_the_engine_makes_lists_itself_once_read() {
    using Opened open = Open(deferred: true);
    ItemStack product = BearingProduct();

    open.Put(new ItemStack(product.Collectible));
    Assert.Equal(0, open.List.Count);
    Assert.Equal(Say("ledger-reading"), open.Dialog.MakesEmpty);

    open.Jobs.Drain();

    Assert.Equal(1, open.List.Count);
    Assert.Equal(
      product.Collectible.Code,
      open.Dialog.Product!.Collectible.Code
    );
  }

  #endregion

  #region Layout

  // Fails when a label or pane is laid out past its box or onto a sibling on either tab, at either scale.
  [Theory]
  [InlineData(1f, "en", 0)]
  [InlineData(1.5f, "en", 0)]
  [InlineData(1f, "ru", 0)]
  [InlineData(1f, "uk", 0)]
  [InlineData(1f, "en", 1)]
  [InlineData(1.5f, "en", 1)]
  [InlineData(1f, "ru", 1)]
  [InlineData(1f, "uk", 1)]
  public void The_window_lays_out_without_findings(
    float scale,
    string locale,
    int tab
  ) {
    using Opened open = Open(scale, locale, Canal, tab: tab);

    Assert.Empty(WindowLayout.Check(open.Composer));

    using WindowFrame frame = open.Rig.Render(open.Dialog, 40);
    Save(
      frame,
      $"ledger-{scale:0.0}-{(tab == 0 ? "bill" : "orders")}-{locale}"
    );
  }

  // Fails when a list's border is not flush with its scrollbar, or the bill's columns do not end where the title
  // and note fields do (mutation: the title field 496 wide).
  [Theory]
  [InlineData(1f)]
  [InlineData(1.5f)]
  public void The_lists_and_the_fields_share_their_edges(float scale) {
    using Opened open = Open(scale, input: Canal);
    var heads = WindowTestRig.Box(open.Composer, "heads", "headsscroll");
    var bill = WindowTestRig.Box(open.Composer, "bill", "billscroll");
    WindowTestRig.Box(open.Composer, "makes", "makesscroll");
    foreach (string key in new[] { "title", "note" }) {
      ElementBounds field = open.Composer[key].Bounds;
      Assert.Equal(heads.Left, field.absX, 2);
      Assert.Equal(heads.Right, field.absX + field.OuterWidth, 2);
    }
    Assert.Equal(heads.Left, bill.Left, 2);
    Assert.Equal(heads.Right, bill.Right, 2);

    Tab(open, GuiDialogLedger.OrdersTab);
    var orders = WindowTestRig.Box(open.Composer, "orders", "ordersscroll");
    var order = WindowTestRig.Box(open.Composer, "order", "orderscroll");
    Assert.Equal(orders.Bottom, order.Bottom, 2);
  }

  // Fails when a ledger row hovers nothing, or its button does, or a click on the row opens a page (mutation:
  // the zone test dropped from the row's Offer).
  [Fact]
  public void A_bill_row_hovers_its_stack_and_its_button_none() {
    using Desk desk = Sit();
    AddBearings(desk, 2);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(
      desk.Open.Rig,
      desk.Open.Dialog
    );
    LedgerRowsPane heads = Rows(desk, "heads");
    double y = heads.Bounds.absY + heads.RowTop(0) + 5;

    mouse.Move(heads.Bounds.absX + 100, y);
    Assert.Equal(
      heads.Rows[0].Stacks[0].Collectible.Code,
      mouse.Hovered!.Collectible.Code
    );
    mouse.Click();
    Assert.Empty(mouse.Pages);

    mouse.Move(heads.Bounds.absX + heads.Rows[0].Zones![0].X + 5, y);
    Assert.Null(mouse.Hovered);

    mouse.Move(heads.Bounds.absX + 100, y);
    Assert.NotNull(mouse.Hovered);
    desk.Open.Dialog.OnGuiClosed();
    Assert.Null(mouse.Slots.CurrentHoveredSlot);
  }

  // Fails when a state of the window draws nothing where its list is, or an empty slot's list says something.
  [Theory]
  [InlineData("empty")]
  [InlineData("none")]
  [InlineData("reading")]
  [InlineData("bearing")]
  [InlineData("canal")]
  [InlineData("orders")]
  public void Every_state_draws_something_in_its_list(string state) {
    using Opened open = Open(deferred: state == "reading");
    switch (state) {
      case "none":
        open.Put(Stack("game:ingot-iron"));
        break;
      case "reading":
        open.Put(new ItemStack(BearingProduct().Collectible));
        break;
      case "bearing":
        open.Put(Stack(Bearing));
        break;
      case "canal":
        open.Put(Stack(Canal));
        break;
      case "orders":
        Tab(open, GuiDialogLedger.OrdersTab);
        break;
    }
    GuiElement pane = state == "orders" ? open.Composer["orders"] : open.List;

    using WindowFrame frame = open.Rig.Render(open.Dialog, 40);
    Save(frame, $"ledger-state-{state}");

    Assert.Equal(
      state != "empty",
      frame.Draws.Any(d =>
        d.Kind is "texture" or "stack"
        && d.X >= pane.Bounds.renderX - frame.OriginX - 1
        && d.X < pane.Bounds.renderX - frame.OriginX + pane.Bounds.OuterWidth
        && d.Y >= pane.Bounds.renderY - frame.OriginY - 1
        && d.Y < pane.Bounds.renderY - frame.OriginY + pane.Bounds.OuterHeight
      )
    );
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

  private IEnumerable<Item> Diagrams() =>
    World.Items.Where(i => i?.Code != null && RecipeDiagram.IsDiagram(i));

  // Fails when a layout's name takes more than the two lines a row holds: it is drawn over the row below.
  // Fails when the list is narrower than the page's 320.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_product_row_fits_the_list(string locale) {
    using Opened open = Open(locale: locale);
    var text = new TextDrawUtil();
    var wrapped = new List<string>();

    foreach (Item diagram in Diagrams())
      foreach (
        IReadOnlyList<ItemStack> row in DiagramCatalogue
          .Uses(World, diagram)
          .SelectMany(u => u.Products)
      ) {
        string name = StationListPane.RowText(row[0]);
        if (text.Lineize(open.List.Font, name, open.List.TextWidth).Length > 2)
          wrapped.Add(
            $"{diagram.Code.Path}: {name} ({open.List.Font.GetTextExtents(name).Width:0} of {open.List.TextWidth:0})"
          );
      }

    Assert.True(wrapped.Count == 0, string.Join("\n", wrapped));
  }

  // Fails when a variant's text takes more than the one line its box has.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_variant_text_fits_its_box(string locale) {
    using Opened open = Open(locale: locale, input: Canal);
    var box = (GuiElementDynamicText)
      open.Composer.GetDynamicText("variantname");
    var text = new TextDrawUtil();
    var wrapped = new List<string>();

    foreach (Item diagram in Diagrams())
      foreach (
        ItemStack product in DiagramCatalogue
          .Uses(World, diagram)
          .SelectMany(u => u.Products)
          .SelectMany(p => p)
      ) {
        string variant = GuiDialogLedger.VariantText(product);
        double height = text.GetMultilineTextHeight(
          box.Font,
          variant,
          box.Bounds.InnerWidth
        );
        if (height > box.Bounds.InnerHeight + 0.5)
          wrapped.Add($"{diagram.Code.Path}: {variant} is {height:0} tall");
      }

    Assert.True(wrapped.Count == 0, string.Join("\n", wrapped));
  }

  #endregion

  #region Rows pane

  private (
    WindowRig Rig,
    LedgerRowsPane Pane,
    List<(int, string)> Clicks,
    GuiComposer Composer
  ) Pane(IReadOnlyList<LedgerRow> rows) {
    WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    var clicks = new List<(int, string)>();
    var pane = new LedgerRowsPane(
      rig.Api,
      ElementBounds.Fixed(0, 0, 320, 100),
      (row, zone) => clicks.Add((row, zone))
    );
    GuiComposer composer = rig
      .Api.Gui.CreateCompo("rows", ElementStdBounds.AutosizedMainDialog)
      .AddInteractiveElement(pane, "rows")
      .Compose();
    pane.SetRows(rows, "none");
    return (rig, pane, clicks, composer);
  }

  private static LedgerRow Plain(string text, string second = "") =>
    new([], text, second);

  private const string Long =
    "A very long line of an order that has to be wrapped over several lines of the pane, because it is far wider than the pane is";

  // Fails when a row's height is constant: a wrapped row is drawn over the one under it.
  [Fact]
  public void A_wrapped_row_grows_and_the_rows_under_it_move() {
    var (rig, pane, _, _) = Pane([Plain("short"), Plain(Long), Plain("last")]);
    using WindowRig _ = rig;

    double minimum = ElementBounds.scaled(LedgerRowsPane.MinHeight);
    Assert.Equal(minimum, pane.RowHeight(0), 0.01);
    Assert.True(pane.RowHeight(1) > minimum);
    Assert.Equal(pane.RowHeight(0), pane.RowTop(1), 0.01);
    Assert.Equal(pane.RowHeight(0) + pane.RowHeight(1), pane.RowTop(2), 0.01);
    Assert.Equal(pane.RowTop(2) + pane.RowHeight(2), pane.TotalHeight, 0.01);
  }

  // Fails when a word wider than the pane is left whole: it is cut at the pane's edge.
  [Fact]
  public void A_word_wider_than_the_pane_is_broken() {
    string wide = new('W', 70);
    var (rig, pane, _, composer) = Pane([
      Plain("1. " + wide),
      Plain(wide + " and then"),
      Plain("a", wide),
      Plain("two\nlines"),
    ]);
    using WindowRig _ = rig;

    using WindowFrame frame = rig.Render(composer);

    Assert.All(
      frame.Draws,
      d => Assert.True(d.Width <= pane.Bounds.InnerWidth, $"{d.Width} wide")
    );
    Assert.True(pane.RowHeight(0) > pane.RowHeight(3));
  }

  // Fails when a second line adds nothing to the row's height.
  [Fact]
  public void A_second_line_adds_to_the_row() {
    var (rig, pane, _, _) = Pane([Plain("a", Long), Plain("a")]);
    using WindowRig _ = rig;

    Assert.True(pane.RowHeight(0) > pane.RowHeight(1));
  }

  private static void ClickAt(
    WindowRig rig,
    LedgerRowsPane pane,
    double x,
    double y
  ) =>
    pane.OnMouseDownOnElement(
      rig.Api,
      new MouseEvent((int)(pane.Bounds.absX + x), (int)(pane.Bounds.absY + y))
    );

  // Fails when the scroll is ignored: a click lands on the row at the top of the pane, not the one drawn there.
  [Fact]
  public void A_click_lands_on_the_row_drawn_there_when_scrolled() {
    var (rig, pane, clicks, _) = Pane([
      Plain("a"),
      Plain(Long),
      Plain("c"),
      Plain("d"),
      Plain("e"),
    ]);
    using WindowRig _ = rig;
    pane.ScrollOffset = (float)pane.RowTop(2);

    ClickAt(rig, pane, 100, 3);
    Assert.Equal([(2, "row")], clicks);

    clicks.Clear();
    ClickAt(rig, pane, 100, pane.RowHeight(2) + 3);
    Assert.Equal([(3, "row")], clicks);

    clicks.Clear();
    pane.ScrollOffset = 0;
    ClickAt(rig, pane, 100, pane.RowTop(1) + 3);
    Assert.Equal([(1, "row")], clicks);
  }

  // Fails when a click under the last row reports one, or a zone is read from the wrong end of the row.
  [Fact]
  public void A_click_reports_its_zone_and_nothing_under_the_rows() {
    var zones = new[] { new LedgerZone("remove", 250, 40) };
    var (rig, pane, clicks, _) = Pane([
      new([], "ticked", Ticked: false),
      new([], "zoned", Zones: zones),
    ]);
    using WindowRig _ = rig;
    double second = pane.RowTop(1);

    ClickAt(rig, pane, ElementBounds.scaled(8), 3);
    ClickAt(rig, pane, ElementBounds.scaled(100), 3);
    ClickAt(rig, pane, ElementBounds.scaled(260), second + 3);
    ClickAt(rig, pane, ElementBounds.scaled(100), second + 3);
    ClickAt(rig, pane, 100, pane.TotalHeight + 3);

    Assert.Equal([(0, "tick"), (0, "row"), (1, "remove"), (1, "row")], clicks);
  }

  // Fails when a tick box lights without the mouse over it, or does not light under it.
  [Fact]
  public void A_tick_box_lights_under_the_mouse_only() {
    var (rig, pane, _, composer) = Pane([new([], "ticked", Ticked: false)]);
    using WindowRig _ = rig;
    double box = ElementBounds.scaled(16);

    int Boxes(double x) {
      WindowTestRig.MouseAt(rig, pane.Bounds.absX + x, pane.Bounds.absY + 8);
      using WindowFrame frame = rig.Render(composer);
      return frame.Draws.Count(d =>
        d.Kind == "texture"
        && Math.Abs(d.Width - box) < 0.5
        && Math.Abs(d.Height - box) < 0.5
      );
    }

    Assert.Equal(1, Boxes(ElementBounds.scaled(100)));
    Assert.Equal(2, Boxes(ElementBounds.scaled(8)));
  }

  private static LedgerRow[] Sections() =>
    [
      new([], "Heading", Heading: true, Pins: true),
      .. Enumerable.Range(0, 7).Select(i => Plain("line " + i)),
      new([], "Second", Heading: true, Pins: true),
      .. Enumerable.Range(0, 7).Select(i => Plain("more " + i)),
    ];

  // Fails when a pinned heading is dropped once its row is scrolled out, or a plain row stays.
  [Fact]
  public void A_pinned_heading_stays_at_the_top_while_the_rows_scroll() {
    var (rig, pane, _, composer) = Pane(Sections());
    using WindowRig _ = rig;
    pane.ScrollOffset = (float)(pane.RowTop(3) + 4);
    double top = ElementBounds.scaled(3);

    using WindowFrame frame = rig.Render(composer);

    Assert.Single(frame.Draws, d => Math.Abs(d.Y - top) < 0.5 && d.Width == 64);
  }

  // Fails when the next heading does not push the pinned one up as it arrives, or a pinned row is kept without one.
  [Fact]
  public void The_next_heading_pushes_the_pinned_one_up_and_none_pins_at_the_top() {
    var (rig, pane, _, composer) = Pane(Sections());
    using WindowRig _ = rig;
    double top = ElementBounds.scaled(3);
    int second = 8;

    pane.ScrollOffset = (float)(pane.RowTop(second) - pane.RowHeight(0) / 2);
    using WindowFrame pushed = rig.Render(composer);
    pane.ScrollOffset = 0;
    using WindowFrame start = rig.Render(composer);

    Assert.Contains(
      pushed.Draws,
      d => Math.Abs(d.Y - (top - pane.RowHeight(0) / 2)) < 1 && d.Width == 64
    );
    Assert.Single(start.Draws, d => Math.Abs(d.Y - top) < 0.5 && d.Width == 64);
  }

  // Fails when a click under the pinned heading reaches the row hidden behind it.
  [Fact]
  public void A_click_on_the_pinned_heading_reports_the_heading() {
    var (rig, pane, clicks, _) = Pane(Sections());
    using WindowRig _ = rig;
    pane.ScrollOffset = (float)(pane.RowTop(3) + 4);

    ClickAt(rig, pane, 100, 5);
    ClickAt(rig, pane, 100, pane.RowHeight(0) + 5);

    Assert.Equal(0, clicks[0].Item1);
    Assert.Equal(4, clicks[1].Item1);
  }

  // Fails when a row's tooltip is not drawn beside the pointer, or is drawn with no row under it.
  [Fact]
  public void A_row_shows_its_tooltip_under_the_pointer() {
    var (rig, pane, _, composer) = Pane([
      new([], "a", Tooltip: "Greyed because"),
    ]);
    using WindowRig _ = rig;
    rig.Api.Input.MouseX.Returns((int)(pane.Bounds.renderX + 20));
    rig.Api.Input.MouseY.Returns((int)(pane.Bounds.renderY + 5));

    using WindowFrame over = rig.Render(composer);

    rig.Api.Input.MouseY.Returns((int)(pane.Bounds.renderY + 90));
    using WindowFrame away = rig.Render(composer);

    Assert.Contains(over.Draws, ByPointer);
    Assert.DoesNotContain(away.Draws, ByPointer);

    bool ByPointer(WindowDraw d) =>
      d.Y >= ElementBounds.scaled(5 + 12)
      && d.X >= ElementBounds.scaled(20 + 12);
  }

  // Fails when a row's text runs on under its buttons instead of wrapping before them.
  [Fact]
  public void A_rows_text_wraps_before_its_buttons() {
    const string Name = "A name that fills most of one row";
    var zones = new[] { new LedgerZone("more", 140, 22, "+", true) };
    var (rig, pane, _, _) = Pane([Plain(Name), new([], Name, Zones: zones)]);
    using WindowRig _ = rig;

    Assert.True(pane.RowHeight(1) > pane.RowHeight(0));
  }

  // Fails when a button's own tooltip does not take the place of its row's.
  [Fact]
  public void A_button_shows_its_own_tooltip() {
    const string Own = "A far longer text that is the button's alone";
    var zones = new[] { new LedgerZone("more", 140, 22, "+", true, Own) };
    var (rig, pane, _, composer) = Pane([
      new([], "a", Zones: zones, Tooltip: "row"),
    ]);
    using WindowRig _ = rig;

    double row = TooltipWidth(100);
    double button = TooltipWidth(150);

    Assert.True(button > row * 2, $"{button} beside {row}");

    double TooltipWidth(double x) {
      rig.Api.Input.MouseX.Returns((int)(pane.Bounds.renderX + x));
      rig.Api.Input.MouseY.Returns((int)(pane.Bounds.renderY + 5));
      using WindowFrame frame = rig.Render(composer);
      return frame.Draws[^1].Width;
    }
  }

  // Fails when the selected row is not marked, or a row lights under the pointer that a click does nothing on.
  [Fact]
  public void The_selected_row_and_a_live_row_under_the_pointer_are_lit() {
    var (rig, pane, _, composer) = Pane([Plain("a"), new([], "b", Live: true)]);
    using WindowRig _ = rig;
    int plain = Draws(-1, 90);

    Assert.Equal(plain, Draws(-1, 5));
    Assert.Equal(plain + 1, Draws(-1, (int)pane.RowTop(1) + 5));
    Assert.Equal(plain + 1, Draws(0, 90));

    int Draws(int selected, int y) {
      pane.Selected = selected;
      rig.Api.Input.MouseX.Returns((int)(pane.Bounds.renderX + 20));
      rig.Api.Input.MouseY.Returns((int)(pane.Bounds.renderY + y));
      using WindowFrame frame = rig.Render(composer);
      return frame.Draws.Count;
    }
  }

  #endregion

  #region One order

  /// <summary>A window over a ledger of the client, its requests answered by a ledger of the server. The
  /// server's book reaches the window only by <see cref="Sync"/>.</summary>
  private sealed class Desk : IDisposable {
    private readonly TestWorld _world = new();
    private readonly TestPlayer _me;

    public Desk() {
      Server = new BlockEntityLedger {
        Pos = new BlockPos(0, 1, 0),
        Block = TestBlocks.Configure(
          new BlockLedger(),
          "iiex:crafting-ledger-n",
          100
        ),
      };
      Server.DisablePickRangeCheck();
      _world.Place(Server.Pos, Server.Block, Server);
      _world.Initialize(Server);
      RccFake.Complete(Server);
      _me = _world.Player("ann", "Annabel Smithson");
      Client = new BlockEntityLedger { Pos = Server.Pos, Block = Server.Block };
    }

    /// <summary>A second player's window over the same ledger of the server.</summary>
    public Desk(Desk beside, string uid, string name) {
      _world = beside._world;
      Server = beside.Server;
      _me = _world.Player(uid, name);
      Client = new BlockEntityLedger { Pos = Server.Pos, Block = Server.Block };
    }

    public void AdvanceDays(double days) => _world.AdvanceDays(days);

    public BlockEntityLedger Server { get; }
    public BlockEntityLedger Client { get; }
    public List<LedgerRequest> Sent { get; } = [];
    public Opened Open { get; set; } = null!;

    /// <summary>The player at this window.</summary>
    public IPlayer Me => _me.Player;

    public LedgerDraft? Draft => Server.Book.Draft(Me.PlayerUID);

    /// <summary>Whether the player may build at the ledger.</summary>
    public bool Owner { get; init; } = true;

    public IPlayer Ann => _world.Player("ann", "Annabel Smithson").Player;

    public IPlayer Bob => _world.Player("bob", "Bob").Player;

    public void Load(string code) => _world.RegisterItem(code);

    public void Receive(int id, byte[] body) {
      if (id != BlockEntityLedger.PacketIdRequest)
        return;
      var request = SerializerUtil.Deserialize<LedgerRequest>(body);
      Sent.Add(request);
      if (request.Verb == LedgerVerb.AddHead)
        Load(request.Key);
      EnumWorldAccessResponse answer = Owner
        ? EnumWorldAccessResponse.Granted
        : EnumWorldAccessResponse.LandClaimed;
      _world
        .World.Claims.TestAccess(
          Arg.Any<IPlayer>(),
          Arg.Any<BlockPos>(),
          EnumBlockAccessFlags.BuildOrBreak
        )
        .Returns(answer);
      Server.OnReceivedClientPacket(Me, id, body);
    }

    public void Charcoal(int count) =>
      Server.Inventory[BlockEntityLedger.MediumSlot].Itemstack = new ItemStack(
        _world.RegisterItem("game:charcoal"),
        count
      );

    public void Sync(IWorldAccessor world) {
      ItemStack? input = Client
        .Inventory[BlockEntityLedger.InputSlot]
        .Itemstack;
      int charcoal = Server.Inventory[BlockEntityLedger.MediumSlot].StackSize;
      ItemStack? medium =
        charcoal == 0
          ? null
          : new ItemStack(
            world.GetItem(new AssetLocation("game:charcoal")),
            charcoal
          );
      Client.Inventory[BlockEntityLedger.MediumSlot].Itemstack = medium;
      var tree = new TreeAttribute();
      Client.ToTreeAttributes(tree);
      var book = new TreeAttribute();
      Server.ToTreeAttributes(book);
      tree["lg_book"] = book["lg_book"].Clone();
      Client.FromTreeAttributes(tree, world);
      // The test world resolves no stack by its id.
      Client.Inventory[BlockEntityLedger.InputSlot].Itemstack = input;
      Client.Inventory[BlockEntityLedger.MediumSlot].Itemstack = medium;
    }

    public void Dispose() => Open.Dispose();
  }

  private Desk Sit(
    string? input = null,
    bool deferred = false,
    float scale = 1f,
    string locale = "en"
  ) {
    var desk = new Desk();
    Reopen(desk, input, deferred, scale, locale);
    return desk;
  }

  /// <summary>Closes the desk's window, if one is open, and opens another over the same ledger.</summary>
  private void Reopen(
    Desk desk,
    string? input = null,
    bool deferred = false,
    float scale = 1f,
    string locale = "en"
  ) {
    desk.Open?.Dispose();
    desk.Open = Open(
      scale,
      locale,
      input,
      deferred,
      ledger: desk.Client,
      onPacket: desk.Receive,
      uid: desk.Me.PlayerUID,
      owner: desk.Owner
    );
  }

  /// <summary>Opens the orders tab of a second player over the same ledger.</summary>
  private Desk Beside(
    Desk desk,
    string uid = "bob",
    bool owner = false,
    string locale = "en",
    bool deferred = false
  ) {
    var beside = new Desk(desk, uid, uid == "bob" ? "Bob" : "Claim Owner") {
      Owner = owner,
    };
    Reopen(beside, deferred: deferred, locale: locale);
    beside.Sync(World);
    Tab(beside.Open, GuiDialogLedger.OrdersTab);
    return beside;
  }

  private void Press(Desk desk, string key) {
    desk.Open.Press(key);
    desk.Sync(World);
  }

  private static LedgerRowsPane Rows(Desk desk, string key) =>
    (LedgerRowsPane)desk.Open.Composer[key];

  private static string[] Texts(Desk desk, string key) =>
    [.. Rows(desk, key).Rows.Select(r => r.Text)];

  private static void Click(Desk desk, string key, int row, string? zone = null) {
    LedgerRowsPane pane = Rows(desk, key);
    double x =
      zone == null ? 100
      : zone == LedgerRowsPane.TickZone ? 8
      : pane.Rows[row].Zones!.Single(z => z.Name == zone).X;
    ClickAt(
      desk.Open.Rig,
      pane,
      ElementBounds.scaled(x + 3),
      pane.RowTop(row) - pane.ScrollOffset + 5
    );
  }

  private void ClickSync(Desk desk, string key, int row, string? zone = null) {
    Click(desk, key, row, zone);
    desk.Sync(World);
  }

  private void AddBearings(Desk desk, int count) {
    desk.Open.Put(Stack(Bearing));
    int row = desk
      .Open.Dialog.Makes.Select(m => StationListPane.RowText(m[0]))
      .ToList()
      .IndexOf("Plain bearing");
    desk.Open.List.OnMouseDownOnElement(
      desk.Open.Rig.Api,
      new MouseEvent(
        (int)desk.Open.List.Bounds.absX + 50,
        (int)(
          desk.Open.List.Bounds.absY
          + ElementBounds.scaled(StationListPane.CellHeight * (row + 0.5))
        )
      )
    );
    for (int i = 1; i < count; i++)
      desk.Open.Press("more");
    Press(desk, "add");
  }

  private void AddCanals(Desk desk, int count) {
    desk.Open.Put(Stack(Canal));
    for (int i = 1; i < count; i++)
      desk.Open.Press("more");
    Press(desk, "add");
  }

  private static void Type(Desk desk, string title, string note = "") {
    desk.Open.Composer.GetTextInput("title").SetValue(title);
    desk.Open.Composer.GetTextInput("note").SetValue(note);
  }

  private static bool Live(Desk desk, string key) =>
    desk.Open.Composer.GetButton(key).Enabled;

  // Fails when Add sends another product or count, the count stays for the next product, or a second diagram
  // replaces the draft.
  [Fact]
  public void Add_puts_the_product_into_the_draft_and_the_bill_grows() {
    using Desk desk = Sit();
    string bearing = BearingProduct().Collectible.Code.ToString();
    Assert.Equal(Say("ledger-draft-empty"), Rows(desk, "heads").EmptyText);
    Assert.Equal("", Rows(desk, "bill").EmptyText);

    AddBearings(desk, 2);

    Assert.Equal([new LedgerHead(bearing, 2)], desk.Draft!.Heads);
    Assert.Equal(1, desk.Open.Dialog.Count);
    Assert.Equal([BearingProduct().GetName()], Texts(desk, "heads"));
    string[] one = Texts(desk, "bill");
    Assert.True(one.Length > 3);

    AddCanals(desk, 4);

    Assert.Equal([2, 4], desk.Draft!.Heads.Select(h => h.Count));
    Assert.Equal(2, Rows(desk, "heads").Count);
    Assert.True(Rows(desk, "bill").Count > one.Length);
  }

  // Fails when the window expands a bill itself instead of asking for it: the bill is there before the worker ran.
  [Fact]
  public void The_bill_says_it_is_being_read_until_the_worker_is_done() {
    using Desk desk = Sit(Bearing, deferred: true);
    AddBearings(desk, 2);

    Assert.Equal(1, Rows(desk, "heads").Count);
    Assert.Empty(Rows(desk, "bill").Rows);
    Assert.Equal(Say("ledger-reading"), Rows(desk, "bill").EmptyText);
    Assert.Single(desk.Open.Jobs.Run);

    desk.Open.Jobs.Drain();

    Assert.Equal(
      BillText
        .Lines(
          desk.Open.Rig.Api.World,
          BlastFurnaceBill.WithSmelt(
            Bill.Expand(desk.Open.Rig.Api.World, desk.Draft!.Heads[0].Code, 2)
          )
        )
        .Select(l => l.Text),
      Texts(desk, "bill")
    );
  }

  // Fails when the bill goes blank, and its scroll with it, each time a count is changed.
  [Fact]
  public void The_old_bill_stays_while_the_changed_one_is_read() {
    using Desk desk = Sit(deferred: true);
    AddBearings(desk, 1);
    desk.Open.Jobs.Drain();
    string[] before = Texts(desk, "bill");
    Assert.NotEmpty(before);

    ClickSync(desk, "heads", 0, "more");
    Assert.Equal(before, Texts(desk, "bill"));

    desk.Open.Jobs.Drain();
    Assert.NotEqual(before, Texts(desk, "bill"));
  }

  // Fails when a read that ends after the window closed touches it.
  [Fact]
  public void A_window_closed_while_a_bill_is_read_takes_no_result() {
    Desk desk = Sit(deferred: true);
    AddBearings(desk, 1);
    LedgerRowsPane bill = Rows(desk, "bill");
    desk.Dispose();

    desk.Open.Jobs.Drain();

    Assert.Empty(bill.Rows);
  }

  // Fails when a button of a product's row sends another verb, "-" is offered at one, or "x" leaves the row.
  [Fact]
  public void A_products_row_changes_its_count_and_removes_it() {
    using Desk desk = Sit();
    AddBearings(desk, 1);
    Assert.DoesNotContain(
      Rows(desk, "heads").Rows[0].Zones!,
      z => z.Name is "less" or "route"
    );

    ClickSync(desk, "heads", 0, "more");
    Assert.Equal(2, desk.Draft!.Heads[0].Count);
    ClickSync(desk, "heads", 0, "less");
    Assert.Equal(1, desk.Draft!.Heads[0].Count);
    desk.Server.SetCount(desk.Ann, desk.Draft.Heads[0].Code, 999);
    desk.Sync(World);
    Assert.DoesNotContain(
      Rows(desk, "heads").Rows[0].Zones!,
      z => z.Name == "more"
    );

    ClickSync(desk, "heads", 0, "remove");

    Assert.Empty(desk.Draft!.Heads);
    Assert.Empty(Rows(desk, "heads").Rows);
    Assert.Empty(Rows(desk, "bill").Rows);
    Assert.Equal("", Rows(desk, "bill").EmptyText);
  }

  private static LedgerZone WayButton(Desk desk) =>
    Rows(desk, "heads").Rows[0].Zones!.Single(z => z.Name == "route");

  // Fails when the button does not name the way it is on, its tooltip leaves out the way or the count of ways,
  // or a click sends another way than the next.
  [Theory]
  [InlineData("iiex:band")]
  [InlineData("iiex:anvilkey")]
  [InlineData("iiex:gearblankspur-drilled")]
  public void The_way_button_names_the_way_and_steps_to_the_next(string code) {
    using Desk desk = Sit();
    IReadOnlyList<BillWay> ways = BillText.Ways(desk.Open.Rig.Api.World, code);
    Assert.True(ways.Count > 1);
    desk.Load(code);
    desk.Server.AddHead(desk.Ann, code, 1);
    desk.Sync(World);

    for (int i = 0; i <= ways.Count; i++) {
      BillWay way = ways[i % ways.Count];
      Assert.Equal(
        i % ways.Count == 0 ? null : way.Take,
        desk.Draft!.Choices.SingleOrDefault()?.Take
      );
      Assert.Contains(WayButton(desk).Label, new[] { way.Text, way.Material });
      Assert.Equal(
        Lang.Get("iiex:ledger-route", i % ways.Count + 1, ways.Count, way.Text),
        WayButton(desk).Tooltip
      );
      ClickSync(desk, "heads", 0, "route");
    }
  }

  private sealed class TwoWays(params BillEdge[] edges) : IBillSource {
    public IEnumerable<BillEdge> Edges(IWorldAccessor world) => edges;
  }

  // Fails when the button reads the first way for a pick saved by a bench's block.
  [Fact]
  public void The_way_button_reads_a_pick_saved_by_a_benchs_block() {
    using Desk desk = Sit();
    // Cut in the world, so no recipe adds a way.
    const string Code = "game:drygrass";
    BillEdge At(string station, string? job) =>
      new(
        Code,
        1,
        BillDepartment.Mill,
        [new BillInput("iiex:headingrod", 1)],
        [],
        station,
        "test",
        Job: job
      );
    BillSources.Register(
      "test:ways",
      new TwoWays(
        At(GridBillSource.AnvilStation, null),
        At("iiex:riveter", "iiex:test-job")
      )
    );
    try {
      IReadOnlyList<BillWay> ways = BillText.Ways(
        desk.Open.Rig.Api.World,
        Code
      );
      Assert.Equal(2, ways.Count);
      desk.Load(Code);
      desk.Server.AddHead(desk.Ann, Code, 1);
      desk.Server.Book.Choose(
        desk.Me.PlayerUID,
        0,
        [new BillChoice(Code, "iiex:forming-riveter-*|iiex:headingrod")]
      );
      desk.Sync(World);

      Assert.Equal(
        Lang.Get("iiex:ledger-route", 2, 2, ways[1].Text),
        WayButton(desk).Tooltip
      );
    } finally {
      BillSources.Register("test:ways", new TwoWays());
    }
  }

  // Fails when a click on a part's line adds nothing, or crafts instead of pieces, or a heading adds something.
  [Fact]
  public void A_part_of_the_bill_is_clicked_into_the_order() {
    using Desk desk = Sit();
    AddCanals(desk, 4);
    LedgerBill bill = desk.Open.Bills.Get(desk.Draft!.Heads, [], () => { })!;
    int row = bill.Adds.ToList().FindIndex(a => a > 0);
    Assert.Equal(
      bill.Adds.Select(a => a > 0),
      Rows(desk, "bill").Rows.Select(r => r.Live)
    );

    Click(desk, "bill", 0);
    Assert.Single(desk.Draft.Heads);
    ClickSync(desk, "bill", row);

    Assert.Equal(
      new LedgerHead(bill.Lines[row].Line!.Code, bill.Adds[row]),
      desk.Draft!.Heads[1]
    );
  }

  private static int SwitchRow(Desk desk, string key) =>
    Rows(desk, key)
      .Rows.Select((r, i) => (r, i))
      .First(x => x.r.Zones?.Any(z => z.Name == "switch") == true)
      .i;

  private static BillChoice[] NextChoices(IReadOnlyList<BillOption> options) =>
    [
      .. options[
        (options.ToList().FindIndex(o => o.Current) + 1) % options.Count
      ]
        .Choices.Where(c => c.Take.Length > 0),
    ];

  // Fails when a line of a draft with several sources has no switch, the click sends the choices of another
  // source than the next or for the order, not the draft, or the draft does not keep them.
  [Fact]
  public void A_draft_lines_switch_chooses_the_next_source_for_the_draft() {
    using Desk desk = Sit();
    AddBearings(desk, 2);
    AddCanals(desk, 4);
    LedgerBill bill = desk.Open.Bills.Get(desk.Draft!.Heads, [], () => { })!;
    int row = SwitchRow(desk, "bill");
    BillChoice[] next = NextChoices(bill.Options[row]);
    Assert.NotEmpty(next);
    desk.Sent.Clear();

    ClickSync(desk, "bill", row, "switch");

    LedgerRequest sent = Assert.Single(desk.Sent);
    Assert.Equal((LedgerVerb.Choose, 0), (sent.Verb, sent.Number));
    Assert.Equal(
      next.Select(c => c.Take),
      desk.Draft!.Choices.Select(c => c.Take)
    );
    Assert.Equal(next.Select(c => c.Of), desk.Draft.Choices.Select(c => c.Of));
  }

  // Fails when a line of an open order has no switch, or the click chooses for the draft or another order.
  [Fact]
  public void An_open_orders_switch_chooses_for_that_order() {
    using Desk desk = Working();
    LedgerOrder order = OrderOf(desk);
    LedgerBill bill = desk.Open.Bills.Get(order.Heads, [], () => { })!;
    int row = SwitchRow(desk, "order");
    BillChoice[] next = NextChoices(
      bill.Options[bill.Lines.Count - (Rows(desk, "order").Count - row)]
    );
    Assert.NotEmpty(next);
    desk.Sent.Clear();

    ClickSync(desk, "order", row, "switch");

    LedgerRequest sent = Assert.Single(desk.Sent);
    Assert.Equal((LedgerVerb.Choose, 1), (sent.Verb, sent.Number));
    Assert.Equal(
      next.Select(c => c.Take),
      OrderOf(desk).Choices.Select(c => c.Take)
    );
    Assert.Null(desk.Draft);
  }

  private static IReadOnlyList<BillOption> SwitchOptions(
    Desk desk,
    string key,
    int row
  ) {
    IReadOnlyList<LedgerHead> heads =
      key == "bill" ? desk.Draft!.Heads : OrderOf(desk).Heads;
    IReadOnlyList<BillChoice> choices =
      key == "bill" ? [] : OrderOf(desk).Choices;
    LedgerBill bill = desk.Open.Bills.Get(heads, choices, () => { })!;
    return bill.Options[
      key == "bill" ? row : bill.Lines.Count - (Rows(desk, key).Count - row)
    ];
  }

  private static string NextText(Desk desk, string key, int row) {
    IReadOnlyList<BillOption> options = SwitchOptions(desk, key, row);
    return options[
      (options.ToList().FindIndex(o => o.Current) + 1) % options.Count
    ].Text;
  }

  // Fails when a switch button reads the source it is on and not the one a click changes the line to, or a click
  // leaves the button as it was.
  [Theory]
  [InlineData("bill", "en")]
  [InlineData("bill", "ru")]
  [InlineData("order", "en")]
  [InlineData("order", "ru")]
  public void A_switch_reads_the_source_it_changes_to_before_and_after_a_click(
    string key,
    string locale
  ) {
    using Desk desk =
      key == "bill" ? Sit(locale: locale) : Working(locale: locale);
    if (key == "bill") {
      AddBearings(desk, 2);
      AddCanals(desk, 4);
    }
    int row = SwitchRow(desk, key);
    string before = Rows(desk, key).Rows[row].Zones!.Single().Label;
    BillOption now = SwitchOptions(desk, key, row).Single(o => o.Current);
    Assert.NotEqual(now.Text, before);
    Assert.Matches(
      @"^\d+/\d+$|^" + Regex.Escape(NextText(desk, key, row)) + "$",
      before
    );
    using (WindowFrame frame = desk.Open.Rig.Render(desk.Open.Dialog, 40))
      Save(frame, $"switch-{key}-before-{locale}");

    ClickSync(desk, key, row, "switch");

    string after = Rows(desk, key).Rows[row].Zones!.Single().Label;
    Assert.NotEqual(before, after);
    using (WindowFrame frame = desk.Open.Rig.Render(desk.Open.Dialog, 40))
      Save(frame, $"switch-{key}-after-{locale}");
  }

  private static readonly string[] ColdBlast =
  [
    "iiex:furnace-coldblasthearth-n",
    "iiex:furnace-coldblasttop-n",
  ];

  private static int Group(Desk desk, string heading) =>
    Rows(desk, "bill")
      .Rows.Select((r, i) => (r, i))
      .First(x => x.r.Heading && x.r.Text == heading)
      .i;

  private void ShowGroup(Desk desk, string heading, string name) {
    LedgerRowsPane pane = Rows(desk, "bill");
    float top = (float)pane.RowTop(Group(desk, heading));
    pane.Scrollbar!.CurrentYPosition = top;
    pane.ScrollOffset = top;
    using WindowFrame frame = desk.Open.Rig.Render(desk.Open.Dialog, 40);
    Save(frame, name);
  }

  // Fails when the bloomery group is not under its heading in the window, its switch reads the furnace it is on
  // and not the one a click changes it to, or a click leaves the bloomery in the bill or the puddling furnace out.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  public void The_bloomery_group_switches_to_the_puddling_furnace_and_is_drawn_scrolled_to(
    string locale
  ) {
    using GameIronPlans plans = new(World);
    using Desk desk = Sit(locale: locale);
    foreach (string code in ColdBlast) {
      desk.Load(code);
      desk.Server.AddHead(desk.Ann, code, 1);
    }
    desk.Sync(World);
    Reopen(desk, locale: locale);
    string bloomery = Lang.Get("exlib:bill-dept-bloomery");
    string puddling = Lang.Get("exlib:bill-dept-puddling");
    int heading = Group(desk, bloomery);
    int row = heading + 1;
    Assert.Equal(puddling, Rows(desk, "bill").Rows[row].Zones!.Single().Label);
    ShowGroup(desk, bloomery, $"bloom-before-{locale}");

    ClickSync(desk, "bill", row, "switch");

    Assert.DoesNotContain(
      Rows(desk, "bill").Rows,
      r => r.Heading && r.Text == bloomery
    );
    int after = Group(desk, puddling);
    Assert.Equal(
      bloomery,
      Rows(desk, "bill").Rows[after + 1].Zones!.Single().Label
    );
    ShowGroup(desk, puddling, $"bloom-after-{locale}");
  }

  // Fails when an order in the history offers a switch: its bill is what was done.
  [Fact]
  public void An_order_in_the_history_has_no_switch() {
    using Desk desk = Working();
    Assert.Contains(
      Rows(desk, "order").Rows,
      r => r.Zones?.Any(z => z.Name == "switch") == true
    );

    desk.Server.Complete(desk.Ann, 1);
    desk.Sync(World);

    Assert.True(desk.Open.Dialog.History);
    Assert.True(Rows(desk, "order").Count > 4);
    Assert.All(Rows(desk, "order").Rows, r => Assert.Null(r.Zones));
  }

  // Fails when a switch scrolls the bill back to the top, in a draft or in an open order.
  [Theory]
  [InlineData("bill")]
  [InlineData("order")]
  public void A_switch_keeps_the_scroll(string key) {
    using Desk desk = key == "bill" ? Sit() : Working();
    if (key == "bill") {
      AddBearings(desk, 2);
      AddCanals(desk, 4);
    }
    LedgerRowsPane pane = Rows(desk, key);
    int row = SwitchRow(desk, key);
    float scrolled = (float)Math.Max(1, pane.RowTop(row) - 10);
    pane.Scrollbar!.CurrentYPosition = scrolled;
    pane.ScrollOffset = scrolled;

    ClickSync(desk, key, row, "switch");

    Assert.Equal(scrolled, Rows(desk, key).ScrollOffset, 0.5);
  }

  // Fails when the inputs are cleared by the press instead of by the book, the typed title is not sent, or the
  // window does not say what is missing.
  [Fact]
  public void Entering_asks_for_charcoal_then_writes_the_order_and_clears_the_draft() {
    using Desk desk = Sit();
    AddBearings(desk, 2);
    Type(desk, "Bearings", "by the cupola");
    Assert.Equal(
      Lang.Get("game:ingameerror-iiex-ledger-nomedium"),
      desk.Open.Composer.GetDynamicText("mediumhint").Text
    );

    Press(desk, "enter");

    Assert.Equal(0, desk.Server.OpenCount);
    Assert.Equal(("Bearings", "by the cupola"), desk.Open.Dialog.Typed);
    Assert.Equal(1, Rows(desk, "heads").Count);

    desk.Charcoal(2);
    Press(desk, "enter");

    Assert.Equal("Bearings", desk.Server.LastTitle);
    Assert.Equal("by the cupola", desk.Server.Book.Open[0].Note);
    Assert.Equal(
      1,
      desk.Client.Inventory[BlockEntityLedger.MediumSlot].StackSize
    );
    Assert.Equal("", desk.Open.Composer.GetDynamicText("mediumhint").Text);
    Assert.Equal(("", ""), desk.Open.Dialog.Typed);
    Assert.Equal("", desk.Open.Composer.GetTextInput("title").GetText());
    Assert.Empty(Rows(desk, "heads").Rows);

    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    LedgerRow order = Assert.Single(Rows(desk, "orders").Rows);
    Assert.Equal("1. Bearings", order.Text);
    Assert.Contains("Annabel Smithson", order.Second);
    Assert.Contains("by the cupola", Texts(desk, "order"));
    Assert.Contains(
      Texts(desk, "order"),
      t => t == "2x " + BearingProduct().GetName()
    );
  }

  // Fails when the inputs wait for a draft to leave the tree: a title alone is entered before any tree shows it.
  [Fact]
  public void A_title_alone_is_entered_and_its_input_clears() {
    using Desk desk = Sit();
    desk.Charcoal(1);
    Type(desk, "Buy coke");

    Press(desk, "enter");

    Assert.Equal(1, desk.Server.OpenCount);
    Assert.Equal(("", ""), desk.Open.Dialog.Typed);
  }

  // Fails when the text is compared with the tree's draft on closing: the old title starts a new draft.
  [Fact]
  public void Closing_right_after_entering_starts_no_new_draft() {
    using Desk desk = Sit();
    AddBearings(desk, 1);
    desk.Charcoal(1);
    Type(desk, "Bearings");
    desk.Open.Press("enter");

    desk.Open.Dialog.OnGuiClosed();

    Assert.Equal(1, desk.Server.OpenCount);
    Assert.Null(desk.Draft);
  }

  // Fails when text typed and not entered is lost on closing or on a tab change, or sent again unchanged.
  [Fact]
  public void Typed_text_is_kept_by_a_tab_change_and_by_closing() {
    using Desk desk = Sit();
    Type(desk, "Bearings");
    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    Assert.Equal("Bearings", desk.Draft!.Title);
    desk.Sync(World);
    Tab(desk.Open, GuiDialogLedger.BillTab);
    Assert.Equal(
      "Bearings",
      desk.Open.Composer.GetTextInput("title").GetText()
    );

    Type(desk, "Bearings", "two");
    desk.Open.Dialog.OnGuiClosed();
    Assert.Equal("two", desk.Draft!.Note);
    Assert.Equal(2, desk.Sent.Count);
    desk.Sync(World);

    Reopen(desk);
    Assert.Equal(("Bearings", "two"), desk.Open.Dialog.Typed);
    desk.Open.Dialog.OnGuiClosed();
    Assert.Equal(2, desk.Sent.Count);
  }

  // Fails when a tree that comes while the player types rewrites the inputs, or a redraw scrolls the bill back.
  [Fact]
  public void A_change_of_the_book_keeps_the_typed_text_and_the_scroll() {
    using Desk desk = Sit();
    AddBearings(desk, 1);
    AddCanals(desk, 4);
    Type(desk, "Bear");
    LedgerRowsPane bill = Rows(desk, "bill");
    bill.Scrollbar!.CurrentYPosition = 40;
    bill.ScrollOffset = 40;

    desk.Server.AddHead(desk.Bob, desk.Draft!.Heads[0].Code, 5);
    desk.Sync(World);

    Assert.Equal(("Bear", ""), desk.Open.Dialog.Typed);
    Assert.Equal(40, bill.ScrollOffset, 0.5);
    Assert.Equal(40, bill.Scrollbar.CurrentYPosition, 0.5);
    Assert.Equal(1, desk.Draft.Heads[0].Count);
    Assert.Equal(2, Rows(desk, "heads").Count);
  }

  // Fails when another player's entered order is taken for this player's: his typed text is cleared.
  [Fact]
  public void Another_players_order_clears_nothing_here() {
    using Desk desk = Sit();
    AddBearings(desk, 1);
    Type(desk, "Mine");
    Press(desk, "enter");
    desk.Charcoal(1);
    desk.Server.SetText(desk.Bob, "His", "");
    desk.Server.Enter(desk.Bob);
    desk.Sync(World);

    Assert.Equal(1, desk.Server.OpenCount);
    Assert.Equal(("Mine", ""), desk.Open.Dialog.Typed);
    Assert.Equal(1, Rows(desk, "heads").Count);
  }

  // Fails when Clear leaves the draft or the inputs, or either button is offered with nothing to write.
  [Fact]
  public void Clear_empties_the_draft_and_the_inputs() {
    using Desk desk = Sit();
    Assert.False(Live(desk, "enter"));
    Assert.False(Live(desk, "clear"));
    Type(desk, "Bearings");
    Assert.True(Live(desk, "enter"));
    Press(desk, "clear");
    Assert.Equal(("", ""), desk.Open.Dialog.Typed);
    Type(desk, "Bearings");
    AddBearings(desk, 1);

    Press(desk, "clear");

    Assert.Null(desk.Draft);
    Assert.Equal(("", ""), desk.Open.Dialog.Typed);
    Assert.Empty(Rows(desk, "heads").Rows);
    Assert.False(Live(desk, "enter"));
    Assert.False(Live(desk, "clear"));
  }

  // Fails when a product whose item is gone leaves a blank row or throws.
  [Fact]
  public void A_product_whose_item_is_gone_reads_its_code() {
    using Desk desk = Sit();
    var log = new RecordingLogger();
    log.Expect(EnumLogType.Warning, "iiex:goneforever");
    desk.Open.Rig.Api.World.Logger.Returns(log);
    desk.Load("iiex:goneforever");
    desk.Server.AddHead(desk.Ann, "iiex:goneforever", 2);
    desk.Sync(World);
    string gone = "iiex:goneforever: " + Lang.Get("exlib:bill-noroute");

    Assert.Equal([gone], Texts(desk, "heads"));
    Assert.Contains(gone, Texts(desk, "bill"));

    desk.Charcoal(1);
    Press(desk, "enter");
    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    Assert.Equal(["1. " + gone], Texts(desk, "orders"));
  }

  // Fails when a bill the engine fails on goes on saying that it is being read.
  [Fact]
  public void A_bill_that_fails_stops_saying_it_is_being_read() {
    using Desk desk = Sit();
    var log = new RecordingLogger();
    log.Expect(EnumLogType.Error, "Ledger: reading");
    desk.Open.Rig.Api.World.Logger.Returns(log);
    var head = new TreeAttribute();
    head.SetString("code", BearingProduct().Collectible.Code.ToString());
    var tree = new TreeAttribute();
    tree.GetOrAddTreeAttribute("drafts")["0"] = new TreeAttribute {
      ["uid"] = new StringAttribute("ann"),
      // One product on two lines: the read throws on the second.
      ["heads"] = new TreeAttribute { ["0"] = head, ["1"] = head.Clone() },
    };
    desk.Client.Book.FromTree(tree, World);

    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    Tab(desk.Open, GuiDialogLedger.BillTab);

    Assert.Equal(2, Rows(desk, "heads").Count);
    Assert.Equal("", Rows(desk, "bill").EmptyText);
  }

  // Fails when a click on the list shows another order than the one under the pointer.
  [Fact]
  public void A_click_on_an_order_shows_it() {
    using Desk desk = Sit();
    ThreeOrders(desk);
    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    Assert.Equal(3, desk.Open.Dialog.Order);
    Assert.Equal(["3. Buy coke before the next heat"], Texts(desk, "order"));
    Assert.Equal(
      [
        Lang.Get("iiex:ledger-by", "Annabel Smithson"),
        Lang.Get("iiex:ledger-takenby", "Annabel Smithson"),
        Lang.Get("iiex:ledger-by", "Annabel Smithson"),
      ],
      Rows(desk, "orders").Rows.Select(r => r.Second)
    );

    Click(desk, "orders", 0);

    Assert.Equal(1, desk.Open.Dialog.Order);
    Assert.Equal(0, Rows(desk, "orders").Selected);
    Assert.StartsWith("1. ", Texts(desk, "order")[0]);
  }

  // Fails when the wheel over a pane turns the first scrollbar of the window instead of the pane's own.
  [Fact]
  public void The_wheel_scrolls_the_pane_under_the_pointer() {
    using Desk desk = Sit();
    AddBearings(desk, 1);
    AddCanals(desk, 4);
    LedgerRowsPane bill = Rows(desk, "bill");
    desk.Open.Rig.Api.Input.MouseX.Returns((int)bill.Bounds.absX + 10);
    desk.Open.Rig.Api.Input.MouseY.Returns((int)bill.Bounds.absY + 10);

    desk.Open.Composer.OnMouseWheel(
      new MouseWheelEventArgs { delta = -1, deltaPrecise = -1 }
    );

    Assert.True(bill.ScrollOffset > 0);
    Assert.Equal(0, desk.Open.List.ScrollOffset);
  }

  private void ThreeOrders(Desk desk) {
    desk.Charcoal(8);
    AddBearings(desk, 2);
    Type(
      desk,
      new string('W', 40),
      "Cast the caps first, then bore the shells."
    );
    Press(desk, "enter");
    AddCanals(desk, 4);
    Press(desk, "enter");
    Type(desk, "", "Buy coke before the next heat");
    Press(desk, "enter");
    desk.Server.Take(desk.Ann, 2);
    desk.Sync(World);
  }

  #region Working the orders

  private const string Tick = LedgerRowsPane.TickZone;

  /// <summary>A window on the orders tab over one order of two bearings and four canals.</summary>
  private Desk Working(bool deferred = false, string locale = "en") {
    Desk desk = Sit(deferred: deferred, locale: locale);
    desk.Charcoal(8);
    AddBearings(desk, 2);
    AddCanals(desk, 4);
    Type(desk, "Mill line");
    Press(desk, "enter");
    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    return desk;
  }

  private static LedgerOrder OrderOf(Desk desk, int number = 1) =>
    desk.Server.Book.Order(number)!;

  private static string Tip(Desk desk, string key) =>
    desk.Open.Composer.GetHoverText(key + "tip").Text;

  private static bool Shown(Desk desk, string key) =>
    desk.Open.Composer.GetButton(key).Visible;

  private static string Refusal(string tail) =>
    Lang.Get("game:ingameerror-iiex-ledger-" + tail);

  private static int[] Boxes(Desk desk) =>
    [
      .. Rows(desk, "order")
        .Rows.Select((r, i) => (r, i))
        .Where(x => x.r.Ticked != null)
        .Select(x => x.i),
    ];

  private static string Done(int done, int of) =>
    Lang.Get("iiex:ledger-ticked", done, of);

  // Fails when a box sends a key without its kind or of another line, a click beside it sends anything, or a
  // heading or a byproduct has a box.
  [Fact]
  public void A_box_sends_the_key_of_its_line_and_beside_it_nothing() {
    using Desk desk = Working();
    LedgerOrder order = OrderOf(desk);
    LedgerBill bill = desk.Open.Bills.Get(order.Heads, [], () => { })!;
    Assert.Contains(
      bill.Lines,
      l => l.Line is { Kind: BillLineKind.Work } w && w.Pieces > w.Needed
    );
    string[] keys =
    [
      .. order.Heads.Select(h => "head|" + h.Code),
      .. bill
        .Lines.Select(l => l.Line)
        .OfType<BillLine>()
        .Where(l => l.Kind != BillLineKind.Byproduct)
        .Select(l => $"{l.Department}|{l.Kind}|{l.Code}"),
    ];
    int[] boxes = Boxes(desk);
    Assert.Equal(keys.Length, boxes.Length);
    desk.Sent.Clear();

    Click(desk, "order", 0, Tick);
    Click(desk, "order", boxes[0]);
    Assert.Empty(desk.Sent);

    foreach (int row in boxes)
      TickAt(desk, row);
    Assert.Equal(
      keys.Select(k => (LedgerVerb.Tick, 1, k)),
      desk.Sent.Select(r => (r.Verb, r.Number, r.Key))
    );
    desk.Sync(World);
    Assert.All(boxes, b => Assert.True(Rows(desk, "order").Rows[b].Ticked));
    Assert.Equal(
      Done(boxes.Length, boxes.Length),
      Rows(desk, "orders").Rows[0].Right
    );

    ClickSync(desk, "order", boxes[0], Tick);
    Assert.False(Rows(desk, "order").Rows[boxes[0]].Ticked);
  }

  // Fails when a tick whose line is gone is counted, or the count is shown before the bill is read.
  [Fact]
  public void The_count_is_of_the_boxes_there_are_once_the_bill_is_read() {
    using Desk desk = Working(deferred: true);
    desk.Server.Tick(desk.Ann, 1, "Bench|Work|iiex:goneforever");
    desk.Server.Tick(desk.Ann, 1, "head|" + OrderOf(desk).Heads[0].Code);
    desk.Sync(World);
    Assert.Equal("", Rows(desk, "orders").Rows[0].Right);
    Assert.Equal(Say("ledger-reading"), Texts(desk, "order")[^1]);

    desk.Open.Jobs.Drain();

    Assert.Equal(
      Done(1, Boxes(desk).Length),
      Rows(desk, "orders").Rows[0].Right
    );
  }

  // Fails when a redraw for each bill read asks again for those still waiting and so draws more than once a
  // bill, or an order that is not selected never gets its count.
  [Fact]
  public void Every_open_order_gets_its_count() {
    using Desk desk = Sit(deferred: true);
    ThreeOrders(desk);
    Tab(desk.Open, GuiDialogLedger.OrdersTab);

    desk.Open.Jobs.Drain();

    string[] counts = [.. Rows(desk, "orders").Rows.Select(r => r.Right)];
    Assert.StartsWith("0 of ", counts[0]);
    Assert.StartsWith("0 of ", counts[1]);
    Assert.NotEqual(counts[0], counts[1]);
    Assert.Equal("", counts[2]);
  }

  // Fails when the tooltip names nobody or stands on a line nobody ticked, another player's tick does not come
  // in, or the redraw scrolls either list.
  [Fact]
  public void Another_players_tick_shows_his_name_and_keeps_the_scroll() {
    using Desk ann = Working();
    for (int i = 0; i < 12; i++) {
      ann.Server.SetText(ann.Ann, $"Order {i}", "");
      ann.Server.Enter(ann.Ann);
      ann.Charcoal(8);
    }
    ann.Sync(World);
    using Desk bob = Beside(ann);
    Click(bob, "orders", 0);
    Click(ann, "orders", 0);
    int row = Boxes(bob)[1];
    foreach (string key in new[] { "orders", "order" }) {
      LedgerRowsPane pane = Rows(ann, key);
      pane.Scrollbar!.CurrentYPosition = 30;
      pane.ScrollOffset = 30;
    }

    Click(bob, "order", row, Tick);
    ann.Sync(World);

    Assert.Equal(
      [(string)Lang.Get("iiex:ledger-tickedby", "Bob")],
      Rows(ann, "order")
        .Rows.Select(r => r.Tooltip.Split('\n'))
        .Where(t => t.Contains(Lang.Get("iiex:ledger-tickedby", "Bob")))
        .Select(t => t[^1])
    );
    Assert.True(Rows(ann, "order").Rows[row].Ticked);
    Assert.StartsWith("1 of ", Rows(ann, "orders").Rows[0].Right);
    Assert.Equal(30, Rows(ann, "orders").ScrollOffset, 0.5);
    Assert.Equal(30, Rows(ann, "order").ScrollOffset, 0.5);
  }

  // Fails when Take or Release sends another verb or order, or both stand at once.
  [Fact]
  public void Take_becomes_release_and_back() {
    using Desk desk = Working();
    Assert.True(Shown(desk, "take"));
    Assert.False(Shown(desk, "release"));

    Press(desk, "take");

    Assert.Equal("ann", OrderOf(desk).TakerUid);
    Assert.Equal(
      Lang.Get("iiex:ledger-takenby", "Annabel Smithson"),
      Rows(desk, "orders").Rows[0].Second
    );
    Assert.False(Shown(desk, "take"));
    Assert.True(Shown(desk, "release"));

    Press(desk, "release");

    Assert.Equal("", OrderOf(desk).TakerUid);
    Assert.True(Shown(desk, "take"));
  }

  // Fails when the second of two players who press Take before either sees the other's takes it away from the
  // first, or goes on being offered it.
  [Fact]
  public void Two_players_take_one_order_and_the_first_has_it() {
    using Desk ann = Working();
    using Desk bob = Beside(ann);

    bob.Open.Press("take");
    ann.Open.Press("take");
    ann.Sync(World);
    bob.Sync(World);

    Assert.Equal("bob", OrderOf(ann).TakerUid);
    Assert.Equal(LedgerVerb.Take, ann.Sent[^1].Verb);
    Assert.All(
      new[] { ann, bob },
      d => {
        Assert.Equal(
          Lang.Get("iiex:ledger-takenby", "Bob"),
          Rows(d, "orders").Rows[0].Second
        );
        Assert.True(Shown(d, "release"));
        Assert.True(Live(d, "release"));
      }
    );
  }

  // Fails when a button the player may not use is live, sends its verb, or does not say why; when his taking the
  // order does not give him Complete and Release; or when a greyed button is not offered to who may.
  [Theory]
  [InlineData("bob", false, false, "take copytodraft", "complete remove")]
  [InlineData("bob", true, false, "take remove copytodraft", "complete")]
  [InlineData("bob", false, true, "release complete copytodraft", "remove")]
  [InlineData("cat", false, true, "copytodraft", "release complete remove")]
  [InlineData("cat", true, true, "release remove copytodraft", "complete")]
  [InlineData("ann", false, true, "release complete remove copytodraft", "")]
  public void The_buttons_are_greyed_by_the_players_rights(
    string uid,
    bool owner,
    bool taken,
    string live,
    string grey
  ) {
    using Desk ann = Working();
    if (taken)
      ann.Server.Take(ann.Bob, 1);
    using Desk desk = Beside(ann, uid, owner);

    string[] greyed = grey.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    foreach (string key in live.Split(' ')) {
      Assert.True(Shown(desk, key), key);
      Assert.True(Live(desk, key), key);
      Assert.Equal(
        key == "copytodraft" ? Say("ledger-copyhint") : "",
        Tip(desk, key)
      );
    }
    foreach (string key in greyed) {
      Assert.True(Shown(desk, key), key);
      Assert.False(Live(desk, key), key);
      Assert.Equal(
        Refusal(key == "complete" ? "notworker" : "notyours"),
        Tip(desk, key)
      );
      desk.Open.Press(key);
    }
    Assert.Empty(desk.Sent);
    Assert.NotNull(OrderOf(ann));
  }

  // Fails when Complete sends another verb, the shown order is lost when it goes to the history, or an entry
  // there has boxes, a count, Take, Release or Complete.
  [Fact]
  public void Completing_moves_the_order_to_the_history_and_shows_it_there() {
    using Desk desk = Working();
    IGameCalendar calendar = desk.Open.Rig.Api.World.Calendar;
    ClickSync(desk, "order", Boxes(desk)[0], Tick);
    Press(desk, "take");
    double began = desk.Server.Api.World.Calendar.TotalDays;
    desk.AdvanceDays(2);
    calendar.TotalDays.Returns(began + 2);
    calendar.ElapsedDays.Returns(2);

    Press(desk, "complete");

    Assert.True(OrderOf(desk).Done);
    Assert.True(desk.Open.Dialog.History);
    Assert.Equal(1, desk.Open.Dialog.Order);
    LedgerRow entry = Assert.Single(Rows(desk, "orders").Rows);
    Assert.Equal("1. Mill line", entry.Text);
    Assert.Equal(
      Lang.Get("iiex:ledger-completedby", "Annabel Smithson", 3),
      entry.Second
    );
    Assert.Equal("", entry.Right);
    Assert.Empty(Boxes(desk));
    Assert.True(Rows(desk, "order").Count > 4);
    Assert.All(
      new[] { "take", "release", "complete" },
      key => Assert.False(Shown(desk, key))
    );
    Assert.True(Live(desk, "remove"));
    Assert.True(Live(desk, "copytodraft"));

    desk.Sent.Clear();
    Click(desk, "order", 1, Tick);
    Assert.Empty(desk.Sent);
  }

  // Fails when an order another player completes leaves this player's pane empty, or a press on Remove in the
  // history deletes another order than the one shown.
  [Fact]
  public void An_order_completed_by_another_is_followed_to_the_history() {
    using Desk ann = Working();
    ann.Server.SetText(ann.Ann, "Second", "");
    ann.Server.Enter(ann.Ann);
    ann.Sync(World);
    ann.Server.Take(ann.Bob, 1);
    using Desk bob = Beside(ann);
    Click(bob, "orders", 0);
    Click(ann, "orders", 0);

    bob.Open.Press("complete");
    ann.Sync(World);

    Assert.True(ann.Open.Dialog.History);
    Assert.StartsWith("1. ", Texts(ann, "order")[0]);

    Press(ann, "remove");
    Assert.Null(ann.Server.Book.Order(1));
    Assert.NotNull(ann.Server.Book.Order(2));
  }

  // Fails when the next order is selected once the shown one is removed: a second press deletes it too.
  [Fact]
  public void An_order_removed_while_shown_leaves_nothing_selected() {
    using Desk ann = Working();
    ann.Server.SetText(ann.Ann, "Second", "");
    ann.Server.Enter(ann.Ann);
    ann.Sync(World);
    Click(ann, "orders", 0);
    using Desk bob = Beside(ann);
    Click(bob, "orders", 0);

    Press(ann, "remove");
    Press(ann, "remove");
    bob.Sync(World);

    Assert.Equal("Second", Assert.Single(ann.Server.Book.Open).Title);
    Assert.All(
      new[] { ann, bob },
      d => {
        Assert.Equal(0, d.Open.Dialog.Order);
        Assert.Equal(-1, Rows(d, "orders").Selected);
        Assert.Equal(1, Rows(d, "orders").Count);
        Assert.Empty(Rows(d, "order").Rows);
        Assert.All(
          new[] { "take", "complete", "remove", "copytodraft" },
          key => {
            Assert.False(Live(d, key), key);
            Assert.Equal("", Tip(d, key));
          }
        );
      }
    );

    Click(ann, "orders", 0);
    Assert.Equal(2, ann.Open.Dialog.Order);
    Assert.True(Live(ann, "remove"));
  }

  // Fails when Open or History lists the other's orders, History lists the oldest completed first, a press on the
  // one already on turns it off, or the selection of one list is kept in the other.
  [Fact]
  public void Open_and_history_list_their_own_orders() {
    using Desk desk = Sit();
    ThreeOrders(desk);
    desk.Server.Complete(desk.Ann, 2);
    desk.Sync(World);
    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    Assert.Equal(["1. ", "3. "], Numbers());
    Assert.Equal((true, false), On());

    Toggle("open");
    Assert.Equal((true, false), On());
    Assert.Equal(3, desk.Open.Dialog.Order);

    Toggle("history");
    Assert.Equal((false, true), On());
    Assert.Equal(["2. "], Numbers());
    Assert.Equal(2, desk.Open.Dialog.Order);

    Toggle("open");
    Assert.Equal(["1. ", "3. "], Numbers());
    Assert.Equal(1, desk.Open.Dialog.Order);

    desk.Server.Complete(desk.Ann, 3);
    desk.Sync(World);
    Assert.Equal(["1. "], Numbers());
    Toggle("history");
    Assert.Equal(["3. ", "2. "], Numbers());
    Assert.Equal(3, desk.Open.Dialog.Order);

    string[] Numbers() => [.. Texts(desk, "orders").Select(t => t[..3])];

    (bool, bool) On() =>
      (
        desk.Open.Composer.GetToggleButton("open").On,
        desk.Open.Composer.GetToggleButton("history").On
      );

    void Toggle(string key) {
      GuiElementToggleButton button = desk.Open.Composer.GetToggleButton(key);
      button.OnMouseDownOnElement(
        desk.Open.Rig.Api,
        new MouseEvent(
          (int)button.Bounds.absX + 5,
          (int)button.Bounds.absY + 5,
          EnumMouseButton.Left,
          0
        )
      );
    }
  }

  // Fails when the copy does not go to the bill tab, goes into the author's draft, or an order without products
  // is offered.
  [Fact]
  public void Copy_to_draft_fills_the_copiers_draft_on_the_bill_tab() {
    using Desk ann = Working();
    ann.Server.SetText(ann.Ann, "Buy coke", "");
    ann.Server.Enter(ann.Ann);
    using Desk bob = Beside(ann);
    Click(bob, "orders", 1);
    Assert.False(Live(bob, "copytodraft"));
    Assert.Equal("", Tip(bob, "copytodraft"));
    Click(bob, "orders", 0);

    Press(bob, "copytodraft");

    Assert.Equal(GuiDialogLedger.BillTab, bob.Open.Dialog.Tab);
    Assert.Equal(OrderOf(ann).Heads, bob.Draft!.Heads);
    Assert.Equal(2, Rows(bob, "heads").Count);
    Assert.Null(ann.Draft);
    Assert.Equal(2, ann.Server.OpenCount);
  }

  // Fails when the window opens on the bill tab or the first order again, or selects an order in the place of a
  // remembered one that is gone.
  [Fact]
  public void The_tab_and_the_order_come_back_on_reopening() {
    using Desk desk = Sit();
    ThreeOrders(desk);
    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    Click(desk, "orders", 1);
    desk.Open.Dialog.OnGuiClosed();
    Reopen(desk);
    Assert.Equal(GuiDialogLedger.OrdersTab, desk.Open.Dialog.Tab);
    Assert.Equal(2, desk.Open.Dialog.Order);
    Assert.Equal(1, Rows(desk, "orders").Selected);

    Press(desk, "complete");
    desk.Open.Dialog.OnGuiClosed();
    Reopen(desk);
    Assert.True(desk.Open.Dialog.History);
    Assert.Equal(2, desk.Open.Dialog.Order);

    desk.Open.Dialog.OnGuiClosed();
    desk.Server.Remove(desk.Ann, 2);
    desk.Sync(World);
    Reopen(desk);
    Assert.Equal(0, desk.Open.Dialog.Order);
    Assert.Equal(2, Rows(desk, "orders").Count);
  }

  // Fails when Reopen leaves the window it replaces open: the last one closed puts the first one's language back, and
  // every later test of the process reads shipped text for a key.
  [Fact]
  public void A_reopened_desk_gives_back_the_language_and_the_scale_it_found() {
    ITranslationService language = Vintagestory
      .API
      .Config
      .Lang
      .AvailableLanguages["en"];
    float scale = RuntimeEnv.GUIScale;

    using (Desk desk = Sit(scale: 1.5f)) {
      Assert.NotSame(
        language,
        Vintagestory.API.Config.Lang.AvailableLanguages["en"]
      );
      Reopen(desk, scale: 2f);
      Reopen(desk, scale: 2f);
    }

    Assert.Same(
      language,
      Vintagestory.API.Config.Lang.AvailableLanguages["en"]
    );
    Assert.Equal(scale, RuntimeEnv.GUIScale);
  }

  // Fails when the order just entered or completed is selected out of sight at the end of a long list.
  [Fact]
  public void The_selected_order_is_scrolled_into_sight() {
    using Desk desk = Sit();
    desk.Charcoal(40);
    for (int i = 0; i < 20; i++) {
      Type(desk, $"Order {i}");
      Press(desk, "enter");
    }

    Tab(desk.Open, GuiDialogLedger.OrdersTab);

    LedgerRowsPane pane = Rows(desk, "orders");
    Assert.Equal(19, pane.Selected);
    Assert.Equal(
      pane.TotalHeight - pane.Bounds.InnerHeight,
      pane.ScrollOffset,
      1.0
    );
    Assert.Equal(pane.ScrollOffset, pane.Scrollbar!.CurrentYPosition, 0.5);

    Click(desk, "orders", 18);
    Assert.Equal(19, desk.Open.Dialog.Order);
  }

  // Fails when the text at the right narrows the first line of a row with two, or is drawn beside that line.
  [Fact]
  public void The_text_at_the_right_stands_on_the_second_line() {
    const string Name = "A title that fills most of one row of it";
    var (rig, pane, _, composer) = Pane([
      new([], Name, "By Ann", "12 of 45 done"),
      Plain(Name, "By Ann"),
      new([], "a", "", "12 of 45 done"),
    ]);
    using WindowRig _ = rig;

    using WindowFrame frame = rig.Render(composer);

    Assert.Equal(pane.RowHeight(1), pane.RowHeight(0), 0.01);
    double[] right =
    [
      .. frame
        .Draws.Where(d => d.X > pane.Bounds.renderX - frame.OriginX + 200)
        .Select(d => d.Y - pane.Bounds.renderY + frame.OriginY),
    ];
    Assert.Equal(2, right.Length);
    Assert.True(right[0] > 15, $"{right[0]}");
    Assert.InRange(right[1] - pane.RowTop(2), 0, 6);
  }

  // Fails when a state of the orders tab lays a text past its box or onto a sibling.
  [Theory]
  [InlineData("ticked", "en")]
  [InlineData("ticked", "ru")]
  [InlineData("ticked", "uk")]
  [InlineData("taken", "en")]
  [InlineData("taken", "ru")]
  [InlineData("taken", "uk")]
  [InlineData("stranger", "en")]
  [InlineData("stranger", "ru")]
  [InlineData("stranger", "uk")]
  [InlineData("history", "en")]
  [InlineData("history", "ru")]
  [InlineData("history", "uk")]
  [InlineData("gone", "en")]
  [InlineData("gone", "ru")]
  [InlineData("reading", "en")]
  [InlineData("reading", "ru")]
  [InlineData("copy", "en")]
  [InlineData("copy", "ru")]
  public void The_orders_at_work_lay_out_without_findings(
    string state,
    string locale
  ) {
    using Desk desk = Working(state == "reading", locale);
    desk.Server.SetText(
      desk.Ann,
      "Bearings for the rolling mill line no. 2",
      ""
    );
    desk.Server.Enter(desk.Ann);
    desk.Sync(World);
    Desk shown = desk;
    Click(desk, "orders", 0);
    switch (state) {
      case "ticked":
        foreach (int row in Boxes(desk).Where((_, i) => i % 2 == 0))
          TickAt(desk, row);
        desk.Sync(World);
        Over("order", 8, 5 + Rows(desk, "order").RowTop(Boxes(desk)[0]));
        break;
      case "taken":
        Press(desk, "take");
        break;
      case "stranger":
        desk.Server.Take(desk.Ann, 1);
        shown = Beside(desk, locale: locale);
        Click(shown, "orders", 0);
        Over("remove", 20, 10);
        break;
      case "history":
        desk.Open.Rig.Api.World.Calendar.ElapsedDays.Returns(0);
        Press(desk, "complete");
        break;
      case "gone":
        Press(desk, "remove");
        break;
      case "copy":
        Over("copytodraft", 20, 10);
        break;
    }

    Assert.Empty(WindowLayout.Check(shown.Open.Composer));

    using WindowFrame frame = shown.Open.Rig.Render(shown.Open.Dialog, 40);
    Save(frame, $"ledger-work-{state}-{locale}");
    if (shown != desk)
      shown.Dispose();

    void Over(string key, double x, double y) {
      ElementBounds bounds = shown.Open.Composer[key].Bounds;
      shown.Open.Rig.Api.Input.MouseX.Returns((int)(bounds.absX + x));
      shown.Open.Rig.Api.Input.MouseY.Returns((int)(bounds.absY + y));
    }
  }

  private static void TickAt(Desk desk, int row) {
    LedgerRowsPane pane = Rows(desk, "order");
    float offset = pane.ScrollOffset;
    pane.ScrollOffset = (float)
      Math.Max(0, pane.RowTop(row) - ElementBounds.scaled(60));
    Click(desk, "order", row, Tick);
    pane.ScrollOffset = offset;
  }

  #endregion

  // Fails when a filled state of the window lays a text past its box or onto a sibling.
  [Theory]
  [InlineData("draft", 1f, "en")]
  [InlineData("draft", 1.5f, "en")]
  [InlineData("draft", 1f, "ru")]
  [InlineData("draft", 1f, "uk")]
  [InlineData("part", 1f, "en")]
  [InlineData("part", 1f, "ru")]
  [InlineData("part", 1f, "uk")]
  [InlineData("blank", 1f, "en")]
  [InlineData("blank", 1f, "ru")]
  [InlineData("blank", 1f, "uk")]
  [InlineData("reading", 1f, "en")]
  [InlineData("reading", 1f, "ru")]
  [InlineData("reading", 1f, "uk")]
  [InlineData("entered", 1f, "en")]
  [InlineData("entered", 1.5f, "en")]
  [InlineData("entered", 1f, "ru")]
  [InlineData("entered", 1f, "uk")]
  [InlineData("second", 1f, "en")]
  public void An_order_lays_out_without_findings(
    string state,
    float scale,
    string locale
  ) {
    using Desk desk = Sit(
      deferred: state == "reading",
      scale: scale,
      locale: locale
    );
    switch (state) {
      case "draft":
      case "part":
        AddBearings(desk, 2);
        AddCanals(desk, 4);
        Type(desk, "Bearings for the rolling mill line");
        if (state == "draft")
          break;
        LedgerRowsPane bill = Rows(desk, "bill");
        int row = bill.Rows.ToList().FindIndex(r => r.Live);
        ClickSync(desk, "bill", row);
        LedgerRowsPane heads = Rows(desk, "heads");
        LedgerZone way = heads.Rows[^1].Zones!.Single(z => z.Name == "route");
        desk.Open.Rig.Api.Input.MouseX.Returns(
          (int)(heads.Bounds.absX + way.X + 5)
        );
        desk.Open.Rig.Api.Input.MouseY.Returns(
          (int)(heads.Bounds.absY + heads.RowTop(heads.Count - 1) + 5)
        );
        break;
      case "reading":
        AddBearings(desk, 2);
        break;
      case "entered":
      case "second":
        ThreeOrders(desk);
        Tab(desk.Open, GuiDialogLedger.OrdersTab);
        Click(desk, "orders", state == "entered" ? 0 : 1);
        break;
    }

    Assert.Empty(WindowLayout.Check(desk.Open.Composer));

    using WindowFrame frame = desk.Open.Rig.Render(desk.Open.Dialog, 40);
    Save(frame, $"ledger-order-{state}-{scale:0.0}-{locale}");
  }

  // Fails when the blast furnace's lines are laid past the pane or onto each other, or the window leaves one out.
  [Theory]
  [InlineData("iiex:pig", 31, "pigs", "en")]
  [InlineData("iiex:pig", 31, "pigs", "ru")]
  [InlineData("iiex:pig", 31, "pigs", "uk")]
  [InlineData("iiex:castbearingblock", 20, "cast", "en")]
  [InlineData("iiex:castbearingblock", 20, "cast", "ru")]
  [InlineData("iiex:castbearingblock", 20, "cast", "uk")]
  public void The_blast_furnaces_lines_lay_out_without_findings(
    string code,
    int count,
    string name,
    string locale
  ) {
    using Desk desk = Sit(locale: locale);
    desk.Load(code);
    desk.Server.AddHead(desk.Ann, code, count);
    desk.Sync(World);
    Reopen(desk, locale: locale);
    LedgerBill bill = desk.Open.Bills.Get(desk.Draft!.Heads, [], () => { })!;
    string[] furnace =
    [
      .. bill
        .Lines.Where(l => l.Department == BillDepartment.BlastFurnace)
        .Select(l => l.Text),
    ];

    Assert.Equal(5, furnace.Length);
    Assert.Equal(furnace, Texts(desk, "bill").Where(t => furnace.Contains(t)));
    LedgerRowsPane pane = Rows(desk, "bill");
    int heading = bill
      .Lines.ToList()
      .FindIndex(l => l.Department == BillDepartment.BlastFurnace);
    pane.ScrollOffset = (float)
      Math.Clamp(
        pane.RowTop(heading),
        0,
        Math.Max(0, pane.TotalHeight - pane.Bounds.InnerHeight)
      );
    pane.Scrollbar!.CurrentYPosition = pane.ScrollOffset;
    Assert.Empty(WindowLayout.Check(desk.Open.Composer));

    using WindowFrame frame = desk.Open.Rig.Render(desk.Open.Dialog, 40);
    Save(frame, $"ledger-ore-{name}-{locale}");
  }

  // Fails when the order's list loses the heading of the department scrolled past, or a line that is for others shows
  // no tooltip saying so beside the pointer.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  public void A_scrolled_order_keeps_its_heading_and_a_line_says_what_it_is_for(
    string locale
  ) {
    using Desk desk = Sit(locale: locale);
    desk.Load("iiex:castbedsection");
    desk.Server.AddHead(desk.Ann, "iiex:castbedsection", 2);
    desk.Sync(World);
    Type(desk, "Beds");
    desk.Charcoal(2);
    Press(desk, "enter");
    Tab(desk.Open, GuiDialogLedger.OrdersTab);
    Click(desk, "orders", 0);
    LedgerRowsPane pane = Rows(desk, "order");
    string[] departments =
    [
      Lang.Get(ExlibLang.BillDeptBench),
      Lang.Get(ExlibLang.BillDeptSmithy),
      Lang.Get(ExlibLang.BillDeptStores),
    ];
    int heading = pane
      .Rows.ToList()
      .FindIndex(r => r.Pins && departments.Contains(r.Text));
    Assert.True(heading > 0);
    int line = Enumerable
      .Range(heading + 2, pane.Count - heading - 2)
      .First(i => pane.Rows[i].Tooltip.StartsWith(Say("ledger-for")[..6]));
    pane.ScrollOffset = (float)
      Math.Clamp(
        pane.RowTop(heading + 1),
        0,
        Math.Max(0, pane.TotalHeight - pane.Bounds.InnerHeight)
      );
    pane.Scrollbar!.CurrentYPosition = pane.ScrollOffset;
    desk.Open.Rig.Api.Input.MouseX.Returns((int)(pane.Bounds.renderX + 60));
    desk.Open.Rig.Api.Input.MouseY.Returns(
      (int)(pane.Bounds.renderY + pane.RowTop(line) - pane.ScrollOffset + 5)
    );

    using WindowFrame frame = desk.Open.Rig.Render(desk.Open.Dialog, 40);

    Save(frame, $"ledger-marks-order-{locale}");
    Assert.Contains(
      frame.Draws,
      d =>
        Math.Abs(
          d.Y - (pane.Bounds.renderY - frame.OriginY + ElementBounds.scaled(3))
        ) < 1
        && d.X < pane.Bounds.renderX - frame.OriginX + ElementBounds.scaled(10)
    );
  }

  #endregion

  // Fails when a right-click on the built ledger does not open the window.
  [Fact]
  public void The_ledger_creates_this_window() {
    using WindowRig rig = WindowTestRig.Open(World, 1f, "en", null);
    var ledger = new BlockEntityLedger { Pos = new BlockPos(0, 1, 0) };

    object? dialog = typeof(BlockEntityLedger)
      .GetMethod(
        "CreateDialog",
        System.Reflection.BindingFlags.NonPublic
          | System.Reflection.BindingFlags.Instance
      )!
      .Invoke(ledger, [rig.Api]);

    var window = Assert.IsType<GuiDialogLedger>(dialog);
    window.Dispose();
  }
}

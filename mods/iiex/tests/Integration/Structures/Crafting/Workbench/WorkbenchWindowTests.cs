using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The bench window composed on the offline window rig, as it is laid out at each GUI scale with
/// and without a diagram in the slot.</summary>
[Collection(ItemViewsCollection.Name)]
public class WorkbenchWindowTests(
  WorkbenchWindowTests.WindowWorld shared,
  ITestOutputHelper output
) : IClassFixture<WorkbenchWindowTests.WindowWorld> {
  /// <summary>The loaded game and its recipes, shared by every case.</summary>
  public sealed class WindowWorld : IDisposable {
    public TestWorld World { get; } = CraftWalkGuards.LoadWithRecipes();

    public void Dispose() => World.Dispose();
  }

  private const string Canal = "iiex:diagram-molten-canal";
  private const string Flask = "iiex:diagram-molten-smallflask";

  /// <summary>Where the renders are written when set; the shared build output folder otherwise.</summary>
  private static string OutDir =>
    Environment.GetEnvironmentVariable("EXMOD_WINDOW_OUT")
    ?? Path.Combine(AppContext.BaseDirectory, "window-renders");

  private IWorldAccessor World => shared.World.World;

  private int RowOf(string diagram, string recipe) =>
    WorkbenchPatterns
      .Groups(World, diagram)
      .ToList()
      .FindIndex(g => g.Any(r => r.Name.ToString() == recipe));

  private GuiDialogWorkbench Open(
    WindowRig rig,
    bool diagram,
    int chosen,
    string code = Canal
  ) {
    var pos = new BlockPos(0, 1, 0);
    var bench = new BlockEntityWorkbench {
      Pos = pos,
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:crafting-workbench-n",
        100
      ),
    };
    shared.World.Place(pos, bench.Block, bench);
    shared.World.Initialize(bench);
    if (diagram)
      bench.Inventory[BlockEntityWorkbench.DiagramSlot].Itemstack =
        new ItemStack(World.GetItem(new AssetLocation(code)), 1);

    var inventories = new Dictionary<string, IInventory>();
    EntityPlayer entity = TestPlayer.Create(shared.World).Player.Entity;
    List<GridRecipe> recipes = World.GridRecipes;
    var items = World.Items;
    var blocks = World.Blocks;
    var collectibles = World.Collectibles;
    var player = Substitute.For<IClientPlayer>();
    player.InventoryManager.Inventories.Returns(inventories);
    player.Entity.Returns(entity);
    IClientWorldAccessor world = (IClientWorldAccessor)rig.Api.World;
    var accessor = Substitute.For<IBlockAccessor>();
    accessor.GetBlockEntity<BlockEntityWorkbench>(pos).Returns(bench);
    world.BlockAccessor.Returns(accessor);
    world.Api.ObjectCache.Returns([]);
    world.Player.Returns(player);
    world.GridRecipes.Returns(recipes);
    world.Items.Returns(items);
    world.Blocks.Returns(blocks);
    world.Collectibles.Returns(collectibles);
    world
      .GetItem(Arg.Any<AssetLocation>())
      .Returns(c => World.GetItem(c.Arg<AssetLocation>()));
    world
      .GetBlock(Arg.Any<AssetLocation>())
      .Returns(c => World.GetBlock(c.Arg<AssetLocation>()));
    world
      .SearchItems(Arg.Any<AssetLocation>())
      .Returns(call => World.SearchItems(call.Arg<AssetLocation>()));

    var dialog = new GuiDialogWorkbench(
      "Vice Bench",
      bench.Inventory,
      pos,
      rig.Api
    );
    if (chosen >= 0)
      typeof(GuiDialogWorkbench)
        .GetMethod(
          "OnListSelected",
          System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.NonPublic
        )!
        .Invoke(dialog, [chosen]);
    return dialog;
  }

  private static void Langs(WindowRig rig, string lang) {
    rig.LoadLang(
      "game",
      Path.Combine(
        VsAssemblyResolver.InstallPath!,
        "assets",
        "game",
        "lang",
        $"{lang}.json"
      )
    );
    rig.LoadLang(
      "exlib",
      Path.Combine(RepoPaths.Assets("exlib"), "lang", $"{lang}.json")
    );
    rig.LoadLang(
      "iiex",
      Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{lang}.json")
    );
  }

  // Fails when a Makes name wraps, the Work label breaks, an element overlaps or leaves the dialog,
  // or a shipped language's text overflows its box.
  [Theory]
  [InlineData(1f, false, -1, "empty", "en")]
  [InlineData(1f, false, -1, "empty", "ru")]
  [InlineData(1f, false, -1, "empty", "uk")]
  [InlineData(1f, true, -1, "canal", "en")]
  [InlineData(1f, true, -1, "canal", "ru")]
  [InlineData(1f, true, -1, "canal", "uk")]
  [InlineData(1f, true, 0, "straight", "en")]
  [InlineData(1f, true, 0, "straight", "ru")]
  [InlineData(1f, true, 0, "straight", "uk")]
  [InlineData(1.5f, false, -1, "empty", "en")]
  [InlineData(1.5f, false, -1, "empty", "ru")]
  [InlineData(1.5f, false, -1, "empty", "uk")]
  [InlineData(1.5f, true, -1, "canal", "en")]
  [InlineData(1.5f, true, -1, "canal", "ru")]
  [InlineData(1.5f, true, -1, "canal", "uk")]
  [InlineData(1.5f, true, 0, "straight", "en")]
  [InlineData(1.5f, true, 0, "straight", "ru")]
  [InlineData(1.5f, true, 0, "straight", "uk")]
  public void The_window_lays_out_without_findings(
    float scale,
    bool diagram,
    int chosen,
    string name,
    string lang
  ) {
    int width = scale > 1f ? 1920 : 1366;
    int height = scale > 1f ? 1080 : 768;
    using var rig = new WindowRig(scale, width, height);
    Langs(rig, lang);
    GuiDialogWorkbench dialog = Open(rig, diagram, chosen);
    GuiComposer composer = dialog.SingleComposer;

    Directory.CreateDirectory(OutDir);
    var pane = (StationListPane)composer["list"];
    List<WindowDraw> rows;
    using (WindowFrame frame = rig.Render(dialog, margin: 20)) {
      frame.Save(Path.Combine(OutDir, $"bench-{scale}-{name}-{lang}.png"));
      double textX =
        pane.Bounds.renderX + GuiElement.scaled(38) - frame.OriginX;
      rows =
      [
        .. frame.Draws.Where(d =>
          d.Kind == "texture"
          && Math.Abs(d.X - textX) < 1
          && d.Y >= pane.Bounds.renderY - frame.OriginY - 1
          && d.Y < pane.Bounds.renderY + pane.Bounds.OuterHeight - frame.OriginY
        ),
      ];
    }

    IReadOnlyList<string> findings = WindowLayout.Check(composer);
    Assert.True(findings.Count == 0, string.Join("\n", findings));
    Assert.True(
      composer.Bounds.OuterWidth <= width,
      "the window is wider than the screen"
    );
    Assert.True(
      composer.Bounds.OuterHeight <= height,
      "the window is taller than the screen"
    );

    if (diagram)
      Assert.NotEmpty(rows);
    Assert.All(
      rows,
      d =>
        Assert.True(
          d.Height < GuiElement.scaled(StationListPane.RowFontSize) * 1.8,
          $"a Makes row is drawn {d.Height:0.#} tall, more than one line"
        )
    );
    var text = new TextDrawUtil();
    GuiElementDynamicText worked = composer.GetDynamicText("worked");
    double workedHeight = text.GetMultilineTextHeight(
      CairoFont.WhiteDetailText(),
      Lang.Get("iiex:workbench-worked"),
      worked.Bounds.InnerWidth
    );
    Assert.True(
      workedHeight <= worked.Bounds.InnerHeight,
      $"the worked line is {workedHeight:0.#} tall in a {worked.Bounds.InnerHeight:0.#} box"
    );
    double emptyHeight = text.GetMultilineTextHeight(
      pane.Font,
      Lang.Get("iiex:workbench-nodiagram"),
      pane.Bounds.InnerWidth
    );
    Assert.True(
      emptyHeight <= pane.Bounds.InnerHeight,
      "the empty-slot text is taller than the list"
    );
    foreach (
      StationListEntry entry in GuiDialogWorkbench.ListEntries(
        World,
        diagram ? Canal : null
      )
    )
      foreach (ItemStack stack in entry.Stacks)
        Assert.True(
          text.Lineize(
            pane.Font,
            StationListPane.RowText(stack),
            pane.TextWidth
          ).Length == 1,
          $"the Makes row \"{StationListPane.RowText(stack)}\" wraps"
        );
  }

  private const string Puddling = "iiex:diagram-furnace-puddlinghearth";

  private static void Choose(GuiDialogWorkbench dialog, int row) =>
    typeof(GuiDialogWorkbench)
      .GetMethod(
        "OnListSelected",
        System.Reflection.BindingFlags.Instance
          | System.Reflection.BindingFlags.NonPublic
      )!
      .Invoke(dialog, [row]);

  // Fails when a row's hint or step text overflows its box or runs into what stands below it.
  [Theory]
  [InlineData(1f, "en")]
  [InlineData(1f, "ru")]
  [InlineData(1f, "uk")]
  [InlineData(1.5f, "en")]
  [InlineData(1.5f, "ru")]
  [InlineData(1.5f, "uk")]
  public void Every_puddling_row_lays_out_without_findings(
    float scale,
    string lang
  ) {
    int width = scale > 1f ? 1920 : 1366;
    int height = scale > 1f ? 1080 : 768;
    using var rig = new WindowRig(scale, width, height);
    Langs(rig, lang);
    GuiDialogWorkbench dialog = Open(rig, true, -1, Puddling);
    int rows = GuiDialogWorkbench.ListEntries(World, Puddling).Count;

    Assert.True(rows > 1);
    for (int i = 0; i < rows; i++) {
      Choose(dialog, i);
      IReadOnlyList<string> findings = WindowLayout.Check(
        dialog.SingleComposer
      );
      Assert.True(
        findings.Count == 0,
        $"row {i}: {string.Join("\n", findings)}"
      );
      Assert.True(dialog.SingleComposer.Bounds.OuterHeight <= height);
    }
  }

  // Fails when a side box does not grow with its text, the bottom line or the dialog stays put under the
  // grown column, or either stays grown after the text is gone.
  [Theory]
  [InlineData(1f)]
  [InlineData(1.5f)]
  public void The_side_column_grows_with_its_wrapped_texts(float scale) {
    using var rig = new WindowRig(scale, 1920, 1080);
    Langs(rig, "en");
    string long_ = string.Join(" ", Enumerable.Repeat("hammer", 30));
    string file = Path.Combine(
      Path.GetTempPath(),
      $"bench-long-{Guid.NewGuid():N}.json"
    );
    File.WriteAllText(
      file,
      $$"""
      {
        "workbench-worked": "{{long_}}",
        "craftstep-furnace-puddlinghearth-1": "{{long_}}"
      }
      """
    );
    rig.LoadLang("iiex", file);
    File.Delete(file);
    GuiDialogWorkbench dialog = Open(rig, true, -1, Puddling);
    GuiComposer composer = dialog.SingleComposer;
    double shortDialog = composer.Bounds.OuterHeight;
    double shortBottom = composer.GetDynamicText("description").Bounds.fixedY;
    dialog.Inventory[0].Itemstack = new ItemStack(
      World.GetItem(new AssetLocation("iiex:cast-puddlinghearth-sides")),
      1
    );
    Choose(dialog, 0);

    Assert.Equal(long_, composer.GetDynamicText("worked").Text);
    Assert.StartsWith(long_, composer.GetDynamicText("step0").Text);
    IReadOnlyList<string> findings = WindowLayout.Check(composer);
    Assert.True(findings.Count == 0, string.Join("\n", findings));
    Assert.True(composer.Bounds.OuterHeight > shortDialog);

    dialog.Inventory[0].Itemstack = null;
    Choose(dialog, 1);

    Assert.Equal(
      shortBottom,
      composer.GetDynamicText("description").Bounds.fixedY
    );
    Assert.Equal(shortDialog, composer.Bounds.OuterHeight);
  }

  // Fails when the hint shows without a diagram, stays once a row is chosen, or is absent with a diagram and
  // nothing chosen.
  [Fact]
  public void The_window_asks_for_a_choice_until_a_row_is_chosen() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    string hint = Lang.Get("iiex:workbench-choose");
    Assert.Equal("Choose what to make from the list.", hint);

    string Worked(GuiDialogWorkbench d) =>
      d.SingleComposer.GetDynamicText("worked").Text;

    Assert.Equal("", Worked(Open(rig, false, -1)));
    Assert.Equal(hint, Worked(Open(rig, true, -1)));
    Assert.Equal("", Worked(Open(rig, true, 0)));
  }

  private void Picture(WindowRig rig, GuiDialogWorkbench dialog, string name) {
    var pane = (StationListPane)dialog.SingleComposer["list"];
    double cell = GuiElement.scaled(StationListPane.CellHeight);
    WindowTestRig.MouseAt(
      rig,
      pane.Bounds.absX + 20,
      pane.Bounds.absY + cell + 5
    );
    Directory.CreateDirectory(OutDir);
    using WindowFrame frame = rig.Render(dialog, margin: 20);
    frame.Save(Path.Combine(OutDir, name + ".png"));
  }

  // Fails when the window does not render with the mouse over its second row.
  [Theory]
  [InlineData(-1, "bench-hover-nothing-chosen")]
  [InlineData(0, "bench-hover-chosen")]
  public void The_window_renders_with_the_mouse_over_a_row(
    int chosen,
    string name
  ) {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    Picture(rig, Open(rig, true, chosen), name);
    Assert.True(File.Exists(Path.Combine(OutDir, name + ".png")));
  }

  // Fails when a row is filled without the mouse over it, or the row under the mouse is not: the fill is on
  // the row below the pointer only, and none while the mouse is outside the pane.
  [Fact]
  public void The_row_under_the_mouse_is_filled_and_none_outside_the_pane() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, -1);
    var pane = (StationListPane)dialog.SingleComposer["list"];
    double cell = GuiElement.scaled(StationListPane.CellHeight);

    IReadOnlyList<float> Frame(double x, double y) {
      WindowTestRig.MouseAt(rig, x, y);
      return WindowTestRig.HoverFills(
        rig,
        () => rig.Render(dialog, margin: 20).Dispose()
      );
    }

    Assert.Equal(
      [(float)(pane.Bounds.renderY + cell)],
      Frame(pane.Bounds.absX + 20, pane.Bounds.absY + cell + 5)
    );
    Assert.Empty(
      Frame(
        pane.Bounds.absX + pane.Bounds.OuterWidth + 30,
        pane.Bounds.absY + 5
      )
    );
    Assert.Empty(Frame(pane.Bounds.absX + 20, pane.Bounds.absY - 10));
    Assert.Empty(
      Frame(
        pane.Bounds.absX + 20,
        pane.Bounds.absY + pane.Bounds.OuterHeight + 10
      )
    );
  }

  // Fails when the list is drawn without its sunk border or the border is cut close to the rows.
  [Fact]
  public void The_list_sits_in_a_border() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, -1);
    ElementBounds pane = dialog.SingleComposer["list"].Bounds;
    double edge = GuiElement.scaled(3) - 0.5;

    Assert.Contains(
      WindowTestRig.Insets(dialog.SingleComposer),
      i =>
        i.absX <= pane.absX - edge
        && i.absY <= pane.absY - edge
        && i.absX + i.OuterWidth >= pane.absX + pane.OuterWidth + edge
        && i.absY + i.OuterHeight >= pane.absY + pane.OuterHeight + edge
    );
  }

  // Fails when the list's border is not flush with its scrollbar (mutation: the scrollbar 187 tall).
  [Theory]
  [InlineData(1f)]
  [InlineData(1.5f)]
  public void The_list_and_its_scrollbar_are_one_box(float scale) {
    using var rig = new WindowRig(scale, 1920, 1080);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0);
    var box = WindowTestRig.Box(dialog.SingleComposer, "list", "listscroll");
    Assert.Equal(
      dialog.SingleComposer.GetSlotGrid("diagram").Bounds.absX,
      box.Left,
      2
    );
    if (scale > 1f)
      return;
    using WindowFrame frame = rig.Render(dialog, margin: 20);
    frame.Save(Path.Combine(OutDir, "bench-aligned.png"));
  }

  private IReadOnlyList<WorkbenchCell> Shadows(
    GuiDialogWorkbench dialog,
    string code = Canal,
    int chosen = 0
  ) =>
    WorkbenchPatterns.Cells(
      WorkbenchPatterns.Groups(World, code)[chosen][0],
      [
        .. Enumerable
          .Range(0, BlockEntityWorkbench.GridSlots)
          .Select(i => dialog.Inventory[i]),
      ],
      World
    );

  private static ElementBounds Cell(GuiDialogWorkbench dialog, int slot) =>
    dialog.SingleComposer.GetSlotGrid("grid").SlotBounds[slot];

  // Fails when a shadow hovers nothing, or its hover stays once the mouse is on a cell with no shadow or the
  // window is closed (mutations: Offer returning false; Clear leaving the slot).
  [Fact]
  public void A_shadow_hovers_its_stack_until_the_mouse_or_the_window_goes() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(rig, dialog);
    WorkbenchCell cell = Shadows(dialog).First(c => c.Shows != null);
    int bare = Enumerable
      .Range(0, BlockEntityWorkbench.GridSlots)
      .Except(Shadows(dialog).Select(c => c.Slot))
      .First();

    mouse.Move(Cell(dialog, cell.Slot));
    Assert.Equal(cell.Shows!.Collectible.Code, mouse.Hovered!.Collectible.Code);
    Assert.False(mouse.Slots.CurrentHoveredSlot.CanTake());
    Assert.False(mouse.Slots.CurrentHoveredSlot.CanHold(mouse.Cursor));

    mouse.Move(Cell(dialog, bare));
    Assert.Null(mouse.Hovered);

    mouse.Move(Cell(dialog, cell.Slot));
    Assert.NotNull(mouse.Hovered);
    dialog.OnGuiClosed();
    Assert.Null(mouse.Slots.CurrentHoveredSlot);
  }

  // Fails when a move a window in front has taken still hovers the shadow under it (mutation: Moved reading a
  // handled move).
  [Fact]
  public void A_move_taken_by_another_window_hovers_nothing() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(rig, dialog);
    ElementBounds b = Cell(dialog, Shadows(dialog)[0].Slot);
    WindowTestRig.MouseAt(rig, b.absX + 5, b.absY + 5);
    dialog.OnMouseMove(
      new MouseEvent((int)b.absX + 5, (int)b.absY + 5) { Handled = true }
    );
    rig.Render(dialog).Dispose();

    Assert.Null(mouse.Hovered);
  }

  // Fails when the window takes the hover of a slot that holds a stack (mutation: a hover of its own offered
  // over every cell the recipe wants).
  [Fact]
  public void A_filled_slot_keeps_its_own_hover() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(rig, dialog);
    WorkbenchCell cell = Shadows(dialog).First(c => c.Shows != null);
    ItemSlot slot = dialog.Inventory[cell.Slot];
    slot.Itemstack = cell.Shows!.Clone();
    slot.MarkDirty();

    mouse.Move(Cell(dialog, cell.Slot));

    Assert.Same(slot, mouse.Slots.CurrentHoveredSlot);
    mouse.Click();
    Assert.Empty(mouse.Pages);
  }

  // Fails when a click with nothing on the cursor opens no page on a shadow, the result or a step's tool
  // (mutation: Released opening nothing).
  [Theory]
  [InlineData("shadow")]
  [InlineData("result")]
  [InlineData("tool")]
  public void An_empty_handed_click_opens_the_page(string on) {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(
      rig,
      true,
      0,
      on == "tool" ? Flask : Canal
    );
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(rig, dialog);
    string wants;
    switch (on) {
      case "shadow":
        WorkbenchCell cell = Shadows(dialog).First(c => c.Shows != null);
        wants = cell.Shows!.Collectible.Code.Path;
        mouse.Move(Cell(dialog, cell.Slot));
        break;
      case "result":
        for (
          int i = 0;
          i < BlockEntityWorkbench.GridSlots
            && Shadows(dialog) is { Count: > 0 } left;
          i++
        ) {
          ItemSlot slot = dialog.Inventory[left[0].Slot];
          slot.Itemstack = (
            left[0].Shows
            ?? WorkbenchPatterns.Variants(left[0].Wants!, World)[0]
          ).Clone();
          slot.MarkDirty();
        }
        wants = "molten-canal";
        mouse.Move(dialog.SingleComposer["preview"].Bounds);
        break;
      default:
        wants = "hammer-";
        ElementBounds step = dialog
          .SingleComposer.GetDynamicText("step0")
          .Bounds;
        mouse.Move(step.absX - GuiElement.scaled(50), step.absY + 8);
        break;
    }

    Assert.StartsWith(wants, mouse.Hovered!.Collectible.Code.Path);
    mouse.Click();

    Assert.Contains(wants, Assert.Single(mouse.Pages));
    Assert.StartsWith("handbook://", mouse.Pages[0]);
  }

  // Fails when any press but a plain left click opens a page, or one whose release is off the item (mutations:
  // the button, shift and release tests dropped one at a time).
  [Theory]
  [InlineData("right")]
  [InlineData("shift")]
  [InlineData("off")]
  public void Other_clicks_open_no_page(string how) {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0, Flask);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(rig, dialog);
    ElementBounds step = dialog.SingleComposer.GetDynamicText("step0").Bounds;
    int x = (int)(step.absX - GuiElement.scaled(50));
    int y = (int)step.absY + 8;
    EnumMouseButton button =
      how == "right" ? EnumMouseButton.Right : EnumMouseButton.Left;
    rig.Api.Input.KeyboardKeyState[(int)GlKeys.ShiftLeft] = how == "shift";
    mouse.Move(x, y);
    Assert.NotNull(mouse.Hovered);

    dialog.OnMouseDown(new MouseEvent(x, y, button, 0));
    if (how == "off")
      mouse.Move(x, step.absY - 60);
    dialog.OnMouseUp(new MouseEvent(x, y, button, 0));

    Assert.Empty(mouse.Pages);
  }

  // Fails when a click with a stack on the cursor opens a page, or lays nothing, or the slot it fills does not
  // take the hover (mutations: the cursor test dropped from Pressed; the filled slot not entered in Settle).
  [Fact]
  public void A_click_with_a_stack_lays_it_and_opens_no_page() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(rig, dialog);
    WorkbenchCell cell = Shadows(dialog).First(c => c.Shows != null);
    ItemSlot slot = dialog.Inventory[cell.Slot];
    mouse.Move(Cell(dialog, cell.Slot));
    mouse.Cursor.Itemstack = cell.Shows!.Clone();

    mouse.Click();

    Assert.Empty(mouse.Pages);
    Assert.Equal(cell.Shows.Collectible.Code, slot.Itemstack?.Collectible.Code);
    Assert.Same(slot, mouse.Slots.CurrentHoveredSlot);
  }

  // Fails when a row under the mouse hovers nothing, or a click on it opens a page in place of choosing it
  // (mutation: the list's Offer set to open).
  [Fact]
  public void A_list_row_hovers_its_product_and_a_click_chooses_it() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(rig, dialog);
    var pane = (StationListPane)dialog.SingleComposer["list"];

    mouse.Move(
      pane.Bounds.absX + 50,
      pane.Bounds.absY + GuiElement.scaled(StationListPane.CellHeight) + 5
    );
    Assert.StartsWith("molten-canal", mouse.Hovered!.Collectible.Code.Path);
    mouse.Click();

    Assert.Equal(1, pane.Selected);
    Assert.Empty(mouse.Pages);
  }

  // Fails when a shadow's stack is one item whatever its bill asks, or is drawn with its count off (mutations:
  // Sized returning a count of 1; showStackSize false).
  [Fact]
  public void A_shadow_carries_and_shows_its_count() {
    var (code, chosen) = World
      .Items.Where(RecipeDiagram.IsDiagram)
      .Select(i => i.Code.ToString())
      .SelectMany(c =>
        WorkbenchPatterns.Groups(World, c).Select((g, i) => (c, i, g[0]))
      )
      .Where(x =>
        x.Item3.ResolvedIngredients!.Any(w =>
          w is { Quantity: > 1, MatchingType: EnumRecipeMatchType.Exact }
        )
      )
      .Select(x => (x.c, x.i))
      .First();
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, chosen, code);
    WindowTestRig.Mouse mouse = WindowTestRig.Hand(rig, dialog);
    WorkbenchCell cell = Shadows(dialog, code, chosen)
      .First(c => c.Wants!.Quantity > 1 && c.Shows != null);
    ElementBounds b = Cell(dialog, cell.Slot);
    output.WriteLine($"{code} {cell.Wants!.Quantity}x {cell.Wants.Code}");

    rig.Api.Render.ClearReceivedCalls();
    mouse.Move(b);

    Assert.Equal(cell.Wants.Quantity, mouse.Hovered!.StackSize);
    object?[] drawn = Assert
      .Single(
        rig.Api.Render.ReceivedCalls(),
        c =>
          c.GetMethodInfo().Name == "RenderItemstackToGui"
          && Math.Abs(
            (double)c.GetArguments()[1]! - (b.renderX + (b.OuterWidth / 2))
          ) < 0.01
          && Math.Abs(
            (double)c.GetArguments()[2]! - (b.renderY + (b.OuterHeight / 2))
          ) < 0.01
      )
      .GetArguments();
    Assert.True((bool)drawn[^1]!);
  }

  // Fails when the window composes before it knows its diagram's description: a diagram with a description
  // then composes twice on the first open.
  [Fact]
  public void The_first_open_composes_once() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, -1, "iiex:diagram-item-stock");

    const string key = "iiex:diagramdesc-item-stock";
    string? described = Lang.GetIfExists(key);
    Assert.NotNull(described);
    Assert.NotEqual(key, described);
    Assert.Equal(1, dialog.ComposeCount);
  }

  // Fails when a diagram with a description put into an open window recomposes or resizes it (mutation: band
  // height back to _description.Length == 0 ? 0 : 40).
  [Fact]
  public void A_diagram_put_into_the_open_window_does_not_recompose() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    var clock = Stopwatch.StartNew();
    GuiDialogWorkbench dialog = Open(rig, false, -1);
    long opened = clock.ElapsedMilliseconds;
    int before = dialog.ComposeCount;
    double heightBefore = dialog.SingleComposer.Bounds.OuterHeight;

    clock.Restart();
    ItemSlot slot = dialog.Inventory[BlockEntityWorkbench.DiagramSlot];
    slot.Itemstack = new ItemStack(
      World.GetItem(new AssetLocation("iiex:diagram-item-stock")),
      1
    );
    slot.MarkDirty();

    output.WriteLine(
      $"open {opened} ms, diagram put {clock.ElapsedMilliseconds} ms"
    );
    Assert.Equal(before, dialog.ComposeCount);
    Assert.Equal(heightBefore, dialog.SingleComposer.Bounds.OuterHeight);
  }

  // Fails when the finished work keeps its row of five: the output grid is then wider than the one slot it
  // holds.
  [Fact]
  public void The_finished_work_is_one_slot() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, false, -1);

    GuiElementItemSlotGridBase output = dialog.SingleComposer.GetSlotGrid(
      "output"
    );

    Assert.Single(output.SlotBounds);
    Assert.True(
      output.Bounds.OuterWidth < GuiElement.scaled(2 * 51),
      $"the output grid is {output.Bounds.OuterWidth:0.#} wide"
    );
  }

  // Fails when a window grid lists the vice slot: a blank laid on the top or seated in the vice could then leave
  // through the window without its step or its claimed cells.
  [Fact]
  public void The_window_shows_no_vice_slot() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, false, -1);

    var shown = new[] { "diagram", "grid", "output" }
      .SelectMany(key =>
        dialog.SingleComposer.GetSlotGrid(key).availableSlots.Keys
      )
      .ToList();

    Assert.DoesNotContain(BlockEntityWorkbench.ViceSlot, shown);
    Assert.DoesNotContain(BlockEntityWorkbench.BitsSlot, shown);
    Assert.Equal(
      Enumerable
        .Range(
          0,
          BlockEntityWorkbench.GridSlots + BlockEntityWorkbench.OutputSlots
        )
        .Append(BlockEntityWorkbench.DiagramSlot)
        .Order(),
      shown.Order()
    );
  }

  // Fails when RowText goes back to the stack's GetName: the rows name their brick.
  // Fails when Groups keys on the recipe name: the canal lists thirteen rows, one per recipe name.
  [Fact]
  public void The_canal_rows_name_a_layout_and_no_brick() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");

    IReadOnlyList<StationListEntry> entries = GuiDialogWorkbench.ListEntries(
      World,
      Canal
    );

    Assert.Equal(7, entries.Count);
    string[] names =
    [
      .. entries.Select(e =>
        Assert.Single(e.Stacks.Select(StationListPane.RowText).Distinct())
      ),
    ];
    Assert.Equal(7, names.Distinct().Count());
    Assert.All(
      names,
      n => {
        Assert.StartsWith("Molten canal (", n);
        Assert.DoesNotContain("Brick", n, StringComparison.OrdinalIgnoreCase);
      }
    );
  }

  // Fails when a job's step has no row, or a row's tool icon or text lies on the Work label or the next row
  // (mutations: the rows capped at three; no room under the label).
  [Theory]
  [InlineData(1f, "en")]
  [InlineData(1f, "ru")]
  [InlineData(1f, "uk")]
  [InlineData(1.5f, "en")]
  [InlineData(1.5f, "ru")]
  [InlineData(1.5f, "uk")]
  public void Every_step_of_every_job_has_its_own_row(float scale, string lang) {
    int screen = scale > 1f ? 1080 : 768;
    using var rig = new WindowRig(scale, scale > 1f ? 1920 : 1366, screen);
    Langs(rig, lang);
    GuiDialogWorkbench dialog = Open(rig, true, 0);
    var flags =
      System.Reflection.BindingFlags.Instance
      | System.Reflection.BindingFlags.NonPublic;
    var type = typeof(GuiDialogWorkbench);
    IReadOnlyList<CraftSequence> jobs = CraftSequenceRegistry.Shared.Sequences(
      BlockEntityWorkbench.Machine
    );
    Assert.NotEmpty(jobs);
    GuiComposer composer = dialog.SingleComposer;
    double tallest = 0;
    foreach (CraftSequence job in jobs) {
      IReadOnlyList<WorkbenchStepLine> steps = WorkbenchPatterns.Steps(
        new GridRecipe { Name = new AssetLocation(job.Recipe) },
        World
      );
      Assert.Equal(job.Steps.Length, steps.Count);
      type.GetField("_steps", flags)!.SetValue(dialog, steps);
      type.GetMethod("UpdateWork", flags)!.Invoke(dialog, null);

      IReadOnlyList<string> findings = WindowLayout.Check(composer);
      Assert.True(
        findings.Count == 0,
        job.Recipe + "\n" + string.Join("\n", findings)
      );
      Assert.True(
        composer.Bounds.OuterHeight <= screen,
        $"{job.Recipe}: the window is {composer.Bounds.OuterHeight:0} tall"
      );
      tallest = Math.Max(tallest, composer.Bounds.OuterHeight);

      ElementBounds label = composer.GetDynamicText("worklabel").Bounds;
      using WindowFrame frame = rig.Render(dialog, margin: 20);
      double above = label.renderY + label.OuterHeight - frame.OriginY;
      for (int i = 0; i < steps.Count; i++) {
        GuiElementDynamicText row = composer.GetDynamicText("step" + i);
        Assert.StartsWith(Lang.Get(steps[i].Help!), row.Text);
        double column =
          row.Bounds.renderX - GuiElement.scaled(58) - frame.OriginX;
        double top = row.Bounds.renderY - frame.OriginY;
        // A step with no tool is worked with the hand and draws no icon.
        if (steps[i].Tools.Count == 0)
          continue;
        WindowDraw icon = Assert.Single(
          frame.Draws,
          d =>
            d.Kind == "stack"
            && Math.Abs(d.X - column) < 1
            && Math.Abs(d.Y - top) < 1
        );
        // A tool's model reaches a quarter of its size past the box it is drawn at.
        Assert.True(
          icon.Y - (icon.Height / 4) >= above,
          $"{job.Recipe}: the icon of step {i + 1} lies on what is above it"
        );
        above = icon.Y + (icon.Height * 1.25);
      }
    }
    output.WriteLine(
      $"{composer.Bounds.OuterWidth:0} x {tallest:0} at {scale} {lang}"
    );
  }

  // Fails when the coupling's job lists fewer than its four steps (mutation: the rows capped at three).
  [Fact]
  public void The_coupling_lists_its_four_steps() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    const string diagram = "iiex:diagram-mpenergy-disengagingcoupling";
    GuiDialogWorkbench dialog = Open(
      rig,
      true,
      RowOf(diagram, "iiex:disengaging coupling"),
      diagram
    );

    Assert.All(
      Enumerable.Range(0, 4),
      i =>
        Assert.StartsWith(
          Lang.Get($"iiex:craftstep-mpenergy-disengagingcoupling-{i + 1}"),
          dialog.SingleComposer.GetDynamicText("step" + i).Text
        )
    );
    using WindowFrame frame = rig.Render(dialog, margin: 20);
    frame.Save(Path.Combine(OutDir, "bench-coupling.png"));
    output.WriteLine(
      $"coupling {dialog.SingleComposer.Bounds.OuterWidth:0} x {dialog.SingleComposer.Bounds.OuterHeight:0}"
    );
  }

  // Fails when the work list keeps its old row opacities after the bench moves to the next step, or when the
  // step rows' tool icons are not drawn.
  [Fact]
  public void The_bright_work_row_follows_the_bench_step() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0);
    var flags =
      System.Reflection.BindingFlags.Instance
      | System.Reflection.BindingFlags.NonPublic;
    var type = typeof(GuiDialogWorkbench);
    var hammer = new ItemStack(
      World.Items.First(i => i.Code.Path.StartsWith("hammer-")),
      1
    );
    type.GetField("_steps", flags)!
      .SetValue(
        dialog,
        (IReadOnlyList<WorkbenchStepLine>)
          [
            new WorkbenchStepLine([hammer], [], null, 2),
            new WorkbenchStepLine([hammer], [], null, 3),
          ]
      );
    type.GetMethod("UpdateWork", flags)!.Invoke(dialog, null);
    var bench = (BlockEntityWorkbench)
      type.GetProperty("Bench", flags)!.GetValue(dialog)!;
    GuiComposer composer = dialog.SingleComposer;
    string path = Path.Combine(OutDir, "bench-steps.png");

    double[] Brightness() {
      using WindowFrame frame = rig.Render(dialog, margin: 20);
      frame.Save(path);
      using var surface = new Cairo.ImageSurface(path);
      return
      [
        .. Enumerable
          .Range(0, 2)
          .Select(i =>
          {
            ElementBounds b = composer.GetDynamicText("step" + i).Bounds;
            return Brightest(
              surface,
              b.renderX - frame.OriginX,
              b.renderY - frame.OriginY,
              b.OuterWidth,
              b.OuterHeight
            );
          }),
      ];
    }

    double[] atFirst = Brightness();
    Assert.True(
      atFirst[0] > atFirst[1],
      "row 0 is not the bright one at step 0"
    );
    typeof(BlockEntityWorkbench).GetField("_step", flags)!.SetValue(bench, 1);
    double[] atSecond = Brightness();
    Assert.True(
      atSecond[1] > atSecond[0],
      $"row 1 ({atSecond[1]}) is not brighter than row 0 ({atSecond[0]}) at step 1"
    );
  }

  private static double Brightest(
    Cairo.ImageSurface surface,
    double x,
    double y,
    double width,
    double height
  ) {
    int best = 0;
    byte[] data = surface.Data;
    for (int py = (int)y; py < (int)(y + height) && py < surface.Height; py++)
      for (int px = (int)x; px < (int)(x + width) && px < surface.Width; px++)
        for (int c = 0; c < 3; c++)
          best = Math.Max(best, data[(py * surface.Stride) + (px * 4) + c]);
    return best;
  }

  // Fails when the step rows' tool icons are dropped from the frame.
  [Fact]
  public void The_small_flasks_work_row_draws_its_tool() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, 0, Flask);
    using WindowFrame frame = rig.Render(dialog, margin: 20);
    Assert.Contains(
      frame.Draws,
      d => d.Kind == "stack" && d.Label.StartsWith("hammer-")
    );
  }

  private static string Line(GuiDialogWorkbench dialog) =>
    dialog.SingleComposer.GetDynamicText("description").Text;

  private static string Tip(GuiDialogWorkbench dialog) =>
    dialog.SingleComposer.GetHoverText("needstip").Text;

  private void Save(WindowRig rig, GuiDialogWorkbench dialog, string name) {
    Directory.CreateDirectory(OutDir);
    using WindowFrame frame = rig.Render(dialog, margin: 20);
    frame.Save(Path.Combine(OutDir, name + ".png"));
  }

  // Fails when the line stops naming the chosen row's ingredients with their counts in the player's
  // language, or the tip is not the same text (mutation: the heading dropped from the sum).
  [Theory]
  [InlineData("en", "needs-plain", "Needs: 8x Rivets (4), 3x Iron plate")]
  [InlineData("ru", null, "Нужно: 8x Заклёпки (4), 3x Железная пластина")]
  public void A_chosen_row_lists_what_it_takes(
    string lang,
    string? picture,
    string expected
  ) {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, lang);
    GuiDialogWorkbench dialog = Open(rig, true, 0, "iiex:diagram-pipe-riveted");
    Assert.Equal(expected, Line(dialog));
    Assert.Equal(expected, Tip(dialog));
    if (picture != null)
      Save(rig, dialog, picture);
  }

  // Fails when a row of several recipes names the first one's brick and not the kind (mutation: the codes
  // read from the first recipe of the row alone) or sums the kind's cells apart.
  [Theory]
  [InlineData(
    "en",
    "needs-kind",
    "Needs: 1x Mortar, 8x Fire clay, 6x Brick, any kind"
  )]
  [InlineData(
    "ru",
    "needs-ru",
    "Нужно: 1x Строительный раствор, 8x Огнеупорная глина, 6x Кирпич, любого вида"
  )]
  public void A_row_of_several_bricks_names_the_kind(
    string lang,
    string picture,
    string expected
  ) {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, lang);
    GuiDialogWorkbench dialog = Open(rig, true, 0, Canal);
    Assert.Equal(expected, Line(dialog));
    Save(rig, dialog, picture);
  }

  // Fails when a tool the craft only holds is listed as a need (mutations: a cell flagged as a tool not skipped;
  // a kept cell that takes only tools not skipped).
  [Theory]
  [InlineData("iiex:trowelblade", true)]
  [InlineData("game:hammer-copper", false)]
  public void A_tool_the_craft_only_holds_is_not_a_need(
    string held,
    bool flagged
  ) {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    const string diagram = "iiex:diagram-furnace-kiln";
    const string core = "iiex:calcining kiln core (fire brick)";
    List<GridRecipe> recipes = World.GridRecipes;
    GridRecipe craft = recipes.Single(r => r.Name.ToString() == core).Clone();
    AssetLocation code = new(held);
    CraftingRecipeIngredient tool = new() {
      Type = EnumItemClass.Item,
      Code = code,
      Quantity = 1,
      IsTool = flagged,
      Consume = false,
      ResolvedItemStack = new ItemStack(World.GetItem(code)),
    };
    craft.Width = 2;
    craft.ResolvedIngredients = [craft.ResolvedIngredients![0], tool];
    recipes.Insert(0, craft);
    try {
      GuiDialogWorkbench dialog = Open(
        rig,
        true,
        RowOf(diagram, core),
        diagram
      );
      Assert.Equal("Needs: 2x Fireclay brick", Line(dialog));
    } finally {
      recipes.Remove(craft);
    }
  }

  // Fails when text beyond two lines is not cut at a space with "...", or a cut line is wider than the box
  // (mutation: the "..." width left out of the fit).
  [Fact]
  public void An_over_long_line_is_cut_to_two_and_the_tip_keeps_all() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    var font = CairoFont.WhiteDetailText();
    var text = new TextDrawUtil();
    const string whole =
      "Needs: 1x Bolt cutter bed, rear standard and flange casting, 1x Bolt cutter cabinet and head casting, 1x Bolt cutter legs casting, 2x Bolts and nuts";

    string cut = GuiDialogWorkbench.TwoLines(font, whole, 300);
    string[] lines = cut.Split('\n');
    Assert.Equal(2, lines.Length);
    Assert.EndsWith("...", lines[1]);
    Assert.StartsWith(lines[0], whole);
    Assert.StartsWith(lines[1][..^3], whole[(lines[0].Length + 1)..]);
    Assert.All(lines, l => Assert.True(font.GetTextExtents(l).Width <= 300, l));
    Assert.Equal(2, text.Lineize(font, cut, 300).Length);
    Assert.Equal(
      whole[..80],
      GuiDialogWorkbench.TwoLines(font, whole[..80], 300)
    );

    const string diagram = "iiex:diagram-boltcutter";
    GuiDialogWorkbench dialog = Open(
      rig,
      true,
      RowOf(diagram, "iiex:bolt cutter (from diagram)"),
      diagram
    );
    Assert.Equal(whole, Tip(dialog));
    Assert.Equal(whole, Line(dialog));
  }

  // Fails when the description does not stay with no row chosen, or the line does not go back to it
  // (mutation: the line set to the needs whatever is chosen).
  [Fact]
  public void The_description_stays_until_a_row_is_chosen() {
    using var rig = new WindowRig(1f, 1366, 768);
    Langs(rig, "en");
    GuiDialogWorkbench dialog = Open(rig, true, -1, Canal);
    string description = Lang.Get("iiex:diagramdesc-molten-canal");
    Assert.NotEmpty(description);
    Assert.Equal(description, Line(dialog));
    Assert.Equal("", Tip(dialog));
    Assert.Equal("", Line(Open(rig, false, -1)));
  }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;
using ImageSurface = Cairo.ImageSurface;

namespace IronIndustryExpanded.Tests;

/// <summary>The offline window rig the counters' window tests share: a client whose world is the test
/// world's items, blocks and recipes, the game's, exlib's and iiex's lang in a locale, and the trade
/// insignia textures read from the shipped files.</summary>
internal static class WindowTestRig {
  /// <summary>The file of a trade's insignia texture.</summary>
  public static string InsigniaFile(string trade) =>
    Path.Combine(
      RepoPaths.Assets("iiex"),
      "textures",
      "gui",
      "diagram",
      "insignia",
      "trade",
      trade + ".png"
    );

  private static string InsigniaFileOf(AssetLocation asset) =>
    asset.Path.StartsWith("textures/gui/diagram/insignia/trade/")
      ? Path.Combine(RepoPaths.Assets(asset.Domain), asset.Path)
      : "";

  /// <summary>The sunk borders a composed window draws.</summary>
  /// <param name="composer">A composed composer.</param>
  public static IReadOnlyList<ElementBounds> Insets(GuiComposer composer) =>
    [
      .. (
        (System.Collections.IDictionary)
          typeof(GuiComposer)
            .GetField(
              "staticElements",
              System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic
            )!
            .GetValue(composer)!
      )
        .Values.OfType<GuiElementInset>()
        .Select(e => e.Bounds),
    ];

  /// <summary>Rows the given pane fills with the hover color in one frame of the rig.</summary>
  /// <param name="rig">The rig the pane is composed on.</param>
  /// <param name="render">Draws one frame.</param>
  /// <returns>The top of each rectangle filled with the hover color, in pixels.</returns>
  public static IReadOnlyList<float> HoverFills(WindowRig rig, Action render) {
    IRenderAPI api = rig.Api.Render;
    api.ClearReceivedCalls();
    render();
    return
    [
      .. api.ReceivedCalls()
        .Where(c =>
          c.GetMethodInfo().Name == "RenderRectangle"
          && (int)c.GetArguments()[5]! == StationListPane.HoverColor
        )
        .Select(c => (float)c.GetArguments()[1]!),
    ];
  }

  /// <summary>Puts the mouse at a screen point.</summary>
  public static void MouseAt(WindowRig rig, double x, double y) {
    rig.Api.Input.MouseX.Returns((int)x);
    rig.Api.Input.MouseY.Returns((int)y);
  }

  /// <summary>The player's mouse over a window: the slot it hovers, the cursor's own slot and the handbook
  /// pages opened.</summary>
  /// <param name="Rig">The rig the window is composed on.</param>
  /// <param name="Dialog">The window.</param>
  /// <param name="Slots">The player's inventory manager, its hovered slot kept as the client keeps it.</param>
  /// <param name="Cursor">The slot of the stack on the cursor.</param>
  /// <param name="Pages">The links followed to the handbook, in order.</param>
  public sealed record Mouse(
    WindowRig Rig,
    GuiDialog Dialog,
    IPlayerInventoryManager Slots,
    ItemSlot Cursor,
    List<string> Pages
  ) {
    /// <summary>The stack the player hovers, or null.</summary>
    public ItemStack? Hovered => Slots.CurrentHoveredSlot?.Itemstack;

    /// <summary>Moves the mouse to a screen point and draws a frame.</summary>
    public void Move(double x, double y) {
      MouseAt(Rig, x, y);
      Dialog.OnMouseMove(new MouseEvent((int)x, (int)y));
      Rig.Render(Dialog).Dispose();
    }

    /// <summary>Moves the mouse into the top left corner of an area and draws a frame.</summary>
    public void Move(ElementBounds area) => Move(area.absX + 5, area.absY + 5);

    /// <summary>Presses and releases the left button where the mouse is, then draws a frame.</summary>
    public void Click() {
      int x = Rig.Api.Input.MouseX;
      int y = Rig.Api.Input.MouseY;
      Dialog.OnMouseDown(new MouseEvent(x, y, EnumMouseButton.Left, 0));
      Dialog.OnMouseUp(new MouseEvent(x, y, EnumMouseButton.Left, 0));
      Rig.Render(Dialog).Dispose();
    }
  }

  /// <summary>Wires the input of a window's client as the game does: entering a slot hovers it, leaving one
  /// hovers none, and a handbook link is followed.</summary>
  /// <param name="rig">The rig, its client's player already the one the window is used by.</param>
  /// <param name="dialog">The window.</param>
  public static Mouse Hand(WindowRig rig, GuiDialog dialog) {
    ICoreClientAPI capi = rig.Api;
    IPlayerInventoryManager slots = capi.World.Player.InventoryManager;
    var held = new DummyInventory(capi);
    ItemSlot cursor = held[0];
    slots.CurrentHoveredSlot = null;
    slots.MouseItemSlot.Returns(cursor);
    slots
      .GetOwnInventory(GlobalConstants.mousecursorInvClassName)
      .Returns(held);
    capi.Input.When(i => i.TriggerOnMouseEnterSlot(Arg.Any<ItemSlot>()))
      .Do(ci => slots.CurrentHoveredSlot = ci.Arg<ItemSlot>());
    capi.Input.When(i => i.TriggerOnMouseLeaveSlot(Arg.Any<ItemSlot>()))
      .Do(_ => slots.CurrentHoveredSlot = null);
    var pages = new List<string>();
    var links = new Dictionary<string, Action<LinkTextComponent>> {
      ["handbook"] = link => pages.Add(link.Href),
    };
    capi.LinkProtocols.Returns(links);
    return new Mouse(rig, dialog, slots, cursor, pages);
  }

  /// <summary>The sunk border of a list with its scrollbar, checked to be one box: the border 3 units past the
  /// list on every side, the scrollbar as tall as the border and starting under its right edge.</summary>
  /// <param name="composer">A composed composer.</param>
  /// <param name="list">The list's key; its scrollbar's is <paramref name="scroll"/>.</param>
  /// <param name="scroll">The scrollbar's key.</param>
  /// <returns>The edges of the box, in screen pixels.</returns>
  public static (double Left, double Top, double Right, double Bottom) Box(
    GuiComposer composer,
    string list,
    string scroll
  ) {
    ElementBounds pane = composer[list].Bounds;
    ElementBounds bar = composer[scroll].Bounds;
    double edge = GuiElement.scaled(3);
    ElementBounds border = Assert.Single(
      Insets(composer),
      i =>
        Math.Abs(i.absX - (pane.absX - edge)) < 0.01
        && Math.Abs(i.absY - (pane.absY - edge)) < 0.01
    );
    Assert.Equal(
      pane.absY + pane.OuterHeight + edge,
      border.absY + border.OuterHeight,
      2
    );
    Assert.Equal(border.absY, bar.absY, 2);
    Assert.Equal(
      border.absY + border.OuterHeight,
      bar.absY + bar.OuterHeight,
      2
    );
    Assert.Equal(pane.absX + pane.OuterWidth, bar.absX, 2);
    return (
      border.absX,
      border.absY,
      bar.absX + bar.OuterWidth,
      border.absY + border.OuterHeight
    );
  }

  /// <summary>Makes a rig at a GUI scale whose client reads <paramref name="loaded"/>.</summary>
  /// <param name="loaded">The test world the client's items, blocks and recipes come from.</param>
  /// <param name="scale">The GUI scale.</param>
  /// <param name="locale">en, ru or uk.</param>
  /// <param name="onPacket">Called with the id and body of each block-entity packet the window sends; null
  /// to drop them.</param>
  /// <returns>The rig; the caller disposes it.</returns>
  public static WindowRig Open(
    IWorldAccessor loaded,
    float scale,
    string locale,
    Action<int, byte[]>? onPacket
  ) {
    var rig = new WindowRig(scale);
    foreach (string domain in new[] { "game", "exlib", "iiex" })
      rig.LoadLang(
        domain,
        domain == "game"
          ? Path.Combine(
            VsAssemblyResolver.InstallPath!,
            "assets",
            "game",
            "lang",
            locale + ".json"
          )
          : Path.Combine(RepoPaths.Assets(domain), "lang", locale + ".json")
      );
    ICoreClientAPI capi = rig.Api;
    IClientWorldAccessor world = (IClientWorldAccessor)capi.World;
    IList<Item> items = loaded.Items;
    IList<Block> blocks = loaded.Blocks;
    List<GridRecipe> recipes = loaded.GridRecipes;
    var inventories = new Dictionary<string, IInventory>();
    ICoreAPI loadedApi = loaded.Api;
    world.Api.Returns(loadedApi);
    world
      .GetItem(Arg.Any<AssetLocation>())
      .Returns(ci => loaded.GetItem(ci.Arg<AssetLocation>()));
    world
      .GetBlock(Arg.Any<AssetLocation>())
      .Returns(ci => loaded.GetBlock(ci.Arg<AssetLocation>()));
    world.Items.Returns(items);
    world.Blocks.Returns(blocks);
    world.Collectibles.Returns([
      .. items.Cast<CollectibleObject>().Where(c => c != null),
      .. blocks.Cast<CollectibleObject>().Where(c => c != null),
    ]);
    world.GridRecipes.Returns(recipes);
    world.Player.InventoryManager.Inventories.Returns(inventories);
    capi.Network.When(n =>
        n.SendBlockEntityPacket(
          Arg.Any<BlockPos>(),
          Arg.Any<int>(),
          Arg.Any<byte[]>()
        )
      )
      .Do(ci => onPacket?.Invoke(ci.Arg<int>(), ci.Arg<byte[]>()));
    capi.Assets.Exists(Arg.Any<AssetLocation>())
      .Returns(ci => File.Exists(InsigniaFileOf(ci.Arg<AssetLocation>())));
    capi.Render.GetOrLoadTexture(Arg.Any<AssetLocation>())
      .Returns(ci => {
        string file = InsigniaFileOf(ci.Arg<AssetLocation>());
        if (!File.Exists(file))
          return 0;
        using var png = new ImageSurface(file);
        return capi.Gui.LoadCairoTexture(png, false);
      });
    return rig;
  }
}

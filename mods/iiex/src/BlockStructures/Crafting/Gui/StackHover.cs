using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Crafting.Gui;

/// <summary>The hover of the stacks a window draws outside a real slot: the one under the mouse is the player's
/// hovered slot, so the game shows its tooltip and the handbook key opens its page, and a click may open that
/// page. The window offers what it draws each frame and passes its mouse events on.</summary>
public sealed class StackHover {
  /// <summary>A slot nothing is put into or taken from: the drop key and the hotbar keys act on the hovered
  /// slot.</summary>
  private sealed class ShownSlot(InventoryBase inventory)
    : DummySlot(null, inventory) {
    public override bool CanTake() => false;

    public override bool CanHold(ItemSlot sourceSlot) => false;

    public override bool CanTakeFrom(
      ItemSlot sourceSlot,
      EnumMergePriority priority = EnumMergePriority.AutoMerge
    ) => false;
  }

  private readonly ICoreClientAPI _capi;
  private readonly ShownSlot _slot;

  private ItemStack? _offered;
  private ItemSlot? _offeredOver;
  private bool _offeredOpens;

  private ItemStack? _shown;
  private ItemSlot? _over;
  private bool _opens;
  private ItemStack? _pressed;

  private int _mouseX = int.MinValue;
  private int _mouseY = int.MinValue;

  /// <param name="capi">The client api.</param>
  public StackHover(ICoreClientAPI capi) {
    _capi = capi;
    var inventory = new DummyInventory(capi);
    inventory.OnAcquireTransitionSpeed += (_, _, _) => 0;
    _slot = new ShownSlot(inventory);
    inventory[0] = _slot;
  }

  private IPlayerInventoryManager Slots => _capi.World.Player.InventoryManager;

  // A move another window in front took never reaches this one.
  private bool MouseHere =>
    _capi.Input.MouseX == _mouseX && _capi.Input.MouseY == _mouseY;

  /// <summary>Offers a stack drawn this frame; the last one offered under the mouse is shown by
  /// <see cref="Settle"/>.</summary>
  /// <param name="stack">The stack drawn; null is not offered.</param>
  /// <param name="x">The left edge of its area, in screen pixels.</param>
  /// <param name="y">The top edge, in screen pixels.</param>
  /// <param name="width">The area's width in pixels.</param>
  /// <param name="height">The area's height in pixels.</param>
  /// <param name="opens">Whether a click on it opens its handbook page.</param>
  /// <param name="over">The real slot the stack is drawn over, which takes the hover back when it is filled
  /// under the mouse; null for none.</param>
  /// <returns>Whether the mouse is in the area.</returns>
  public bool Offer(
    ItemStack? stack,
    double x,
    double y,
    double width,
    double height,
    bool opens = false,
    ItemSlot? over = null
  ) {
    if (
      stack == null
      || !MouseHere
      || _mouseX < x
      || _mouseX >= x + width
      || _mouseY < y
      || _mouseY >= y + height
    )
      return false;
    _offered = stack;
    _offeredOver = over;
    _offeredOpens = opens;
    return true;
  }

  /// <summary>Shows what was offered since the last call, or takes the hover away when nothing was. Called once
  /// a frame after everything is drawn. A hover another slot has taken since is left to it.</summary>
  public void Settle() {
    ItemStack? stack = _offered;
    ItemSlot? over = _offeredOver;
    bool opens = _offeredOpens;
    _offered = null;
    _offeredOver = null;
    if (stack == null && _shown == null)
      return;

    bool mine = Slots.CurrentHoveredSlot == _slot;
    if (stack == null) {
      ItemSlot? filled = _over is { Empty: false } && MouseHere ? _over : null;
      Forget();
      if (!mine)
        return;
      if (filled != null)
        _capi.Input.TriggerOnMouseEnterSlot(filled);
      else
        _capi.Input.TriggerOnMouseLeaveSlot(_slot);
      return;
    }

    _over = over;
    _opens = opens;
    if (mine && stack == _shown)
      return;
    _shown = stack;
    _slot.Itemstack = stack.Clone();
    _capi.Input.TriggerOnMouseEnterSlot(_slot);
  }

  /// <summary>Takes the hover away when it is this window's. Called when the window closes.</summary>
  public void Clear() {
    _offered = null;
    _offeredOver = null;
    _pressed = null;
    if (_shown != null && Slots.CurrentHoveredSlot == _slot)
      _capi.Input.TriggerOnMouseLeaveSlot(_slot);
    Forget();
  }

  private void Forget() {
    _shown = null;
    _over = null;
    _opens = false;
  }

  /// <summary>Takes a mouse move the window was given.</summary>
  /// <param name="args">The move; one already handled is another window's.</param>
  public void Moved(MouseEvent args) {
    if (args.Handled)
      return;
    _mouseX = args.X;
    _mouseY = args.Y;
  }

  /// <summary>Takes a mouse press before the window's elements do, while a stack laid by it is still on the
  /// cursor.</summary>
  /// <param name="args">The press.</param>
  public void Pressed(MouseEvent args) {
    bool[] keys = _capi.Input.KeyboardKeyState;
    _pressed =
      _opens
      && args.Button == EnumMouseButton.Left
      && !keys[(int)GlKeys.ShiftLeft]
      && !keys[(int)GlKeys.ShiftRight]
      && Slots.CurrentHoveredSlot == _slot
      && Slots.MouseItemSlot.Empty
        ? _shown
        : null;
  }

  /// <summary>Takes a mouse release: the page opens when the press was on a stack and the hover is still this
  /// window's. Opened on the press, the handbook would end up behind the window the press focuses.</summary>
  /// <param name="args">The release; set handled when a page opens.</param>
  public void Released(MouseEvent args) {
    ItemStack? stack = _pressed;
    _pressed = null;
    if (stack == null || Slots.CurrentHoveredSlot != _slot)
      return;
    args.Handled = true;
    OpenPage(stack);
  }

  private void OpenPage(ItemStack stack) {
    if (!_capi.LinkProtocols.TryGetValue("handbook", out var open))
      return;
    string page =
      stack
        .Collectible.GetCollectibleInterface<IHandBookPageCodeProvider>()
        ?.HandbookPageCodeForStack(_capi.World, stack)
      ?? GuiHandbookItemStackPage.PageCodeForStack(stack);
    open(
      new LinkTextComponent(_capi, "", CairoFont.WhiteSmallText(), null) {
        Href = "handbook://" + page,
      }
    );
  }
}

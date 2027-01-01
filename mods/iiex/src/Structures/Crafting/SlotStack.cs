using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Structures.Crafting;

/// <summary>Draws a stack in a slot of our own windows, cut off at the slot's edge as the game's slots cut theirs.</summary>
internal static class SlotStack {
  /// <summary>Draws the stack of <paramref name="slot"/> in the middle of a slot.</summary>
  /// <param name="api">The client's api.</param>
  /// <param name="slot">Holds the stack to draw.</param>
  /// <param name="x">Left edge of the slot on the screen, in pixels.</param>
  /// <param name="y">Top edge of the slot on the screen, in pixels.</param>
  /// <param name="width">Width of the slot, in pixels.</param>
  /// <param name="height">Height of the slot, in pixels.</param>
  /// <param name="z">Depth the stack is drawn at.</param>
  /// <param name="size">Size of the stack as the game's item render takes it, in pixels.</param>
  /// <param name="color">Tint, ARGB.</param>
  /// <param name="deltaTime">Seconds since the last frame.</param>
  /// <param name="showStackSize">Whether the count is written.</param>
  public static void Draw(
    ICoreClientAPI api,
    ItemSlot slot,
    double x,
    double y,
    double width,
    double height,
    double z,
    float size,
    int color,
    float deltaTime,
    bool showStackSize = true
  ) {
    double scale = RuntimeEnv.GUIScale;
    ElementBounds box = ElementBounds
      .Fixed(x / scale, y / scale, width / scale, height / scale)
      .WithParent(ElementBounds.Empty);
    box.CalcWorldBounds();
    api.Render.PushScissor(box, true);
    api.Render.RenderItemstackToGui(
      slot,
      x + (width / 2),
      y + (height / 2),
      z,
      size,
      color,
      deltaTime,
      showStackSize: showStackSize
    );
    api.Render.PopScissor();
  }
}

using System.Text;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace IronIndustryExpanded.Structures.Machines.StrokeCounter;

/// <summary>The stroke counter item: carries the strokes it has counted as a stack attribute, so a counter
/// taken off a machine keeps its count and counts on where it is fitted next.</summary>
[ItemRegister]
public class ItemStrokeCounter : Item {
  private const string StrokesKey = "strokes";

  /// <summary>The strokes <paramref name="stack"/> has counted; zero for a new counter or a null stack.</summary>
  public static int StrokesOf(ItemStack? stack) =>
    stack?.Attributes?.GetInt(StrokesKey) ?? 0;

  /// <summary>Writes <paramref name="strokes"/> (not negative) to <paramref name="stack"/>; a zero count writes nothing, so a new counter keeps stacking.</summary>
  public static void SetStrokes(ItemStack stack, int strokes) {
    if (strokes > 0)
      stack.Attributes.SetInt(StrokesKey, strokes);
  }

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
    AppendStrokes(inSlot.Itemstack, dsc);
  }

  /// <summary>Adds the tooltip line for the strokes <paramref name="stack"/> has counted; nothing for a new counter.</summary>
  public static void AppendStrokes(ItemStack? stack, StringBuilder dsc) {
    int strokes = StrokesOf(stack);
    if (strokes > 0)
      dsc.AppendLine(Lang.Get("iiex:strokecounter-strokes", strokes));
  }
}

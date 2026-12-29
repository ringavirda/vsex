using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Casting;

/// <summary>
/// Classifies vanilla <see cref="BlockToolMold"/> moulds as small or oversize: the <c>moldFit</c> block
/// attribute decides first, else a <c>tooltype</c> in <see cref="MoldFitRegistry"/> makes it oversize.
/// </summary>
public static class MoldFits {
  /// <summary>The block attribute that states a mould's fit.</summary>
  public const string AttributeKey = "moldFit";

  /// <summary>Whether <paramref name="block"/> is an oversize tool mould. False for null and for any
  /// block that is not a <see cref="BlockToolMold"/>.</summary>
  public static bool IsOversize(Block? block) =>
    IsOversize(block, MoldFitRegistry.Shared);

  /// <summary>Whether <paramref name="block"/> is a small tool mould: a
  /// <see cref="BlockToolMold"/> that is not oversize. False for null and for any other block.</summary>
  public static bool IsSmall(Block? block) =>
    IsSmall(block, MoldFitRegistry.Shared);

  internal static bool IsOversize(Block? block, MoldFitRegistry registry) {
    if (block is not BlockToolMold)
      return false;
    return block.Attributes?[AttributeKey].AsString() switch {
      "oversize" => true,
      "small" => false,
      _ => registry.IsOversizeType(block.Variant?["tooltype"]),
    };
  }

  internal static bool IsSmall(Block? block, MoldFitRegistry registry) =>
    block is BlockToolMold && !IsOversize(block, registry);
}

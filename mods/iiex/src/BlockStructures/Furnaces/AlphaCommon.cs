using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>Reads a part saved with no brick under <see cref="PartBrick.Key"/>.</summary>
internal static class AlphaCommon {
  /// <summary>Stores <paramref name="code"/> under <see cref="PartBrick.Key"/> in the saved tree of a part that
  /// stored <paramref name="witness"/> and neither that key nor a <c>bands</c> mask. A part that saves
  /// <c>bands</c>, 0 included, is left as it is.</summary>
  /// <param name="tree">The block entity's saved tree, changed in place.</param>
  /// <param name="witness">A key under <c>wildcards</c> that an older part's brick stage stored.</param>
  /// <param name="code">The brick's code with its domain.</param>
  public static void Rewrite(ITreeAttribute tree, string witness, string code) {
    if (
      !tree.HasAttribute("bands")
      && tree["wildcards"] is ITreeAttribute wildcards
      && wildcards.HasAttribute(witness)
      && !wildcards.HasAttribute(PartBrick.Key)
    )
      wildcards.SetString(PartBrick.Key, code);
  }
}

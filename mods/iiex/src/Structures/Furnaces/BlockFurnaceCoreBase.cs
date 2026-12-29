using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>Shared plumbing for every furnace anchor: the refractory core at the centre of the
/// furnace's lowest layer, carrying the whole multiblock.</summary>
public abstract class BlockFurnaceCoreBase : Block {
  /// <summary>The single <c>code</c> every furnace part is registered under, each told apart by
  /// its <c>type</c> variant.</summary>
  public const string FurnaceCode = "furnace";

  /// <summary>The def fragment every furnace core shares: a refractory-brick cube oriented by a
  /// <c>side</c> variant and carrying the build-outline projection.</summary>
  /// <param name="code">The blocktype <c>code</c>.</param>
  /// <param name="type">The <c>type</c> state naming the family member, or <c>null</c> for a core
  /// with no <c>type</c> group.</param>
  protected static ExBlockDef Core(
    string domain,
    string code,
    string? type,
    string path,
    params string[] brickTiers
  ) => Build(domain, code, type, path, "tier", brickTiers);

  /// <summary>The def fragment of a core pinned to one brick: <see cref="Core"/> with the single-state
  /// <c>brick</c> group, so each brick has its own def and its own layout. The code reads
  /// <c>{code}-{type}-{brick}-{side}</c>.</summary>
  /// <param name="brick">The brick the structure's walls must be, an element of
  /// <see cref="BandedBrick.Bricks"/>.</param>
  protected static ExBlockDef BrickCore(
    string domain,
    string code,
    string type,
    string path,
    string brick
  ) => Build(domain, code, type, path, "brick", [brick]);

  private static ExBlockDef Build(
    string domain,
    string code,
    string? type,
    string path,
    string group,
    string[] values
  ) {
    var def = ExBlockDef
      .Create(domain, code, path)
      // Must precede any other right-click consumer.
      .Behavior("MultiblockStructure")
      .Behavior("ExOrientable");

    // Declared first: the code reads furnace-{type}-{tier}-{side}.
    if (type != null)
      def = def.VariantGroup("type", type);

    // Declared before the side group: the code reads {code}-{tier}-{side}.
    if (values.Length > 0)
      def = def.VariantGroup(group, values);

    return def.SideVariant()
      .CreativeCommon("*-n")
      // Per-face texture codes let the caller stamp the orientation marker and type label onto single faces.
      .Shape("game:block/basic/cube")
      .Material(EnumBlockMaterial.Ceramic)
      .MaxStackSize(4)
      .Replaceable(700)
      .Resistance(2.5f)
      .LightAbsorption(99)
      .SolidNonOpaque()
      .MaterialDensity(2000);
  }
}

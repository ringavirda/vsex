using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.Blocks;

/// <summary>
/// The planer: shapes massive horizontal parts to size. Placement only; the planing process is not
/// built yet.
/// </summary>
[BlockRegister]
public partial class BlockPlaner : BlockFilledMegastructure, IExBlockDefProvider {
  #region Code-first definition

  private static readonly FillerBehaviorSpec MpNorth =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("north");
  private static readonly FillerBehaviorSpec MpSouth =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("south");

  /// <summary>
  /// The planer's footprint: machines.txt turned 180 degrees about the principal, north and south
  /// slabs swapped and the east slab <c>i</c> turned west.
  /// </summary>
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Host('M', MpNorth, MpSouth)
        .Solid('I')
        .Slab('i', BlockFacing.WEST)
        .Slab('_', BlockFacing.SOUTH)
        .Slab('-', BlockFacing.NORTH)
        .Origin(-2, -1)
        .Layer(
          0,
          """
          . _ . . .
          # # O I I
          . M # # .
          """
        )
        .Layer(
          1,
          """
          . _ i . .
          . # i . .
          . - i . .
          """
        )
        .Layer(
          2,
          """
          . _ . . .
          . # . . .
          . - . . .
          """
        )
    );

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "forming", "forming/planer")
        .HiddenInHand()
        .Class<BlockPlaner>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .Handbook("forming-planer-*")
        .VariantGroup("type", "planer")
        .Behavior("ExOrientable")
        .SideVariant()
        .ShapeSpunPerOrientation("iiex:forming/planer")
        .CreativeCommon("*-n")
        .FillerOffsets(Footprint)
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion
}

using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.Blocks;

/// <summary>
/// The bending machine: three rolls in a pyramid that curve plate and bar. Placement only;
/// the bending process is not built yet.
/// </summary>
[BlockRegister]
public partial class BlockBendingMachine
  : BlockFilledMegastructure,
    IExBlockDefProvider {
  #region Code-first definition

  /// <summary>The single filler cell the drive reaches through: a north/south pass-through.</summary>
  private static readonly FillerBehaviorSpec MpNorth =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("north");
  private static readonly FillerBehaviorSpec MpSouth =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("south");

  /// <summary>The bending machine's footprint, transcribed from machines.txt.</summary>
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Host('M', MpNorth, MpSouth)
        .Solid('I')
        .Solid('i')
        .Slab('-', BlockFacing.NORTH)
        .Slab('_', BlockFacing.DOWN)
        .Origin(-1, -1)
        .Layer(
          0,
          """
          # M #
          I O I
          - - -
          """
        )
        .Layer(
          1,
          """
          _ # _
          . i .
          . # .
          """
        )
        .Layer(
          2,
          """
          . _ .
          . # .
          . _ .
          """
        )
    );

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "forming", "forming/bendingmachine")
        .HiddenInHand()
        .Class<BlockBendingMachine>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .Handbook("forming-bendingmachine-*")
        .VariantGroup("type", "bendingmachine")
        .Behavior("ExOrientable")
        .SideVariant()
        .ShapeSpunPerOrientation("iiex:forming/bendingmachine")
        .CreativeCommon("*-n")
        .FillerOffsets(Footprint)
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion
}

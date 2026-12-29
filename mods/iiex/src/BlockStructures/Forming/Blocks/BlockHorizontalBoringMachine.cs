using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.Blocks;

/// <summary>
/// The horizontal boring machine: bores big holes and sizes cylinders to precision. Placement only;
/// the boring process is not built yet.
/// </summary>
[BlockRegister]
public partial class BlockHorizontalBoringMachine
  : BlockFilledMegastructure,
    IExBlockDefProvider {
  #region Code-first definition

  /// <summary>The drive cell's east/west pass-through.</summary>
  private static readonly FillerBehaviorSpec MpEast =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("east");
  private static readonly FillerBehaviorSpec MpWest =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("west");

  /// <summary>The machine's footprint, transcribed from machines.txt.</summary>
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Host('m', MpEast, MpWest)
        .Solid('I')
        .Slab('i', BlockFacing.NORTH)
        .Origin(-1, 0)
        .Layer(
          0,
          """
          m O #
          . i .
          """
        )
        .Layer(
          1,
          """
          # I #
          . . .
          """
        )
    );

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "forming", "forming/horizontalboring")
        .HiddenInHand()
        .Class<BlockHorizontalBoringMachine>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .Handbook("forming-horizontalboring-*")
        .VariantGroup("type", "horizontalboring")
        .Behavior("ExOrientable")
        .SideVariant()
        .ShapeSpunPerOrientation("iiex:forming/horizontalboring")
        .ShapeSelectiveElements(
          "Base/*",
          "ShaftGroup/*",
          "SlidingBed/*",
          "ControlGroup/*"
        )
        .CreativeCommon("*-n")
        .FillerOffsets(Footprint)
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion
}

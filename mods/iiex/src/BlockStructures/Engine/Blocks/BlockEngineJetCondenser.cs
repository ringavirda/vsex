using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Engine.Blocks;

/// <summary>
/// The jet condenser: pulls the vacuum an engine's exhaust needs. Placement only; not built yet.
/// The hot well's water is a renderer, not a shape
/// cube: basin <c>x 35.4..46.1</c>, <c>z 19.9..46.1</c>, floor <c>y 4.2</c>, rim <c>y 15</c>.
/// </summary>
[BlockRegister]
public partial class BlockEngineJetCondenser
  : BlockFilledMegastructure,
    IExBlockDefProvider {
  #region Code-first definition

  /// <summary>The condenser's footprint: a 3x3x3 cube, principal at one corner. Steam enters west,
  /// injection water enters north, warm water leaves east.</summary>
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Port('P', BlockFacing.WEST, "pipe")
        .Port('I', BlockFacing.NORTH, "pipe")
        .Port('D', BlockFacing.EAST, "pipe")
        .Origin(0, 0)
        .Layer(
          0,
          """
          O # #
          # # #
          # # D
          """
        )
        .Layer(
          1,
          """
          # I #
          # # #
          # # #
          """
        )
        .Layer(
          2,
          """
          # # #
          P # #
          # # #
          """
        )
    );

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "enginejetcondenser", "engine/jetcondenser")
        .HiddenInHand()
        .Class<BlockEngineJetCondenser>()
        .Material(EnumBlockMaterial.Metal)
        .MetalSounds()
        .MaxStackSize(1)
        .Handbook("enginejetcondenser-*")
        .Behavior("ExOrientable")
        .SideVariant()
        .ShapeSpunPerOrientation("iiex:engine/jetcondenser")
        .CreativeCommon("*-n")
        .FillerOffsets(Footprint)
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion
}

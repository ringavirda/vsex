using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Engine.Blocks;

/// <summary>
/// The horizontal engine: the iron tier's dedicated mechanical-power engine, crank at the standard
/// shaft height. Placement only; the engine's process is not built yet.
/// </summary>
[BlockRegister]
public partial class BlockEngineHorizontal
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    INetworkConnector {
  public string NetworkType => "pipe";

  #region Code-first definition

  private static readonly FillerBehaviorSpec MpEast =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("east");
  private static readonly FillerBehaviorSpec MpWest =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("west");

  /// <summary>The engine's footprint: a 1x2x4 column; the crank cell hosts mpenergy, the cell above
  /// the principal vents exhaust.</summary>
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Host('C', MpEast, MpWest)
        .Port('E', BlockFacing.UP, "pipe")
        .Origin(0, 0)
        .Layer(
          0,
          """
          O
          #
          #
          C
          """
        )
        .Layer(
          1,
          """
          E
          #
          #
          #
          """
        )
    );

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "enginehorizontal", "engine/horizontal")
        .HiddenInHand()
        .Class<BlockEngineHorizontal>()
        .Material(EnumBlockMaterial.Metal)
        .MetalSounds()
        .MaxStackSize(1)
        .Handbook("enginehorizontal-*")
        .Behavior("ExOrientable")
        .SideVariant()
        .ShapeSpunPerOrientation("iiex:engine/horizontal", 180)
        .CreativeCommon("*-n")
        .FillerOffsets(Footprint)
        .Attribute("structureTurn", 180)
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    TurnedFootprint.Check(this, api.Logger);
  }

  /// <summary>The steam inlet sits on the principal's own north face (rotated with placement), not the exhaust's filler cell.</summary>
  public bool HasConnectorAt(BlockFacing face) =>
    face == ExOrientation.RotateFacing(BlockFacing.NORTH, StructureAngle);
}

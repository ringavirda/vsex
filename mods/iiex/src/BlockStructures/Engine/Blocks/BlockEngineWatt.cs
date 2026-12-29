using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Engine.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Engine.Blocks;

/// <summary>
/// The Watt engine mega-block (iron, low-pressure tier). No control rods. Repairs accept
/// iron or steel. All behavior lives in <see cref="BlockEngine"/>.
/// </summary>
[BlockRegister]
public partial class BlockEngineWatt
  : BlockEngine,
    IFillerHost,
    IEngineGeometry,
    IExBlockDefProvider {
  // Watt's steam intake sits on the footprint filler above the engine; its own cell answers only the water outlet.
  protected override BlockFacing[] BaseConnectorFaces => [BlockFacing.EAST];

  /// <summary>The intake couples on the beam column's own north face, in the footprint's frame.</summary>
  public override BlockFacing SteamInletFace =>
    ExOrientation.RotateFacing(BlockFacing.NORTH, BodyAngle);

  public override BlockPos SteamInletPos(BlockPos enginePos) =>
    enginePos.UpCopy(1);

  /// <summary>The groups of the engine column, each its drawing's top-level group.</summary>
  private static readonly string[] Groups =
  [
    "Cylinder",
    "BeamSupport",
    "Beam",
    "Piston",
    "ControlPiston",
    "Rod",
    "FeedPump",
    "FeedPumpRod",
    "Barometer",
  ];

  /// <summary>The Watt engine blocktype, built on the shared <see cref="BlockEngine.EngineShell"/>: creative only,
  /// placed whole by a single stage that pays nothing.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Watt(domain)];

  private static ExBlockDef Watt(string domain) =>
    EngineShell(
        ExBlockDef
          .Create(domain, "enginewatt", "engine/watt")
          .HiddenInHand()
          .Class<BlockEngineWatt>()
          .EntityClass<BlockEntityEngineWatt>(),
        "iiex:engine/watt"
      )
      .ShapeSelectiveElements([.. Groups.Select(g => g + "/*")])
      .Layout("iiex:engine/watt")
      .FillerOffsets([
        new FillerCellSpec(0, 1, 0, PortFace: "n", PortNetworkType: "pipe"),
      ])
      .Construction(c => c.Stage("column", _ => { }));

  protected override RepairItem[] RepairItems =>
    [new(["metalplate-iron"], 4), new(["rod-iron"], 2)];
}

using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Boiler.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Boiler.Blocks;

/// <summary>
/// The Cornish boiler mega-block (iron, low-pressure entry tier). Behavior lives in
/// <see cref="BlockBoiler"/>.
/// </summary>
[BlockRegister]
public partial class BlockBoilerCornish
  : BlockBoiler,
    IFillerHost,
    IBoilerGeometry,
    IExBlockDefProvider {
  private const int ShapeSpin = 0;

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Cornish(domain)];

  /// <summary>The top groups of the drawing the placed boiler raises, the valve seat's two fittings aside.</summary>
  internal static readonly string[] BuiltGroups =
  [
    "Stage01Bed",
    "Stage02Course1",
    "Stage03Exhaust",
    "Stage04FlueDoors",
    "Stage05FrontPlate",
    "Stage06Tube1",
    "Stage07Tube2",
    "Stage08Tube3",
    "Stage09Tube4",
    "Stage10Tube5",
    "Stage11Tube6",
    "Stage12Grate",
    "Stage13Bridge",
    "Stage14BackPlate",
    "Stage15Shell1",
    "Stage16Shell2",
    "Stage17Shell3",
    "Stage18Shell4",
    "Stage19Shell5",
    "Stage20Shell6",
    "Stage21Course2",
    "Stage22Course3",
    "Stage23Damper",
    "Stage24Front",
    "Stage25WaterGauge",
    "Stage26PressureGauge",
    "Stage27Feed",
    "Stage28Steam",
    "Stage29LowWater",
    "Stage30ManHole",
    "CoalLayers",
  ];

  private static ExBlockDef Cornish(string domain) =>
    BoilerShell(
        ExBlockDef
          .Create(domain, "boilercornish", "boiler/cornish")
          .HiddenInHand()
          .Class<BlockBoilerCornish>()
          .EntityClass<BlockEntityBoilerCornish>(),
        "iiex:boiler/cornish",
        // The barrel is drawn along local -z, the same axis the footprint below is authored on, and the front on +z,
        // toward the player, who places by the way he looks.
        ShapeSpin
      )
      .MiningTier(3)
      .ShapeSelectiveElements([.. BuiltGroups.Select(g => g + "/*")])
      // Four courses of four units under the barrel, drawn as the art's own CoalLayers/L1..L4.
      .EntityBehavior<BEBehaviorFuelBed>(
        new JObject {
          ["layers"] = 4,
          ["unitsPerLayer"] = 4,
          ["bedElement"] = "CoalLayers",
          ["layerPrefix"] = "L",
        }
      )
      .Attributes(
        new {
          feedwaterOffset = new {
            x = 0,
            y = 2,
            z = 0,
          },
          steamConnectorOffset = new {
            x = 0,
            y = 2,
            z = -5,
          },
          mainHatchOffset = new {
            x = 0,
            y = 1,
            z = 0,
          },
          manHatchOffset = new {
            x = 0,
            y = 2,
            z = -3,
          },
          fuelOffset = new {
            x = 0,
            y = 1,
            z = 0,
          },
          // The blast centre, the light sample and the steam port are deliberately distinct cells.
          explosionCenterOffset = new {
            x = 0,
            y = 1,
            z = -3,
          },
          lightSampleOffset = new {
            x = 0,
            y = 1,
            z = -5,
          },
          exhaustOutletOffset = new {
            x = 1,
            y = 0,
            z = -8,
          },
          safetyValveOffset = new {
            x = 0,
            y = 2,
            z = -6,
          },
          // Flat quad in voxels: x is the shell's inside chord at the full water line, z the inside faces of the
          // end plates. Only x and z are read; the y pair is the fire tube's height and unused.
          waterRendererBox = new {
            x1 = -5.5f,
            y1 = 9f,
            z1 = -102.8f,
            x2 = 21.5f,
            y2 = 27f,
            z2 = 14.8f,
          },
        }
      )
      // Placed finished: the one stage raises the whole drawing and pays nothing.
      .Construction(c => c.Stage("boiler", _ => { }))
      .Layout("iiex:boiler/cornish")
      .FillerOffsets([
        new FillerCellSpec(1, 0, -8, PortFace: "e", PortNetworkType: "pipe"),
        new FillerCellSpec(0, 2, -5, PortFace: "u", PortNetworkType: "pipe"),
        new FillerCellSpec(0, 2, 0, PortFace: "s", PortNetworkType: "pipe"),
      ]);
}

using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Casting.Blocks;

/// <summary>
/// The 2x2 floor flask: at its <c>floor</c> depth sand in a dug 2 x 2 pit for flat parts; at its <c>pit</c> depth a
/// 2x2x3 flask sunk two courses below the principal's, for parts cast on end. Both are placed by aiming its diagram
/// at the pit.
/// </summary>
[BlockRegister]
public partial class BlockSandCastingFloorFlask
  : BlockSandStation,
    IFillerHost,
    IExBlockDefProvider {
  #region Code-first definition

  /// <summary>Capacity in units of a cell that has been rammed but not yet impressed.</summary>
  private const int UnimpressedCapacity = 3400;

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [FloorFlask(domain)];

  /// <summary>The floor depth's <c>sandStation</c> attribute: the station and the canal's choice of cell on the principal's face.</summary>
  internal static readonly object FloorSandStation = new {
    station = "floorflask",
    feedSides = true,
  };

  /// <summary>The pit depth's <c>sandStation</c> attribute: the station, the canal's choice of cell on the
  /// principal's face, and the launder face on the principal's west side, a quarter turn clockwise from the
  /// principal's own.</summary>
  internal static readonly object PitSandStation = new {
    station = "pitflask",
    feedSides = true,
    launderFaces = new[] { new { turns = 1 } },
  };

  /// <summary>The <c>sandStation</c> attribute of a depth: the pit's is <see cref="PitSandStation"/>, any other is <see cref="FloorSandStation"/>.</summary>
  /// <param name="station">The station name of the depth.</param>
  internal static object SandStationOf(string station) =>
    station == "pitflask" ? PitSandStation : FloorSandStation;

  private static ExBlockDef FloorFlask(string domain) =>
    ShapePerDepth(
      ExBlockDef
        .Create(domain, "casting-floorflask", "casting/floorflask")
        .HiddenInHand()
        .Class<BlockSandCastingFloorFlask>()
        .EntityClass<BlockEntitySandCastingFloorFlask>()
        .HandbookPage("iiex-sandcasting")
        .HandbookExclude()
        .Material(EnumBlockMaterial.Sand)
        .Attribute("reinforcable", true)
        .Attribute("structureTurn", 180)
        .MiningTier(0)
        .Resistance(3.5f)
        .MaxStackSize(8)
        .NoDrops()
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .AttributeByType(
          "itemViewsByType",
          "*-floor-*",
          new JObject { ["held"] = "hidden" }
        )
        .AttributeByType(
          "itemViewsByType",
          "*-pit-*",
          new JObject {
            ["kind"] = "multicell",
            ["guiRotation"] = new JArray(-22.6, 0, 0),
          }
        )
        .AttributeByType("sandStationByType", "*-floor-*", FloorSandStation)
        .AttributeByType("sandStationByType", "*-pit-*", PitSandStation)
        .AttributeByType(
          "pitByType",
          "*-floor-*",
          FlaskPits.Attribute(
            domain,
            "molten-smallflask",
            FloorSand,
            "floorflask"
          )
        )
        .AttributeByType(
          "pitByType",
          "*-pit-*",
          FlaskPits.Attribute(domain, "molten-smallflask", PitSand, "pitflask")
        )
        .AttributeByType(
          MoltenSpout.AttributeKey + "ByType",
          "*-floor-*",
          BlockEntitySandCastingCell.StationSpout(
            BlockEntitySandCastingFloorFlask.TapCut
          )
        )
        .AttributeByType(
          MoltenSpout.AttributeKey + "ByType",
          "*-pit-*",
          BlockEntitySandCastingCell.StationSpout(
            BlockEntitySandCastingFloorFlask.TapCut
          )
        )
        .LayoutByType("*-floor-*", "iiex:casting/floorflask-floor")
        .LayoutByType("*-pit-*", "iiex:casting/floorflask-pit")
        .VariantGroup("depth", "floor", "pit")
        .SideVariant()
        .Texture("backing", "game:block/stone/sand/basalt")
        .Texture("burned", "game:block/clay/vessel/sides/burned")
        .Texture("andesite", GreenSandItemDefinitions.Texture)
        .Texture("sand", GreenSandItemDefinitions.Texture)
        .SideSolid(false)
        .LightAbsorption(0)
        .SideOpaque(false)
        .Sound("place", "game:block/ceramicplace")
        .Sound("break", "game:block/ceramicbreak")
        .Sound("hit", "game:block/ceramichit")
        .Sound("walk", "game:walk/stone")
    );

  /// <summary>Sand blocks the diagram click pays for the whole floor depth: the bed and the rim.</summary>
  public const int FloorSand = 2;

  /// <summary>Sand blocks the diagram click pays for the whole pit depth: the bed and three rims.</summary>
  public const int PitSand = 4;

  // The elements of each depth's one stage, which its shape draws before the stage is paid.
  private static readonly string[] FloorElements = ["Bed", "Rim", "RimLow"];

  private static readonly string[] PitElements =
  [
    "Bed",
    "RimDeep",
    "RimLow",
    "Rim",
  ];

  private static JArray BehaviorsOf(string domain, string depth) {
    bool pit = depth == "pit";
    return (JArray)
      ExBlockDef
        .Create(domain, "casting-floorflask", "casting/floorflask")
        .EntityBehavior<BEBehaviorMoltenCell>(
          new JObject {
            ["capacity"] = UnimpressedCapacity,
            ["drainFitting"] = true,
          }
        )
        .Construction(c => Stages(c, pit ? PitSand : FloorSand))
        .ToJson()["entityBehaviors"]!;
  }

  private static void Stages(ConstructionStages c, int sand) =>
    c.PlacedKey("rock")
      .Stage(
        "sand",
        s =>
          s.Require(
            "game:sand-*",
            sand,
            "iiex:rcc-ingredient-sand",
            type: "block",
            storeWildCard: "rock"
          )
      );

  private static ExBlockDef ShapePerDepth(ExBlockDef def) {
    foreach (string depth in new[] { "floor", "pit" })
      def.RootKeyByType(
        "entityBehaviorsByType",
        $"*-{depth}-*",
        BehaviorsOf(def.Domain, depth)
      );
    foreach (
      (string depth, string shape, string[] elements) in new[]
      {
        ("floor", "iiex:casting/sandcastingfloorflask", FloorElements),
        ("pit", "iiex:casting/sandcastingpitflask", PitElements),
      }
    )
      foreach (string side in new[] { "n", "e", "s", "w" })
        def.RootKeyByType(
          "shapebytype",
          $"*-{depth}-{side}",
          new JObject {
            ["base"] = shape,
            ["rotateY"] = ExOrientation.AngleFromSide(side),
            ["selectiveElements"] = new JArray(elements.Select(e => $"{e}/*")),
          }
        );
    return def;
  }

  #endregion

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    TurnedFootprint.Check(this, api.Logger);
  }

  #region Pit

  /// <inheritdoc/>
  public override string? SiteRefusal(
    IWorldAccessor world,
    BlockSelection selection
  ) =>
    base.SiteRefusal(world, selection) == null ? null : ItemDiagram.BadPitCode;

  #endregion

  /// <summary>The flask drops only the sand paid for it, never itself.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) => [];

  /// <inheritdoc/>
  protected override string HelpFamily => "iiex:floorflask";
}

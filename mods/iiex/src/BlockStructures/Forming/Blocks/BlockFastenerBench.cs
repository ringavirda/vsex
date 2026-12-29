using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Benches;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.BlockStructures.Forming.Blocks;

/// <summary>
/// The three fastener benches - the nail cutter, the bolt cutter and the riveter - sharing one class and one
/// <see cref="BlockEntityFastenerBench"/>: an mpshaft consumer with a die fitted, a press that comes
/// down on a stroke, and a blank that goes in whole.
/// </summary>
[BlockRegister]
public partial class BlockFastenerBench
  : BlockNetworkNode,
    IExBlockDefProvider,
    IFillerHost,
    IFillerInteractionTarget,
    IHandbookOperatingHelp,
    IMegablockPlacement,
    IClickPipelineHost,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    HiddenLips(this, world);

  /// <summary>The block, asked before the item held while sneaking, so a piece goes into it and not onto the ground
  /// on top of it.</summary>
  public BlockFastenerBench() {
    PlacedPriorityInteract = true;
    _clicks = new ClickPipeline().Rule("bench", Work);
  }

  public override string NetworkType => "mpshaft";

  #region Code-first definition

  /// <summary>The bolt cutter's and the riveter's tray walls and floor, by full path; the bin levels under the
  /// tray are left out and shown by <see cref="BlockEntityFastenerBench.ShownGroups"/>.</summary>
  private static readonly string[] TrayWalls =
  [
    "Tray/Back",
    "Tray/Front",
    "Tray/SideW",
    "Tray/SideE",
    "Tray/Floor",
  ];

  /// <summary>The nail cutter's casing by full path, less the bed knife that <see cref="ToolGroups"/> shows once the
  /// cutters are fitted.</summary>
  internal static readonly string[] NailCasing =
  [
    .. new[]
    {
      "FrontRail",
      "CheekEFront",
      "CheekWFront",
      "CheekE",
      "CheekW",
      "HousingFoot",
      "Cube48",
      "Cube51",
      "Cube52",
      "Cube61",
      "Cube87",
      "Bolt1",
      "Bolt2",
      "Bolt3",
      "Bolt4",
      "CheekWLegN",
      "CheekWLegS",
      "CheekWHaunchN",
      "CheekWHaunchS",
      "CheekELegN",
      "CheekELegS",
      "CheekEHaunchN",
      "CheekEHaunchS",
      "FootLipN",
    }.Select(n => "MachineCasing/Cube29/" + n),
    .. new[] { "Cube555", "Cube556", "Cube557", "Cube558", "FixedDie" }.Select(
      n => "MachineCasing/Cube29/Cube78/" + n
    ),
    "MachineCasing/Cube29East",
    "MachineCasing/Cube29Lintel",
    "MachineCasing/Cube29Sill",
  ];

  /// <summary>The shape groups a fitted tool draws, by the tool's item code with the thread die's metal variant
  /// dropped.</summary>
  internal static readonly IReadOnlyDictionary<string, string[]> ToolGroups =
    new Dictionary<string, string[]> {
      [BenchDieItemDefinitions.NailCuttersCode] =
      [
        "MachineCasing/Cube29/Cube78/BedKnife/*",
        "CutterGroup/Cutter/CutterBlade/*",
        "CutterGroup/Cutter/CutterEdge/*",
      ],
      ["die-rivet"] = ["DieRivet/*"],
      ["die-bolt"] = ["DieBolt/*"],
      [BenchDieItemDefinitions.ThreadDieCode] = ["ThreadDie/*", "ThreadTap/*"],
    };

  /// <summary>The groups the tool in a die slot draws.</summary>
  /// <param name="tool">The tool's item code.</param>
  /// <returns>The entry of <see cref="ToolGroups"/>, or none for a tool without a drawing, any tool of another
  /// mod's domain included; such a tool is drawn from its item.</returns>
  internal static string[] GroupsOf(AssetLocation tool) =>
    tool.Domain == "iiex"
    && ToolGroups.TryGetValue(
      tool.Path.StartsWith(BenchDieItemDefinitions.ThreadDieCode)
        ? BenchDieItemDefinitions.ThreadDieCode
        : tool.Path,
      out string[]? drawn
    )
      ? drawn
      : [];

  // The stock each bench's shape draws as a piece in work, by the block's type variant.
  private static readonly IReadOnlyDictionary<string, string[]> DrawnStock =
    new Dictionary<string, string[]> {
      [NailCutter] = ["iiex:nailplate"],
      [BoltCutter] = ["iiex:" + FastenerItemDefinitions.BoltBlankCode],
      [Riveter] =
      [
        "iiex:headingrod",
        "iiex:smallsquare",
        "iiex:stock-smallsquare",
      ],
    };

  /// <summary>Whether a bench's shape draws <paramref name="stock"/> as its piece in work.</summary>
  /// <param name="machine">The block's <c>type</c> variant.</param>
  /// <param name="stock">The piece's item or block code.</param>
  internal static bool DrawsStock(string machine, AssetLocation stock) =>
    DrawnStock.TryGetValue(machine, out string[]? drawn)
    && drawn.Contains(stock.ToString());

  /// <summary>The nail cutter's tray walls and handle, by full path, without its bin levels.</summary>
  private static readonly string[] NailTrayWalls =
  [
    "NailTray/Box/SideW",
    "NailTray/Box/SideE",
    "NailTray/Box/EndN",
    "NailTray/Box/EndS",
    "NailTray/Box/Handle",
  ];

  /// <summary>The nail cutter's <c>type</c> variant.</summary>
  public const string NailCutter = "nailcutter";

  /// <summary>The <c>type</c> state of the nail cutter's mirrored hand, its shaft port on the east side.</summary>
  private const string NailMirror = NailCutter + "mirror";

  /// <summary>The bolt cutter's <c>type</c> variant.</summary>
  public const string BoltCutter = "boltcutter";

  /// <summary>The riveter's <c>type</c> variant.</summary>
  public const string Riveter = "riveter";

  /// <summary>Iron rods the riveter's third stage pays: the eccentric's rod and the slide, one a part.</summary>
  public const int RiveterLeverRods = 2;

  /// <summary>Forged levers the riveter's third stage pays: the top lever and the toggle lever.</summary>
  public const int RiveterLevers = 2;

  /// <summary>Forged links the riveter's third stage pays: the toggle link and the two header links.</summary>
  public const int RiveterLinks = 3;

  /// <summary>Forged rack bars the bolt cutter's carriage stage pays: the die rack and the tap rack.</summary>
  public const int BoltCutterRackBars = 2;

  /// <summary>Iron rods the nail machine's cutter stage pays: the transmission rod and the cutter rod.</summary>
  public const int NailCutterRods = 2;

  /// <summary>Forged links the nail machine's cutter stage pays: the two ram links, the toggle link and the grip link.</summary>
  public const int NailCutterLinks = 4;

  /// <summary>Forged levers the nail machine's cutter stage pays: the leaver and the toggle lever.</summary>
  public const int NailCutterLevers = 2;

  /// <summary>Iron rods the bolt cutter's carriage stage pays: the die and tap quill shafts, the die and tap
  /// screws and the rod bracket's rod, one a part.</summary>
  public const int BoltCutterCarriageRods = 5;

  /// <summary>Forged levers the bolt cutter's trip stage pays: the cross shaft's two lever arms, catch, reset arm,
  /// spring arm and handle, one a part.</summary>
  public const int BoltCutterLevers = 6;

  /// <summary>Bolts the bolt cutter's carriages draw: the two rod bracket bolts of the die carriage.</summary>
  public const int BoltCutterCarriageBolts = 2;

  /// <summary>Bolts the bolt cutter's trip draws: two on the strap and two on the catch.</summary>
  public const int BoltCutterTripBolts = 4;

  /// <summary>Bolts the riveter's top group draws, all on the head bracket.</summary>
  public const int RiveterTopBolts = 4;

  /// <summary>The id of the bin's selection box on a bench that has one.</summary>
  public const string BinControl = "bin";

  /// <summary>The bench blocktypes, each with four horizontal orientations: the bolt cutter named for the face its
  /// one port is on, the nail cutter for the face its tray and feed window look to, the riveter for the face its
  /// bed and bin are on.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      NailBench(domain, mirrored: false),
      NailBench(domain, mirrored: true),
      ExBlockDef
        .Create(domain, "forming", "forming/boltcutter")
        .HiddenInHand()
        .Class<BlockFastenerBench>()
        .EntityClass<BlockEntityFastenerBench>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .VariantGroup("type", BoltCutter)
        .VariantGroup("orientation", "n", "e", "s", "w")
        .NetworkOriented()
        .ShapeByType("*-s", "iiex:forming/boltcutter", rotateY: 0)
        .ShapeByType("*-e", "iiex:forming/boltcutter", rotateY: 90)
        .ShapeByType("*-n", "iiex:forming/boltcutter", rotateY: 180)
        .ShapeByType("*-w", "iiex:forming/boltcutter", rotateY: 270)
        .HandbookPage("iiex-fastenerbenches")
        .Attribute("structureTurn", 180)
        .Attribute("placed", new { front = "north", worked = true })
        .Layout("iiex:forming/boltcutter")
        .ShapeSelectiveElements([
          "Cabinet/*",
          "Head/*",
          "RearStandard/*",
          "Bed/*",
          "Oil/*",
          "Legs/*",
          .. TrayWalls.Select(w => w + "/*"),
        ])
        .Behavior("BlockEntityInteract")
        .Behavior("ExMegablock")
        .Construction(c =>
          c.Stage("frame", _ => { })
            .Stage(
              "spindles",
              s =>
                s.Require(
                    $"{domain}:{SpurGearItemDefinitions.Code}",
                    2,
                    $"{domain}:rcc-ingredient-boltcutterwheels"
                  )
                  .Require(
                    $"{domain}:{PinionItemDefinitions.Code}",
                    1,
                    $"{domain}:rcc-ingredient-boltcutterpinion"
                  )
                  .Require(
                    $"{domain}:mpenergy-shaft-main-ns",
                    1,
                    $"{domain}:rcc-ingredient-boltcuttershaft",
                    type: "block"
                  )
                  .Require(
                    $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                    7,
                    $"{domain}:rcc-ingredient-boltcutterbushes"
                  )
                  .Tool(StageTools.Wrench)
                  .OpensPorts()
            )
            .Stage(
              "carriages",
              s =>
                s.Require(
                    $"{domain}:{PinionItemDefinitions.Code}",
                    2,
                    $"{domain}:rcc-ingredient-boltcutterrackpinions"
                  )
                  .Require(
                    $"{domain}:cast-boltcutter-diecarriage",
                    1,
                    $"{domain}:rcc-ingredient-boltcutterdiecarriage"
                  )
                  .Require(
                    $"{domain}:cast-boltcutter-tapcarriage",
                    1,
                    $"{domain}:rcc-ingredient-boltcuttertapcarriage"
                  )
                  .Require(
                    $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                    8,
                    $"{domain}:rcc-ingredient-boltcutterbearings"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(BoltCutterCarriageBolts),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.RackBarCode}",
                    BoltCutterRackBars,
                    $"{domain}:rcc-ingredient-rackbar"
                  )
                  .RequireIronRod(domain, BoltCutterCarriageRods)
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "trip",
              s =>
                s.RequireIronRod(domain, 1)
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                    BoltCutterLevers,
                    $"{domain}:rcc-ingredient-lever"
                  )
                  .Require(
                    $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                    2,
                    $"{domain}:rcc-ingredient-boltcuttercrossbearings"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(BoltCutterTripBolts),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
        )
        .CreativeCommon("*-s")
        .LightAbsorption(0)
        // The head and the carriages overhang their cells; the placed cell is solid but must not cull neighbour faces.
        .SolidNonOpaque(),
      ExBlockDef
        .Create(domain, "forming", "forming/riveter")
        .HiddenInHand()
        .Class<BlockFastenerBench>()
        .EntityClass<BlockEntityFastenerBench>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .VariantGroup("type", Riveter)
        .VariantGroup("orientation", "n", "e", "s", "w")
        .NetworkOriented()
        .ShapeByType("*-w", "iiex:forming/riveter", rotateY: 0)
        .ShapeByType("*-s", "iiex:forming/riveter", rotateY: 90)
        .ShapeByType("*-e", "iiex:forming/riveter", rotateY: 180)
        .ShapeByType("*-n", "iiex:forming/riveter", rotateY: 270)
        .HandbookPage("iiex-fastenerbenches")
        .Attribute("structureTurn", 270)
        .Attribute("placed", new { front = "west", worked = true })
        .Layout("iiex:forming/riveter")
        .FillerOffsets([
          new FillerCellSpec(
            0,
            1,
            0,
            AllowAttach: true,
            Behaviors: [RiveterPort]
          ),
        ])
        .ShapeSelectiveElements(["Base/*", .. TrayWalls.Select(w => w + "/*")])
        .Behavior("BlockEntityInteract")
        .Behavior("ExMegablock")
        .Construction(c =>
          c.Stage("frame", _ => { })
            .Stage(
              "shaft",
              s =>
                s.Require(
                    $"{domain}:mpenergy-shaft-main-ns",
                    1,
                    $"{domain}:rcc-ingredient-riveterdriveshaft",
                    type: "block"
                  )
                  .Require(
                    $"{domain}:{MachinedRodItemDefinitions.TurnedRodCode}",
                    1,
                    $"{domain}:rcc-ingredient-rivetercamshaft"
                  )
                  .Require(
                    $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                    4,
                    $"{domain}:rcc-ingredient-riveterbearing"
                  )
                  .Require(
                    $"{domain}:{SpurGearItemDefinitions.Code}",
                    1,
                    $"{domain}:rcc-ingredient-transmissiongears"
                  )
                  .Require(
                    $"{domain}:{PinionItemDefinitions.Code}",
                    1,
                    $"{domain}:rcc-ingredient-transmissionpinion"
                  )
                  .Tool(StageTools.Wrench)
                  .OpensPorts()
            )
            .Stage(
              "press",
              s =>
                s.Require(
                    $"{domain}:cast-rivetmachine-rivetblock",
                    1,
                    $"{domain}:rcc-ingredient-riveterblock"
                  )
                  .Require(
                    $"{domain}:cast-rivetmachine-headgear",
                    1,
                    $"{domain}:rcc-ingredient-riveterheadgear"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(RiveterTopBolts),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                    RiveterLevers,
                    $"{domain}:rcc-ingredient-lever"
                  )
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.LinkCode}",
                    RiveterLinks,
                    $"{domain}:rcc-ingredient-link"
                  )
                  .RequireIronRod(domain, RiveterLeverRods)
                  .Tool(StageTools.Wrench)
            )
        )
        .CreativeCommon("*-w")
        .LightAbsorption(0)
        // The press overhangs its cell; the placed cell is solid but must not cull neighbour faces.
        .SolidNonOpaque(),
    ];

  private static ExBlockDef NailBench(string domain, bool mirrored) {
    string type = mirrored ? NailMirror : NailCutter;
    string shape = "iiex:forming/" + type;
    ExBlockDef def = ExBlockDef
      .Create(domain, "forming", "forming/" + type)
      .HiddenInHand()
      .Class<BlockFastenerBench>()
      .EntityClass<BlockEntityFastenerBench>()
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/anvil")
      .MaxStackSize(1)
      .VariantGroup("type", type)
      .VariantGroup("orientation", "n", "e", "s", "w")
      .NetworkOriented()
      .ShapeByType("*-s", shape, rotateY: 0)
      .ShapeByType("*-e", shape, rotateY: 90)
      .ShapeByType("*-n", shape, rotateY: 180)
      .ShapeByType("*-w", shape, rotateY: 270)
      .HandbookPage("iiex-fastenerbenches")
      .Handbook("forming-nailcutter-*")
      .Behavior(
        "ExSideChoice",
        new {
          key = "type",
          drawn = NailCutter,
          mirror = NailMirror,
          face = "west",
        }
      )
      .Attribute("structureTurn", 180)
      .Attribute("placed", new { front = "south", worked = true })
      .Layout(shape)
      .FillerOffsets([
        new FillerCellSpec(
          0,
          1,
          -1,
          AllowAttach: true,
          Behaviors: [mirrored ? NailPortEast : NailPortWest]
        ),
      ])
      .ShapeSelectiveElements([
        "Base/*",
        .. NailCasing.Select(w => w + "/*"),
        .. NailTrayWalls.Select(w => w + "/*"),
      ])
      .Behavior("BlockEntityInteract")
      .Behavior("ExMegablock")
      .Construction(c =>
        c.Stage("frame", _ => { })
          .Stage(
            "shaft",
            s =>
              s.Require(
                  $"{domain}:mpenergy-shaft-main-ns",
                  1,
                  $"{domain}:rcc-ingredient-nailshaft",
                  type: "block"
                )
                .Require(
                  $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                  2,
                  $"{domain}:rcc-ingredient-nailbush"
                )
                .Require(
                  $"{domain}:cast-nailmachine-wheel",
                  1,
                  $"{domain}:rcc-ingredient-nailwheel"
                )
                .Tool(StageTools.Wrench)
                .OpensPorts()
          )
          .Stage(
            "cutter",
            s =>
              s.Require(
                  $"{domain}:cast-nailmachine-cutter",
                  1,
                  $"{domain}:rcc-ingredient-nailcutter"
                )
                .Require(
                  $"{domain}:cast-nailmachine-ramlever",
                  1,
                  $"{domain}:rcc-ingredient-nailramlever"
                )
                .Require(
                  $"{domain}:cast-nailmachine-headingram",
                  1,
                  $"{domain}:rcc-ingredient-nailheadingram"
                )
                .Require(
                  $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                  NailCutterLevers,
                  $"{domain}:rcc-ingredient-lever"
                )
                .Require(
                  $"{domain}:{ForgedPartItemDefinitions.LinkCode}",
                  NailCutterLinks,
                  $"{domain}:rcc-ingredient-link"
                )
                .RequireIronRod(domain, NailCutterRods)
                .Tool(StageTools.Wrench)
          )
      )
      .LightAbsorption(0)
      // The press overhangs its cell; the placed cell is solid but must not cull neighbour faces.
      .SolidNonOpaque();
    return mirrored ? def : def.CreativeCommon("*-s");
  }

  /// <summary>Whether the shaft port on the drawing's <paramref name="local"/> face of <paramref name="block"/> shows
  /// its <c>LipN</c> half: the world face it turns to is the N face of a main shaft along that axis.</summary>
  /// <param name="block">A fastener bench blocktype, read for its shape rotation.</param>
  /// <param name="local">The port's face in the drawing, one of the four horizontal faces.</param>
  /// <param name="world">The world the main shaft blocktypes of the block's domain are registered in.</param>
  /// <returns>True for <c>LipN</c>, false for <c>LipS</c>; null when no main shaft blocktype along that axis is
  /// registered.</returns>
  internal static bool? PortShowsLipN(
    Block block,
    BlockFacing local,
    IWorldAccessor world
  ) {
    // Where the drawing's south face turns to.
    BlockFacing south = ShaftEnds.NorthFace(block);
    BlockFacing face =
      local == BlockFacing.SOUTH ? south
      : local == BlockFacing.NORTH ? south.Opposite
      : local == BlockFacing.EAST ? south.GetCCW()
      : south.GetCW();
    Block? shaft = world.GetBlock(
      new AssetLocation(
        block.Code.Domain,
        "mpenergy-shaft-main-" + (face.Axis == EnumAxis.X ? "we" : "ns")
      )
    );
    return shaft == null ? null : face == ShaftEnds.NorthFace(shaft);
  }

  /// <summary>The lip half each shaft port of <paramref name="block"/> hides, as <see cref="PortShowsLipN"/> picks
  /// it.</summary>
  /// <param name="block">A fastener bench blocktype.</param>
  /// <param name="world">The world the main shaft blocktypes are registered in.</param>
  /// <returns>Element names. A port whose axis has no main shaft blocktype hides none.</returns>
  internal static string[] HiddenLips(Block block, IWorldAccessor world) =>
    [
      .. (
        MachineOf(block) switch
        {
          NailCutter =>
          [
            (
              "CouplingW",
              block.Variant["type"] == NailMirror
                ? BlockFacing.EAST
                : BlockFacing.WEST
            ),
          ],
          BoltCutter => [("CouplingS", BlockFacing.SOUTH)],
          Riveter =>
          [
            ("CouplingN", BlockFacing.NORTH),
            ("CouplingS", BlockFacing.SOUTH),
          ],
          _ => Array.Empty<(string Port, BlockFacing Face)>(),
        }
      ).SelectMany(p =>
        ShaftEnds.HiddenHalf(p.Port, PortShowsLipN(block, p.Face, world))
      ),
    ];

  #endregion

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    TurnedFootprint.Check(this, api.Logger);
  }

  #region Footprints

  /// <summary>The nail cutter's shaft port: the west end of the drawn shaft, a single end.</summary>
  private static readonly FillerBehaviorSpec NailPortWest = NailPort("west");

  /// <summary>The mirrored nail cutter's shaft port, the east end of its shaft.</summary>
  private static readonly FillerBehaviorSpec NailPortEast = NailPort("east");

  private static FillerBehaviorSpec NailPort(string face) =>
    FillerBehaviorSpec.Of<BEBehaviorBenchPort>(
      face,
      new { networkType = "mpshaft" }
    );

  /// <summary>The riveter's shaft port: the drawn shaft's cell, coupling on its north and south faces so a run
  /// carries on through the bench.</summary>
  private static readonly FillerBehaviorSpec RiveterPort =
    FillerBehaviorSpec.Of<BEBehaviorBenchPort>(
      "north",
      new { networkType = "mpshaft", passThrough = true }
    );

  /// <summary>Where the interaction cell sits for each machine, in the authored frame: the one its shape and footprint
  /// are drawn in, whose orientation token is <see cref="AuthoredToken"/>.</summary>
  private static readonly Dictionary<string, Vec3i> Faces = new() {
    [NailCutter] = new Vec3i(0, 1, 0),
    [BoltCutter] = new Vec3i(0, 0, -1),
    [Riveter] = new Vec3i(-1, 0, 0),
  };

  /// <summary>The horizontal direction each machine's worked side lies in from the principal, in the authored
  /// frame: the nail cutter's tray and feed window, the bolt cutter's bed, the riveter's bed and bin.</summary>
  private static readonly Dictionary<string, Vec3i> Fronts = new() {
    [NailCutter] = new Vec3i(0, 0, 1),
    [BoltCutter] = new Vec3i(0, 0, -1),
    [Riveter] = new Vec3i(-1, 0, 0),
  };

  /// <summary>The orientation token of the frame each machine's shape and footprint are authored in.</summary>
  private static string AuthoredToken(string type) =>
    type == Riveter ? "w" : "s";

  /// <summary>The orientation the recipe crafts, which breaking or picking the bench gives back whichever way it
  /// stood.</summary>
  protected override string GetFallbackOrientation(string? type) =>
    AuthoredToken(MachineKey);

  /// <summary>The cell each machine's shaft port is on, in the authored frame, as an offset from the principal:
  /// a filler for the nail cutter and the riveter, the principal itself for the bolt cutter.</summary>
  private static readonly Dictionary<string, Vec3i> Ports = new() {
    [NailCutter] = new Vec3i(0, 1, -1),
    [BoltCutter] = new Vec3i(0, 0, 0),
    [Riveter] = new Vec3i(0, 1, 0),
  };

  /// <summary>The machine's cells, from its layout or its definition, read by the shared helper.</summary>
  public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);

  private int Turn => ((IFillerHost)this).StructureAngle;

  /// <summary>Which of the three benches this block is; both hands of the nail cutter are
  /// <see cref="NailCutter"/>.</summary>
  public string MachineKey => MachineOf(this) ?? NailCutter;

  /// <summary>The bench <paramref name="block"/> is, as <see cref="MachineKey"/> says it.</summary>
  /// <param name="block">Any block, or null.</param>
  /// <returns>The <c>type</c> state, the drawn hand's for a mirrored one; null without one.</returns>
  internal static string? MachineOf(Block? block) =>
    block?.Variant?["type"] is { } type
      ? type == NailMirror
        ? NailCutter
        : type
      : null;

  /// <summary>The world position of the cell the player works at, rotated into the placed
  /// orientation.</summary>
  public BlockPos FaceCell(BlockPos pos) {
    Vec3i local = Faces.TryGetValue(MachineKey, out Vec3i? f)
      ? f
      : Faces[NailCutter];
    Vec3i r = ExOrientation.RotateOffset(local, Turn);
    return pos.AddCopy(r.X, r.Y, r.Z);
  }

  /// <summary>The horizontal direction the working face lies in from the principal, in the placed orientation.</summary>
  /// <returns>A unit vector in X and Z.</returns>
  internal Vec3i WorkedFaceDirection() {
    Vec3i r = ExOrientation.RotateOffset(
      Fronts.TryGetValue(MachineKey, out Vec3i? f) ? f : Fronts[NailCutter],
      Turn
    );
    return new Vec3i(r.X, 0, r.Z);
  }

  /// <summary>The world position of the cell the shaft port is on, rotated into the placed orientation.</summary>
  /// <param name="pos">The principal's position.</param>
  /// <returns>The principal's own cell for the bolt cutter; for the nail cutter and the riveter the footprint
  /// cell that hosts the port.</returns>
  public BlockPos PortCell(BlockPos pos) {
    Vec3i r = ExOrientation.RotateOffset(
      Ports.TryGetValue(MachineKey, out Vec3i? p) ? p : Ports[NailCutter],
      Turn
    );
    return pos.AddCopy(r.X, r.Y, r.Z);
  }

  /// <summary>Whether the shaft port is on a footprint cell and not on the principal: the nail cutter's and the
  /// riveter's are, and their principals carry no connector.</summary>
  private bool PortIsHosted => MachineKey != BoltCutter;

  /// <summary>As the orientation says on the bolt cutter, whose port is on the principal; none on the benches whose
  /// port is on a footprint cell.</summary>
  public override bool HasConnectorAt(BlockFacing face) =>
    !PortIsHosted && base.HasConnectorAt(face);

  /// <summary>The bolt cutter's shaft end, joined to the run only once the drive stage is paid.</summary>
  public override bool HasConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) =>
    world.GetBlockEntity(pos) is BlockEntityFastenerBench { DriveFitted: true }
    && HasConnectorAt(face);

  /// <summary>The shaft end as drawn, so a neighbour orients toward it while the stage is unpaid.</summary>
  protected override bool ShapeConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => HasConnectorAt(face);

  /// <summary>The orientation's faces on the bolt cutter; none on the benches whose port is on a footprint
  /// cell.</summary>
  public override BlockFacing[]? GetConnectorFaces() =>
    PortIsHosted ? [] : base.GetConnectorFaces();

  /// <summary>Every orientation the type lists on the benches whose port is on a footprint cell: their principals
  /// carry no connector, so a neighbour's shaft decides none of them; the bolt cutter's follows its shaft
  /// neighbours.</summary>
  protected override string[] ComputeValidOrientations(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    string type,
    string? currentOrientation
  ) =>
    PortIsHosted
      ? AllowedOrientations.TryGetValue(type, out string[]? all)
        ? all
        : []
      : base.ComputeValidOrientations(
        blockAccessor,
        pos,
        type,
        currentOrientation
      );

  #endregion

  #region Interaction

  private readonly ClickPipeline _clicks;

  /// <summary>An unbuilt machine hands a click to the construction; a built one lets a wrench free a held
  /// blank, a die fit itself, a stack on the face start a feed that goes on while the button is held, an empty
  /// hand on the bin take the product out, and sneaking empty-handed take the die back. A built machine passes
  /// any other click to the held item.</summary>
  public ClickPipeline Clicks => _clicks;

  // A shift click with a block in hand on the principal's own cell is left to its placing.
  private ClickAnswer Work(StructureClick click) =>
    !(
      click.ClickedCell.Equals(click.PrincipalSelection.Position)
      && StationClick.PlacesBlock(click.Player)
    )
    && HandleInteract(
      click.World,
      click.Player,
      click.PrincipalSelection,
      click.ClickedCell
    )
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => _clicks.Run(world, byPlayer, blockSel, null);

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    ControlPress.Holds(byPlayer, blockSel.Position)
    || HandleStep(world, byPlayer, blockSel, blockSel.Position, secondsUsed)
    || base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    EndFeed(world, byPlayer, blockSel, "stop", secondsUsed);
    base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  public override bool OnBlockInteractCancel(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    EnumItemUseCancelReason cancelReason
  ) {
    EndFeed(world, byPlayer, blockSel, "cancel-" + cancelReason, secondsUsed);
    return base.OnBlockInteractCancel(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      cancelReason
    );
  }

  /// <summary>Ends the feed of the hold that stopped: the client's hand draws the stack again, the bench takes
  /// no more from a late step and gives back the piece the hold was working. The client logs why the hold ended
  /// (<paramref name="kind"/>: stop, cancel with its reason, or a step that refused) with its length in seconds.</summary>
  private static void EndFeed(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection sel,
    string kind,
    float secondsUsed
  ) {
    if (world.Side == EnumAppSide.Client) {
      world.Logger.Debug(
        "[iiex] bench hold ended: {0} after {1:0.00} s",
        kind,
        secondsUsed
      );
      HeldFeed.Release();
    } else if (
        world.BlockAccessor.GetBlockEntity(sel.Position)
        is BlockEntityFastenerBench bench
      ) {
      bench.Feeding = false;
      bench.ReleasePiece(byPlayer);
    }
  }

  private bool HandleInteract(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection sel,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(sel.Position)
      is not BlockEntityFastenerBench { IsConstructed: true } bench
    )
      return false;

    ItemSlot? slot = byPlayer.InventoryManager?.ActiveHotbarSlot;
    ItemStack? held = slot?.Itemstack;

    if (IsWrench(held) && bench.PieceInWork != null)
      return FreeStuckBlank(world, byPlayer, bench);
    if (bench.IsDie(held))
      return FitDie(world, byPlayer, bench, slot!);
    if (held == null) {
      if (bench.HasBin && OnBin(bench, sel))
        return TakeBin(world, byPlayer, bench);
      if (byPlayer.Entity.Controls.ShiftKey)
        return TakeDie(world, byPlayer, bench);
      return bench.PieceInWork != null
        && OnFeed(bench, sel, clickedCell)
        && Hold(world, bench);
    }

    return OnFeed(bench, sel, clickedCell)
      && Feed(world, byPlayer, bench, held, start: true);
  }

  private bool HandleStep(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection sel,
    BlockPos clickedCell,
    float secondsUsed
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(sel.Position)
      is not BlockEntityFastenerBench { IsConstructed: true } bench
    )
      return false;
    if (!OnFeed(bench, sel, clickedCell)) {
      if (world.Side == EnumAppSide.Client)
        world.Logger.Debug(
          "[iiex] bench hold ended: aim off the feed after {0:0.00} s",
          secondsUsed
        );
      return false;
    }

    ItemStack? held = byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    if (held == null) {
      // The client's hand empties when the server takes the last piece, before the bench's own update shows it.
      if (bench.PieceInWork != null) {
        if (world.Side == EnumAppSide.Client)
          HeldFeed.Hold(Environment.TickCount64);
        return true;
      }
      if (
        world.Side == EnumAppSide.Client
        && HeldFeed.IsFeeding(Environment.TickCount64)
      )
        return true;
      EndFeed(world, byPlayer, sel, "no-piece", secondsUsed);
      return false;
    }
    return Feed(world, byPlayer, bench, held, start: false);
  }

  private bool OnBin(BlockEntityFastenerBench bench, BlockSelection sel) =>
    ControlHit.Of(this, bench, sel).Ids.Contains(BinControl);

  /// <summary>The controls of the bolt cutter a blank is fed at: the operator's.</summary>
  private static readonly string[] BoltCutterFeedControls = ["operator"];

  /// <summary>The control of the nail cutter a plate is fed at.</summary>
  public const string PlateControl = "plate";

  /// <summary>The control of the riveter a rod is fed at.</summary>
  public const string RodControl = "rod";

  /// <summary>The control of the bolt cutter and the riveter that is a lever, not a place to feed.</summary>
  public const string HandleControl = "handle";

  /// <summary>Whether the click is on the place this bench takes a stack: the bolt cutter's operator control on any cell, the other benches' working face cell or their feed control.</summary>
  private bool OnFeed(
    BlockEntityFastenerBench bench,
    BlockSelection sel,
    BlockPos clickedCell
  ) {
    IReadOnlyList<string> ids = ControlHit.Of(this, bench, sel).Ids;
    return MachineKey switch {
      BoltCutter => ids.Any(BoltCutterFeedControls.Contains),
      NailCutter => ids.Contains(PlateControl)
        || clickedCell.Equals(FaceCell(sel.Position)),
      _ => ids.Contains(RodControl)
        || clickedCell.Equals(FaceCell(sel.Position)),
    };
  }

  /// <summary>The controls a die is fitted at or taken back from: the nail cutter's and the bolt cutter's die, which
  /// the operator answers to, and the riveter's top die.</summary>
  private bool OnDie(BlockEntityFastenerBench bench, BlockSelection sel) =>
    ControlHit
      .Of(this, bench, sel)
      .Ids.Any(id =>
        MachineKey switch {
          NailCutter or BoltCutter => id == "die",
          Riveter => id == "topdie",
          _ => false,
        }
      );

  private static bool IsWrench(ItemStack? stack) =>
    stack?.Collectible?.Code?.FirstCodePart() == "wrench";

  private static bool FreeStuckBlank(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityFastenerBench bench
  ) {
    if (world.Side != EnumAppSide.Server)
      return true;

    ItemStack? freed = bench.ReleaseStuckBlank();
    world.GiveOrDrop(byPlayer, freed, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  private static bool FitDie(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityFastenerBench bench,
    ItemSlot slot
  ) {
    ControlPress.Take(byPlayer, bench.Pos);
    if (world.Side != EnumAppSide.Server)
      return true;

    if (!bench.TakesDie(slot.Itemstack)) {
      RefuseDie(bench, byPlayer, slot.Itemstack!);
      return true;
    }

    ItemStack offered = slot.TakeOut(1);
    if (!bench.TryFitDie(offered, out ItemStack? previous)) {
      // Refused mid-stroke: the die goes straight back.
      slot.Itemstack = offered;
      slot.MarkDirty();
      return true;
    }

    slot.MarkDirty();
    world.GiveOrDrop(byPlayer, previous, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  // Names the machine the die's jobs are for, the die staying in the hand.
  private static void RefuseDie(
    BlockEntityFastenerBench bench,
    IPlayer byPlayer,
    ItemStack die
  ) =>
    (byPlayer as IServerPlayer)?.SendIngameError(
      BenchLines.OtherDie(
        BenchDieItemDefinitions.Bare(
          BenchDieItemDefinitions.JobsOfDie(bench.Jobs, die)[0].Job
        )
      )
    );

  private static bool TakeDie(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityFastenerBench bench
  ) {
    ControlPress.Take(byPlayer, bench.Pos);
    if (world.Side != EnumAppSide.Server)
      return true;
    if (!bench.TryFitDie(null, out ItemStack? previous) || previous == null)
      return true;

    world.GiveOrDrop(byPlayer, previous, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  /// <summary>Takes one piece of the held stack when the bench is free and the bin has room. A start answers
  /// true whatever was taken, so the click is the bench's; a step answers whether the feed goes on, which it
  /// does while the bench is busy with the piece it took and the hand still holds a job's input.</summary>
  private static bool Feed(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityFastenerBench bench,
    ItemStack held,
    bool start
  ) {
    if (world.Side != EnumAppSide.Server) {
      bool goes = bench.CanFeed(held);
      if (goes)
        HeldFeed.Hold(Environment.TickCount64);
      else
        HeldFeed.Release();
      return start || goes;
    }

    if (
      BlockEntityFastenerBench.RefusePartWorked(
        held,
        start ? byPlayer : null,
        bench.MachineKey
      )
    )
      return start;

    if (start)
      bench.Feeding = true;
    else if (!bench.Feeding)
      return false;

    BenchDecision decision = bench.TryPress(held);
    switch (decision.Verdict) {
      case BenchVerdict.Ok:
        // Consumed one at a time; the piece under the press is the machine's now.
        byPlayer.InventoryManager?.ActiveHotbarSlot?.TakeOut(1);
        byPlayer.InventoryManager?.ActiveHotbarSlot?.MarkDirty();
        return true;
      case BenchVerdict.Busy:
        bench.Resume();
        if (start && bench.PieceInWork?.Collectible != held.Collectible)
          Report(
            byPlayer,
            decision.Verdict,
            bench.MachineKey,
            midStroke: bench.StrokeRuns
          );
        return true;
      case BenchVerdict.BinFull:
        if (start && decision.Job is { } job)
          Report(
            byPlayer,
            decision.Verdict,
            bench.MachineKey,
            bench.BinHoldsOtherThan(job),
            bench.Bin?.GetName() ?? "",
            bench.ProductName(job)
          );
        return start;
      default:
        if (start)
          Report(byPlayer, decision.Verdict, bench.MachineKey);
        return start;
    }
  }

  /// <summary>A hold with an empty hand on the face of a bench that has a piece in the press: the feed begins and
  /// an idle piece starts its stroke.</summary>
  private static bool Hold(IWorldAccessor world, BlockEntityFastenerBench bench) {
    if (world.Side == EnumAppSide.Server) {
      bench.Feeding = true;
      bench.Resume();
    } else
      HeldFeed.Hold(Environment.TickCount64);
    return true;
  }

  private static bool TakeBin(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityFastenerBench bench
  ) {
    if (world.Side != EnumAppSide.Server)
      return true;
    if (bench.TakeBin() is not { } product)
      return true;

    world.GiveOrDrop(byPlayer, product, byPlayer.Entity.Pos.XYZ);
    return true;
  }

  /// <summary>The feed is read by the hold itself, so the filler's step needs no cell of its own; until the
  /// machine is built the construction takes the hold.</summary>
  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    HandleStep(world, byPlayer, principalSel, clickedCell, secondsUsed)
    || (
      !IsBuilt(world, principalSel.Position)
      && base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel)
    );

  /// <inheritdoc cref="OnFillerInteractStep"/>
  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    EndFeed(world, byPlayer, principalSel, "stop", secondsUsed);
    if (!IsBuilt(world, principalSel.Position))
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  private static bool IsBuilt(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityFastenerBench { IsConstructed: true };

  /// <summary>The help of the control under the aim: the feed, die and bin lines of its state, or the wrench's
  /// free line while a piece is in work; an unbuilt machine hands it to the construction.</summary>
  public WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not BlockEntityFastenerBench bench
    )
      return [];
    if (!IsBuilt(world, principalSel.Position))
      return base.GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

    return ControlHelp(bench, principalSel, clickedCell);
  }

  /// <summary>The control's help ahead of the wrench's rotate line, for the principal's own boxes.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp = base.GetPlacedBlockInteractionHelp(
      world,
      selection,
      forPlayer
    );
    return
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is BlockEntityFastenerBench { IsConstructed: true } bench
      ? [.. ControlHelp(bench, selection, selection.Position), .. baseHelp]
      : baseHelp;
  }

  private WorldInteraction[] ControlHelp(
    BlockEntityFastenerBench bench,
    BlockSelection sel,
    BlockPos clickedCell
  ) {
    IReadOnlyList<string> ids = ControlHit.Of(this, bench, sel).Ids;
    bool onBin = bench.HasBin && ids.Contains(BinControl);
    bool onDie = OnDie(bench, sel);
    bool onFeed = OnFeed(bench, sel, clickedCell);
    if (!onBin && !onDie && !onFeed && !ids.Contains(HandleControl))
      return [];

    List<WorldInteraction> help = [];
    if (onBin && bench.Bin != null)
      help.Add(
        new() {
          ActionLangCode = IiexLang.BenchHelpTakebin,
          MouseButton = EnumMouseButton.Right,
          Itemstacks = [],
        }
      );
    if (bench.IsStroking || bench.IsWaitingForPieces) {
      help.Add(
        new() {
          ActionLangCode =
            MachineKey == BoltCutter
              ? IiexLang.BenchHelpOpendies
              : IiexLang.BenchHelpFree,
          MouseButton = EnumMouseButton.Right,
          Itemstacks = ExItems.WrenchStacks(bench.Api.World),
        }
      );
      return [.. help];
    }

    if (onFeed && bench.HasDie) {
      if (!bench.BinIsFull)
        help.Add(
          new() {
            ActionLangCode = FeedHelp(bench.MachineKey),
            MouseButton = EnumMouseButton.Right,
            Itemstacks = bench.InputStacks(),
          }
        );
    } else if (onFeed || onDie)
      help.Add(
        new() {
          ActionLangCode = BenchLines.Fit(bench.MachineKey),
          MouseButton = EnumMouseButton.Right,
          Itemstacks = DieStacks(bench),
        }
      );
    if (bench.HoldsDie && !onBin)
      help.Add(
        new() {
          ActionLangCode = BenchLines.TakeBack(bench.MachineKey),
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
          Itemstacks = [],
        }
      );
    return [.. help];
  }

  private static string FeedHelp(string machine) =>
    machine == Riveter ? IiexLang.BenchHelpLoad : IiexLang.BenchHelpPress;

  // The items the bench's jobs name as their tool, in job order and by code within one job. Built once a machine:
  // resolving walks every item in the game.
  private static ItemStack[] DieStacks(BlockEntityFastenerBench bench) =>
    ObjectCacheUtil.GetOrCreate(
      bench.Api,
      "iiex:benchDieStacks:" + bench.MachineKey,
      () => ResolveDieStacks(bench)
    );

  private static ItemStack[] ResolveDieStacks(BlockEntityFastenerBench bench) {
    ItemStack[] tools =
    [
      .. bench
        .Api.World.Items.Where(item => item?.Code != null)
        .OrderBy(item => item.Code.ToString(), StringComparer.Ordinal)
        .Select(item => new ItemStack(item))
        .Where(bench.TakesDie),
    ];
    return
    [
      .. bench
        .Jobs.JobsOf(bench.JobMachineKey)
        .SelectMany(job =>
          tools.Where(tool => bench.Jobs.ToolOf(tool).Contains(job))
        )
        .Distinct(),
    ];
  }

  private static WorldInteraction[] HandbookHelp(
    string machine,
    IWorldAccessor world
  ) =>
    [
      new()
      {
        ActionLangCode = FeedHelp(machine),
        MouseButton = EnumMouseButton.Right,
      },
      new()
      {
        ActionLangCode = BenchLines.TakeBack(machine),
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
      },
      new()
      {
        ActionLangCode = IiexLang.BenchHelpFree,
        MouseButton = EnumMouseButton.Right,
        Itemstacks = ExItems.WrenchStacks(world),
      },
    ];

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    MachineKey == BoltCutter
      ?
      [
        new(
          "iiex:handbook-control-boltcutter-operator",
          HandbookHelp(MachineKey, capi.World)
        ),
      ]
      :
      [
        new(
          "iiex:handbook-control-fastenerbench-workingface",
          HandbookHelp(MachineKey, capi.World)
        ),
      ];

  /// <summary>Tells the player which refusal they hit; <paramref name="holdsOther"/>, <paramref name="binName"/> and
  /// <paramref name="productName"/> read only for <see cref="BenchVerdict.BinFull"/>, <paramref name="midStroke"/>
  /// (<see cref="BlockEntityFastenerBench.StrokeRuns"/>) only for <see cref="BenchVerdict.Busy"/>.</summary>
  internal static void Report(
    IPlayer byPlayer,
    BenchVerdict verdict,
    string machine,
    bool holdsOther = false,
    string binName = "",
    string productName = "",
    bool midStroke = false
  ) =>
    (byPlayer as IServerPlayer)?.SendIngameError(
      verdict switch {
        BenchVerdict.NoDie => BenchLines.NoDie(machine),
        BenchVerdict.Busy => midStroke
          ? "iiex-bench-midstroke"
          : "iiex-bench-busy",
        BenchVerdict.BinFull => BenchLines.BinFull(holdsOther),
        _ => BenchLines.NoJob(machine),
      },
      null,
      binName,
      productName
    );

  #endregion
}

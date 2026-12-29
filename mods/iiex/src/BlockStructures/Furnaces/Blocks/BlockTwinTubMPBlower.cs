using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.StrokeCounter;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The twin-tub blower: the iron tier's air source, needing no steam. A gas-pipe node
/// and a mega-block reserving a 2x6x4 footprint of invisible fillers.</summary>
[BlockRegister]
public partial class BlockTwinTubMPBlower
  : BlockPipe,
    IExBlockDefProvider,
    IFillerHost,
    IMegablockPlacement,
    IClickPipelineHost,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) => [];

  /// <inheritdoc/>
  public IReadOnlyList<string> UndrawnAtRest =>
    ["Counter", "CounterAxleA", "CounterAxleB", "CounterWiper"];

  #region Code-first definition

  /// <summary>The id of the stroke counter's seat, which also takes the click that flips the lid.</summary>
  public const string CounterControl = "counter";

  /// <summary>The counter's elements drawn only while a counter is fitted: its seat, case, dials, lid, lever and
  /// bracket with its bolts, and the wipers on the axle.</summary>
  internal static readonly string[] CounterHidden =
  [
    "Drive/Axle/CounterAxleA",
    "Drive/Axle/CounterAxleB",
    "Drive/Axle/CounterWiper",
    .. new[]
    {
      "CounterWallW",
      "CounterWallE",
      "CounterWallN",
      "CounterWallS",
      "CounterBoss",
      "CounterLid",
      "CounterKnuckle0",
      "CounterLeaf0",
      "CounterKnuckle1",
      "CounterLeaf1",
      "CounterKnuckle2",
      "CounterLeaf2",
      "CounterKnuckle3",
      "CounterLeaf3",
      "CounterBezel",
      "CounterDial0",
      "CounterNeedle0",
      "CounterHub0",
      "CounterDial1",
      "CounterNeedle1",
      "CounterHub1",
      "CounterDial2",
      "CounterNeedle2",
      "CounterHub2",
      "CounterDial3",
      "CounterNeedle3",
      "CounterHub3",
      "CounterLever",
      "CounterFoot",
      "CounterBracket",
      "CounterBoltHead0",
      "CounterBoltHead1",
      "CounterBoltNut0",
      "CounterBoltNut1",
    }.Select(name => "Counter/" + name),
  ];

  /// <summary>The mechanical-power intake hosted by the axle cell, on its west face.</summary>
  private static readonly FillerBehaviorSpec MpPortWest =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("west");

  /// <summary>The blast connector hosted by the north cell of the first column, on its north face.</summary>
  private static readonly FillerBehaviorSpec BlastPort =
    FillerBehaviorSpec.Of<BEBehaviorNetworkMember>(
      "north",
      new { networkType = "pipe" }
    );

  /// <summary>The mechanical-power intake of the mirrored hand, on the axle cell's east face.</summary>
  private static readonly FillerBehaviorSpec MpPortEast =
    FillerBehaviorSpec.Of<BEBehaviorMPFillerPort>("east");

  /// <summary>The <c>type</c> state of the drawn hand, its drive on the west side of the north-facing frame.</summary>
  private const string DrawnType = "twintubblower";

  /// <summary>The <c>type</c> state of the mirrored hand, its drive on the east side.</summary>
  private const string MirrorType = DrawnType + "mirror";

  private const string RivetCode = "iiex:" + FastenerItemDefinitions.RivetCode;

  /// <summary>Rivet heads the air box draws.</summary>
  private const int AirBoxHeads = 52;

  /// <summary>Rivet heads the head box draws.</summary>
  private const int HeadBoxHeads = 80;

  /// <summary>Plates the blast run pays: two riveted straights' worth, at 3 plates for 4 straights.</summary>
  private const int RunPlates = 2;

  /// <summary>Rivets the blast run pays: two riveted straights' worth, at 2 piles for 4 straights.</summary>
  private const int RunRivets = 4;

  /// <summary>Bolt bundles the blast port flange pays, as every pipe flange does.</summary>
  private const int PortFlangeBundles = 2;

  // The drawn hand stays first.
  public static new IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Hand(domain, mirrored: false), Hand(domain, mirrored: true)];

  private static ExBlockDef Hand(string domain, bool mirrored) {
    string type = mirrored ? MirrorType : DrawnType;
    string shape = "iiex:furnace/" + type;
    // Dial 0 first; the list runs from the other end on the mirror, whose counter is read from the other side.
    string[] needles =
    [
      "CounterNeedle0",
      "CounterNeedle1",
      "CounterNeedle2",
      "CounterNeedle3",
    ];
    if (mirrored)
      System.Array.Reverse(needles);
    ExBlockDef def = ExBlockDef
      .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/" + type)
      .HiddenInHand()
      .Class<BlockTwinTubMPBlower>()
      .EntityClass<BlockEntityTwinTubMPBlower>()
      .HandbookPage("iiex-blastfurnace")
      .Behavior("MultiblockStructure")
      .Behavior("BlockEntityInteract")
      .Behavior("ExMegablock")
      .Behavior(
        "ExSideChoice",
        new {
          key = "type",
          drawn = DrawnType,
          mirror = MirrorType,
          face = "west",
        }
      )
      .Material(EnumBlockMaterial.Wood)
      .Attribute(MoltenSpill.FloorAttribute, "brick")
      .Attribute("placed", new { front = "east", worked = true })
      .Resistance(2.2f)
      .MaxStackSize(1)
      .VariantGroup("type", type)
      .VariantGroup("orientation", "n", "e", "s", "w")
      .NetworkOriented()
      .ShapeByType("*-n", shape, rotateY: 0)
      .ShapeByType("*-e", shape, rotateY: 270)
      .ShapeByType("*-s", shape, rotateY: 180)
      .ShapeByType("*-w", shape, rotateY: 90)
      .ShapeSelectiveElements("Sills/*")
      .Layout(shape)
      .FillerOffsets([
        new FillerCellSpec(0, 1, -2, AllowAttach: true, Behaviors: [BlastPort]),
        new FillerCellSpec(
          0,
          1,
          0,
          AllowAttach: true,
          Behaviors: [mirrored ? MpPortEast : MpPortWest]
        ),
      ])
      .EntityBehavior("Motion")
      .EntityBehavior<BEBehaviorStrokeCounter>(
        JObject.FromObject(
          new {
            hiddenElements = CounterHidden,
            needles,
            needleSign = -1,
            infoControl = CounterControl,
          }
        )
      )
      .Construction(c =>
        c.Stage("sills", _ => { })
          .Stage(
            "beam",
            s =>
              s.RequirePlanks("iiex", 1)
                .RequireIronRod("iiex", 1)
                .Tool(StageTools.Hammer)
          )
          // The axle names its parts one by one; the counter's fitted-only parts are hidden by the counter behaviour.
          .Stage(
            "drive",
            s =>
              s.RequireStoredPlanks("iiex", 2)
                .Require("game:woodenaxle-ud", 2, type: "block")
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "staging-low",
            s => s.RequireStoredPlanks("iiex", 5).Tool(StageTools.Hammer)
          )
          .Stage(
            "staging-high",
            s => s.RequireStoredPlanks("iiex", 4).Tool(StageTools.Hammer)
          )
          .Stage(
            "tubs-low",
            s =>
              s.RequireStoredPlanks("iiex", 1)
                .RequireGlue(1)
                .RequireIronRod("iiex", 1)
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "pistons",
            s =>
              s.RequireStoredPlanks("iiex", 2)
                .RequireGlue(2)
                .Require("game:leather-normal-plain", 2)
                .RequireIronRod("iiex", 4)
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "tubs-high",
            s =>
              s.RequireStoredPlanks("iiex", 2)
                .RequireGlue(2)
                .Require("game:leather-normal-plain", 1)
                .RequireIronRod("iiex", 1)
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "receiver-low",
            s =>
              s.RequireStoredPlanks("iiex", 1)
                .RequireGlue(1)
                .RequireIronRod("iiex", 1)
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "receiver-high",
            s =>
              s.RequireStoredPlanks("iiex", 2)
                .RequireGlue(2)
                .Require("game:leather-normal-plain", 1)
                .Require("game:ingot-brass", 1)
                .RequireIronRod("iiex", 3)
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "regulator",
            s =>
              s.RequireStoredPlanks("iiex", 1)
                .Require(
                  "game:stone-*",
                  2,
                  "iiex:rcc-ingredient-stone",
                  storeWildCard: "rock"
                )
                .Skipping(Recipes.RecipeIngredients.NotBuildingStone)
                .RequireIronRod("iiex", 1)
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "air-box",
            s =>
              s.RequireIronPlate("iiex", 1)
                .RequireRivets(
                  "iiex",
                  RivetCode,
                  BoltBundles.RivetPiles(AirBoxHeads)
                )
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "head-box",
            s =>
              s.RequireIronPlate("iiex", 2)
                .RequireRivets(
                  "iiex",
                  RivetCode,
                  BoltBundles.RivetPiles(HeadBoxHeads)
                )
                .Tool(StageTools.Hammer)
          )
          .Stage(
            "blast-run",
            s =>
              s.RequireIronPlate("iiex", RunPlates)
                .RequireRivets("iiex", RivetCode, RunRivets)
                .Require(
                  $"iiex:{FastenerItemDefinitions.BoltCode}",
                  PortFlangeBundles,
                  "iiex:rcc-ingredient-bolt"
                )
                .RequireIronRod("iiex", 1)
                .Tool(StageTools.Wrench)
          )
      )
      .LightAbsorption(0)
      .SolidNonOpaque();
    return mirrored ? def : def.CreativeCommon("*-n");
  }

  #endregion

  #region Footprint

  /// <summary>The cells, from the block's layout or its definition, read by the shared helper.</summary>
  public JsonObject? FillerOffsets => BlockLayouts.FillerOffsets(this);

  /// <summary>Rotation applied to the north-frame footprint to reach the placed orientation.</summary>
  public int StructureAngle =>
    Variant?["orientation"] switch {
      "e" => 270,
      "s" => 180,
      "w" => 90,
      _ => 0,
    };

  /// <summary>None: the orientation face meets the footprint's own filler, and the blast leaves through the
  /// <c>B</c> cell's member.</summary>
  public override bool HasConnectorAt(BlockFacing face) => false;

  /// <summary>Empty: the blower declares no connector, which is not the unoriented <c>null</c>.</summary>
  public override BlockFacing[]? GetConnectorFaces() => [];

  private readonly ClickPipeline _clicks;

  public BlockTwinTubMPBlower() =>
    _clicks = new ClickPipeline().Controls(
      new ControlRouter().Verb(CounterControl, UseCounter)
    );

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  private static ClickAnswer UseCounter(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityTwinTubMPBlower blower
    && blower.UseCounter(click.Player)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] help =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    BlockEntity? entity = world.BlockAccessor.GetBlockEntity(
      selection.Position
    );
    if (
      entity is not BlockEntityTwinTubMPBlower { IsConstructed: true }
      || ControlHit.Of(this, entity, selection).Id != CounterControl
    )
      return help;
    if (
      entity.GetBehavior<BEBehaviorStrokeCounter>() is { Fitted: true } fitted
    )
      return
      [
        .. help,
        new WorldInteraction
        {
          ActionLangCode = fitted.LidOpen
            ? IiexLang.BlowerHelpLidshut
            : IiexLang.BlowerHelpLidopen,
          MouseButton = EnumMouseButton.Right,
        },
        new WorldInteraction
        {
          ActionLangCode = IiexLang.BlowerHelpCounteroff,
          MouseButton = EnumMouseButton.Right,
          Itemstacks = ExItems.WrenchStacks(world),
        },
      ];
    return
    [
      .. help,
      new WorldInteraction
      {
        ActionLangCode = IiexLang.BlowerHelpCounter,
        MouseButton = EnumMouseButton.Right,
        Itemstacks = world.GetItem(
          new AssetLocation("iiex", StrokeCounterItemDefinitions.Code)
        )
          is { } counter
          ? [new ItemStack(counter)]
          : null,
      },
    ];
  }

  /// <summary>Paying a stage runs before the controls; a built machine's controls take the click by the id of the
  /// box aimed at, and a click on the body takes no verb.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => _clicks.Run(world, byPlayer, blockSel, null);

  #endregion
}

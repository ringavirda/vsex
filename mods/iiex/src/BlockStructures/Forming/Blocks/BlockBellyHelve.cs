using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Forming.Blocks;

/// <summary>
/// The belly helve: a 1x4x3 megablock built in seven stages across the main, which runs through the cam ring's cell.
/// The principal is the anvil stock sunk one cell into the floor under the anvil; the ring's cell hosts the machine's
/// node on the <c>"mpshaft"</c> run. The simulation lives in <see cref="BlockEntityBellyHelve"/>.
/// </summary>
[BlockRegister]
public partial class BlockBellyHelve
  : BlockFilledMegastructure,
    IClickPipelineHost,
    IExBlockDefProvider,
    IHandbookOperatingHelp,
    IMotionValues,
    IRestPose,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    HiddenLips(this, world);

  private static readonly string[] Orientations = ["n", "e", "s", "w"];

  /// <summary>The layout's value of the beam and the head: their angle (degrees), positive with the head
  /// down.</summary>
  public const string BeamValue = "beam";

  /// <summary>The layout's spin angle of the cam ring (degrees).</summary>
  public const string RingValue = "ring";

  /// <inheritdoc/>
  IReadOnlyCollection<string> IMotionValues.MotionValues =>
    [BeamValue, RingValue];

  /// <summary>The clip that stands the prop under the beam.</summary>
  public const string PropClip = "prop";

  /// <summary>The beam's angle on the prop (degrees), as <see cref="BeamValue"/>.</summary>
  public static readonly float RestBeamDeg = BlockEntityBellyHelve.HelveDeg(
    BlockEntityBellyHelve.PropLift,
    0f
  );

  /// <summary>The ring's angle on a run that has not turned (degrees), as <see cref="RingValue"/>.</summary>
  public const float RestRingDeg = 0f;

  /// <inheritdoc/>
  public IReadOnlyList<string> RestClips => [PropClip];

  /// <inheritdoc/>
  public float? RestValue(string name) =>
    name switch {
      BeamValue => RestBeamDeg,
      RingValue => RestRingDeg,
      _ => null,
    };

  /// <summary>The cam ring's cell, in the north frame relative to the principal.</summary>
  public static readonly Vec3i RingOffset = new(0, 1, -2);

  /// <summary>The control box of the prop's stand while the prop is out of the cams' way.</summary>
  public const string PropOutControl = "propout";

  /// <summary>The control box of the prop while it holds the helve up.</summary>
  public const string ProppedControl = "propped";

  /// <summary>The control box of the anvil's pad.</summary>
  public const string AnvilControl = "anvil";

  /// <summary>Bolts the standards stage draws: two holding-down bolts at each foot and two cap bolts on each boss.</summary>
  public const int StandardBolts = 8;

  /// <summary>Bolts the plummer stage draws: two cap bolts and two holding-down bolts on each of the two plummers.</summary>
  public const int PlummerBolts = 8;

  /// <summary>Bolts the prop stage draws: one at each corner of the stand.</summary>
  public const int PropBolts = 4;

  #region Code-first definition

  /// <summary>The ring cell's membership: the machine's node on the <c>"mpshaft"</c> graph, coupling the main on the
  /// faces at its two ends.</summary>
  private static readonly FillerBehaviorSpec Ring =
    FillerBehaviorSpec.Of<BEBehaviorBellyHelveRing>(
      "west",
      new { networkType = "mpshaft", passThrough = true }
    );

  /// <summary>The west port's bar, the parent of that port's lip halves and joint.</summary>
  internal const string WestBar =
    "CamRing/MainLaps/CouplingWStub/CouplingWStubBar";

  /// <summary>The east port's bar, the parent of that port's lip halves and joint.</summary>
  internal const string EastBar =
    "CamRing/MainLaps/CouplingEStub/CouplingEStubBar";

  /// <summary>Whether the shaft port on the drawing's <paramref name="local"/> face of <paramref name="block"/> shows
  /// its <c>LipN</c> half: the world face it turns to is the N face of a main shaft along that axis.</summary>
  /// <param name="block">A belly helve blocktype, read for its shape rotation.</param>
  /// <param name="local">The port's face in the drawing, <see cref="BlockFacing.EAST"/> or <see cref="BlockFacing.WEST"/>.</param>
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
      local == BlockFacing.EAST ? south.GetCCW() : south.GetCW();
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
  /// <param name="block">A belly helve blocktype.</param>
  /// <param name="world">The world the main shaft blocktypes are registered in.</param>
  /// <returns>Element names. A port whose axis has no main shaft blocktype hides none.</returns>
  internal static string[] HiddenLips(Block block, IWorldAccessor world) =>
    [
      .. ShaftEnds.HiddenHalf(
        "CouplingW",
        PortShowsLipN(block, BlockFacing.WEST, world)
      ),
      .. ShaftEnds.HiddenHalf(
        "CouplingE",
        PortShowsLipN(block, BlockFacing.EAST, world)
      ),
    ];

  /// <summary>The belly helve blocktype, four facings, built in seven stages from the stock to the faces.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "forming", "forming/bellyhelve")
        .HiddenInHand()
        .Class<BlockBellyHelve>()
        .EntityClass<BlockEntityBellyHelve>()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .NoDrops() // the RCC scatters the construction materials
        .HandbookPage("iiex-bellyhelve")
        .Handbook("forming-bellyhelve-*")
        .Behavior("BlockEntityInteract")
        .Construction(c =>
          c.Stage("stock", _ => { })
            .Stage(
              "standards",
              s =>
                s.Require(
                    $"{domain}:{HelveBenchItemDefinitions.StandardCode}",
                    2,
                    $"{domain}:rcc-ingredient-bellyhelvestandard"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(StandardBolts),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Require(
                    $"{domain}:{PlainBearingItemDefinitions.BushCode}-{PlainBearingItemDefinitions.Metal}",
                    2,
                    $"{domain}:rcc-ingredient-bellyhelvebush"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "ring",
              s =>
                s.Require(
                    $"{domain}:{HelveBenchItemDefinitions.CamringCode}",
                    1,
                    $"{domain}:rcc-ingredient-bellyhelvecamring"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(PlummerBolts),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Require(
                    $"{domain}:{PlainBearingItemDefinitions.BearingCode}-{PlainBearingItemDefinitions.Plain}",
                    2,
                    $"{domain}:rcc-ingredient-bellyhelvebearing"
                  )
                  .Tool(StageTools.Hammer)
                  .OpensPorts()
            )
            .Stage(
              "helve",
              s =>
                s.Require(
                    $"{domain}:{HelveBenchItemDefinitions.HelveCode}",
                    1,
                    $"{domain}:rcc-ingredient-bellyhelvehelve"
                  )
                  .Require(
                    $"{domain}:helvelifter",
                    1,
                    $"{domain}:rcc-ingredient-helvelifter"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "prop",
              s =>
                s.Require(
                    $"{domain}:{HelveBenchItemDefinitions.PropStandCode}",
                    1,
                    $"{domain}:rcc-ingredient-bellyhelvepropstand"
                  )
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(PropBolts),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Require(
                    $"{domain}:helveprop",
                    1,
                    $"{domain}:rcc-ingredient-helveprop"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "anvil",
              s =>
                s.Require(
                    $"{domain}:{HelveBenchItemDefinitions.AnvilCode}",
                    1,
                    $"{domain}:rcc-ingredient-bellyhelveanvil"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "faces",
              s =>
                s.Require(
                    $"{domain}:helveface",
                    1,
                    $"{domain}:rcc-ingredient-helveface"
                  )
                  .Require(
                    $"{domain}:helvepad",
                    1,
                    $"{domain}:rcc-ingredient-helvepad"
                  )
                  .Tool(StageTools.Hammer)
            )
        )
        .VariantGroup("type", "bellyhelve")
        .VariantGroup("orientation", Orientations)
        .Attribute("placed", new { front = "south", worked = true })
        .NetworkOriented()
        .ShapeByType("*-n", "iiex:forming/bellyhelve", rotateY: 0)
        .ShapeByType("*-e", "iiex:forming/bellyhelve", rotateY: 270)
        .ShapeByType("*-s", "iiex:forming/bellyhelve", rotateY: 180)
        .ShapeByType("*-w", "iiex:forming/bellyhelve", rotateY: 90)
        .ShapeSelectiveElements("Stock/*")
        .Layout("iiex:forming/bellyhelve")
        .CreativeCommon("*-n")
        .FillerOffsets([
          new FillerCellSpec(0, 1, -2, AllowAttach: true, Behaviors: [Ring]),
        ])
        .LightAbsorption(0)
        // The helve and the cam ring overhang their cells; the placed cell must not cull neighbour faces.
        .SolidNonOpaque(),
    ];

  #endregion

  #region Interaction

  private readonly ClickPipeline _clicks;

  /// <summary>The belly helve block, routing a click on a finished helve to the prop or the pad.</summary>
  public BlockBellyHelve() {
    PlacedPriorityInteract = true;
    _clicks = new ClickPipeline().Controls(
      new ControlRouter()
        .Verb(PropOutControl, TogglePropped)
        .Verb(ProppedControl, TogglePropped)
        .Verb(AnvilControl, UsePad)
    );
  }

  /// <summary>The prop and the pad of a finished helve; until then every click is a construction click.</summary>
  public ClickPipeline Clicks => _clicks;

  private static BlockEntityBellyHelve? Helve(
    IWorldAccessor world,
    BlockPos pos
  ) => world.BlockAccessor.GetBlockEntity(pos) as BlockEntityBellyHelve;

  private static ClickAnswer TogglePropped(StructureClick click) {
    BlockPos pos = click.PrincipalSelection.Position;
    if (Helve(click.World, pos) is not { IsConstructed: true } helve)
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, pos);
    return click.World.Side != EnumAppSide.Server || helve.TogglePropped()
      ? ClickAnswer.Taken
      : ClickAnswer.Refused("iiex-bellyhelve-backward");
  }

  // The pad's refusals are the server's: the client takes every click on it.
  private static ClickAnswer UsePad(StructureClick click) {
    BlockPos pos = click.PrincipalSelection.Position;
    if (Helve(click.World, pos) is not { IsConstructed: true } helve)
      return ClickAnswer.Pass;
    if (click.Held is { Collectible: not ItemHammer })
      LastItem.Take(click.Player, pos);
    else if (click.Held == null)
      ControlPress.Take(click.Player, pos);
    return click.World.Side != EnumAppSide.Server
      ? ClickAnswer.Taken
      : helve.PadClick(click.Player);
  }

  #endregion

  /// <summary>The help shown against the prop's handle and the anvil's pad of a finished helve; a helve still being built
  /// shows the construction's.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    if (Helve(world, selection.Position) is not { IsConstructed: true } helve)
      return base.GetPlacedBlockInteractionHelp(world, selection, forPlayer);
    return ControlHit.Of(this, helve, selection).Id switch {
      PropOutControl => SetPropHelp,
      ProppedControl => KnockPropHelp,
      AnvilControl => PadHelp(world, helve.Pad),
      _ => [],
    };
  }

  private static readonly WorldInteraction[] SetPropHelp =
  [
    new()
    {
      ActionLangCode = "iiex:bellyhelve-help-setprop",
      MouseButton = EnumMouseButton.Right,
    },
  ];

  private static readonly WorldInteraction[] KnockPropHelp =
  [
    new()
    {
      ActionLangCode = "iiex:bellyhelve-help-knockprop",
      MouseButton = EnumMouseButton.Right,
    },
  ];

  private static WorldInteraction LayLine(IWorldAccessor world) =>
    new() {
      ActionLangCode = "iiex:bellyhelve-help-lay",
      MouseButton = EnumMouseButton.Right,
      Itemstacks = ObjectCacheUtil.GetOrCreate(
        world.Api,
        "iiex:bellyhelveLayStacks",
        () => LayStacks(world)
      ),
    };

  // Built once: resolving walks every collectible in the game.
  private static ItemStack[] LayStacks(IWorldAccessor world) =>
    [
      .. world
        .Collectibles.Where(collectible =>
          PadJob.Taking(JobRegistry.Shared, collectible) != null
        )
        .Select(collectible => new ItemStack(collectible)),
    ];

  private static readonly WorldInteraction TakeLine = new() {
    ActionLangCode = "iiex:bellyhelve-help-take",
    MouseButton = EnumMouseButton.Right,
    Itemstacks = [],
  };

  private static WorldInteraction[] AnvilHelp(IWorldAccessor world) =>
    [LayLine(world), TakeLine];

  private static WorldInteraction[] PadHelp(
    IWorldAccessor world,
    BellyHelvePad pad
  ) =>
    [
      .. pad.HasRoom ? new[] { LayLine(world) } : [],
      .. pad.Kind != PadWork.None ? new[] { TakeLine } : [],
    ];

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new(
        "iiex:handbook-control-bellyhelve-prophandle",
        [.. SetPropHelp, .. KnockPropHelp]
      ),
      new("iiex:handbook-control-bellyhelve-anvil", AnvilHelp(capi.World)),
    ];

  /// <summary>The ring's cell for a principal at <paramref name="pos"/>, in the placed orientation.</summary>
  public BlockPos RingCell(BlockPos pos) {
    Vec3i r = ExpandedLib.Helpers.ExOrientation.RotateOffset(
      RingOffset,
      StructureAngle
    );
    return pos.AddCopy(r.X, r.Y, r.Z);
  }

  /// <summary>The sign of the main's speed that turns the cam ring in its working sense, the ring's top toward the head:
  /// +1 facing n or e, -1 facing s or w. A main turns positive about world +X or +Z, and the ring works about its
  /// shape's +X, which the orientation carries to +X, +Z, -X or -Z.</summary>
  public int WorkingSense {
    get {
      (double x, double z) = ExpandedLib.Helpers.ExOrientation.RotateXZ(
        1,
        0,
        StructureAngle
      );
      return (int)(x + z);
    }
  }
}

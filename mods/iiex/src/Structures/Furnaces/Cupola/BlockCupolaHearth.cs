using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using EnumIgniteState = Vintagestory.GameContent.EnumIgniteState;
using IIgnitable = Vintagestory.GameContent.IIgnitable;

namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>The cupola's hearth part: a 3x3x3 megablock of cast-iron plates, brick courses, a metal tap, two
/// tuyeres and a sand bed, built in ten stages under the shaft. Its two courses round the bore are lined in refractory
/// brick once it is built, see <see cref="LiningAct"/>.</summary>
[BlockRegister]
public partial class BlockCupolaHearth
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IFillerLightSource,
    IExBlockDefProvider,
    ICourseRingOwner,
    IHandbookOperatingHelp,
    IFinishedLook,
    IIgnitable {
  /// <summary>The id of the metal tap's control.</summary>
  public const string IronTapControl = "irontap";

  private static readonly FillerBehaviorSpec NorthPort =
    FillerBehaviorSpec.Of<BEBehaviorNetworkMember>(
      "north",
      new { networkType = "pipe" }
    );

  private static readonly FillerBehaviorSpec SouthPort =
    FillerBehaviorSpec.Of<BEBehaviorNetworkMember>(
      "south",
      new { networkType = "pipe" }
    );

  /// <inheritdoc/>
  public string[] FinishedElements =>
    CupolaHearthLayout.DrawnElements(
      CupolaHearthLayout.StageElements.Length - 1,
      HearthPartStages.Riveted,
      HearthPartStages.Riveted,
      true,
      0,
      0
    );

  /// <summary>An open tap-hole's cell emits the glow of the pool's hottest layer; every other cell stays
  /// dark.</summary>
  public byte[] GetFillerLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos principalPos,
    BlockPos fillerPos,
    ItemStack? stack
  ) =>
    BlockEntityShaftFurnace.FillerGlow(blockAccessor, principalPos, fillerPos)
      is > 0
        and var glow
      ? [8, 7, glow]
      : base.GetLightHsv(blockAccessor, principalPos, stack);

  #region Code-first definition

  private static ConstructionStage Courses(
    ConstructionStage s,
    string domain,
    int stage
  ) {
    (int common, int mortar) = CupolaHearthLayout.Courses[stage];
    return s.RequireCommon(domain, common)
      .Require("game:mortar", mortar, $"{domain}:rcc-ingredient-mortar")
      .Tool(StageTools.Trowel);
  }

  private static ConstructionStage TapCourse(
    ConstructionStage s,
    string domain
  ) =>
    s.RequireCommon(domain, CupolaHearthLayout.TapBricks)
      .Require(
        "game:clay-fire",
        CupolaHearthLayout.TapClay,
        $"{domain}:rcc-ingredient-fireclay"
      )
      .Tool(StageTools.Trowel)
      .Require(
        $"{domain}:{FastenerItemDefinitions.BoltCode}",
        BoltBundles.Of(CupolaHearthLayout.TapBolts),
        $"{domain}:rcc-ingredient-bolt"
      );

  private static ConstructionStage PlateStage(
    ConstructionStage s,
    string domain
  ) =>
    HearthPartStages.TapPlate(
      s.Require("game:metalplate-iron", 1, $"{domain}:rcc-ingredient-tapplate")
    );

  /// <summary>The cupola hearth blocktype, <c>side</c> the four horizontal orientations.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/cupolahearth")
      .Class<BlockCupolaHearth>()
      .EntityClass<BlockEntityCupolaFurnace>()
      .Material(EnumBlockMaterial.Brick)
      .MaxStackSize(1)
      .HiddenInHand()
      .Behavior("MultiblockStructure")
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .NoDrops()
      .Construction(c =>
        c.PaidTexture("common", $"{PartBrick.Key}-{{{PartBrick.Key}}}")
          .Stage("plates", _ => { })
          .Stage("first-course", s => Courses(s, domain, 1))
          .Stage("second-course", s => Courses(s, domain, 2))
          .Stage("iron-tap", s => TapCourse(s, domain))
          .Stage("iron-tap-plate", s => PlateStage(s, domain))
          .Stage("third-course", s => Courses(s, domain, 5))
          .Stage(
            "tuyere-bricks",
            s =>
              s.RequireCommon(domain, CupolaHearthLayout.TuyereBricks)
                .Require(
                  "game:mortar",
                  CupolaHearthLayout.TuyereMortar,
                  $"{domain}:rcc-ingredient-mortar"
                )
                .Tool(StageTools.Trowel)
          )
          .Stage(
            "north-tuyere",
            s =>
              HearthPartStages.Tuyere(
                s,
                domain,
                HearthPartStages.TuyereNorthKey
              )
          )
          .Stage(
            "south-tuyere",
            s =>
              HearthPartStages.Tuyere(
                s,
                domain,
                HearthPartStages.TuyereSouthKey
              )
          )
          .Stage(
            "sand",
            s =>
              s.Require(
                "game:sand-*",
                1,
                $"{domain}:rcc-ingredient-sand",
                type: "block",
                storeWildCard: "rock"
              )
          )
          .Numbered(
            "plates",
            "first-course",
            "second-course",
            "iron-tap",
            "iron-tap-plate",
            "third-course",
            "tuyere-bricks",
            "north-tuyere",
            "south-tuyere",
            "sand",
            "hoops"
          )
          .Gone(
            "hoops",
            "sand",
            g => g.Mark("hoops", (1 << CupolaHearthLayout.IronCourses) - 1)
          )
      )
      // `type` names the family member; every furnace part shares the code `iiex:furnace`.
      .VariantGroup("type", "cupolahearth")
      .SideVariant()
      .Attribute("placed", new { front = "west", worked = true })
      .ShapeByTypePerOrientation("iiex:furnace/cupolahearth", 270)
      // Tuyere nozzles are drawn by the block entity from what was paid.
      .ShapeSelectiveElements(CupolaHearthLayout.StageElements[0])
      .CreativeCommon("*-n")
      .HandbookPage("iiex-cupola")
      .Layout("iiex:furnace/cupolahearth")
      .FillerOffsets(Footprint)
      .MultiblockLayout(CupolaFurnaceLayout.Draw)
      .Attribute(
        "multiblockOutlineVariant",
        new { key = "common", bare = "red" }
      )
      .Replaceable(400)
      .Resistance(20f)
      .LightAbsorption(0)
      .Sound("walk", "game:walk/stone")
      .SoundByType("place", "*", "game:block/anvil")
      .SoundByTool(
        EnumTool.Pickaxe,
        "game:block/rock-hit-pickaxe",
        "game:block/rock-break-pickaxe"
      )
      .SolidNonOpaque();
    return [PartBrick.Textures(def)];
  }

  #endregion

  /// <summary>Three layers of the 3x3 footprint, y up from the plates: the plates and the principal, the tap
  /// ring with the metal tap west, and the tuyere ring with the pipe ports north and
  /// south; 24 fillers and the principal.</summary>
  internal static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Host('Y', NorthPort)
        .Host('T', SouthPort)
        .Origin(-1, -1)
        .Layer(
          0,
          """
          # # #
          # 0 #
          # # #
          """
        )
        .Layer(
          1,
          """
          # # #
          # . #
          # # #
          """
        )
        .Layer(
          2,
          """
          # Y #
          # . #
          # T #
          """
        )
    );

  #region Course rings

  // The laid courses, in cells over the principal; the hearth and the top part answer for their own.
  private const int FirstLaid = 3;
  private const int LastLaid = 4;

  private static IEnumerable<BlockPos> LaidCells(BlockPos principal) =>
    Enumerable
      .Range(principal.Y + FirstLaid, LastLaid - FirstLaid + 1)
      .SelectMany(
        new CourseRing(
          principal,
          principal.Y + FirstLaid,
          principal.Y + LastLaid,
          false
        ).Cells
      );

  /// <summary>Sets the hearth; ironed courses it makes one keep one iron and drop the others, see
  /// <see cref="PaidIron"/>.</summary>
  public override bool DoPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ItemStack byItemStack
  ) =>
    PaidIron.Place(
      world,
      blockSel.Position,
      byPlayer,
      () => base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack),
      LaidCells(blockSel.Position)
    );

  /// <summary>Breaks the hearth; a course over it that falls apart keeps one iron, see <see cref="PaidIron"/>.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    PaidIron.Break(
      world,
      pos,
      byPlayer,
      () => base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier),
      LaidCells(pos)
    );

  /// <summary>As <see cref="OnBlockBroken"/>, in a blast.</summary>
  public override void OnBlockExploded(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    EnumBlastType blastType,
    string ignitedByPlayerUid
  ) {
    PaidIron.Explode(world, pos, LaidCells(pos));
    base.OnBlockExploded(
      world,
      pos,
      explosionCenter,
      blastType,
      ignitedByPlayerUid
    );
  }

  /// <inheritdoc/>
  public CourseRing? RingAt(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell
  ) {
    int dx = Math.Abs(cell.X - principal.X);
    int dz = Math.Abs(cell.Z - principal.Z);
    return
      cell.Y - principal.Y is >= FirstLaid and <= LastLaid
      && Math.Max(dx, dz) == 1
      ? new CourseRing(
        new BlockPos(principal.X, cell.Y, principal.Z, cell.dimension),
        principal.Y + FirstLaid,
        principal.Y + LastLaid,
        false
      )
      : null;
  }

  /// <inheritdoc/>
  public string? Refusal(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell,
    CourseIron iron
  ) =>
    RingAt(blocks, principal, cell) is { } ring
      ? CupolaCourse.LaidRefusal(blocks, principal, ring.Bore, iron)
      : null;

  #endregion

  #region Ignition

  /// <inheritdoc cref="FurnaceTapVerbs.TryIgnite"/>
  public EnumIgniteState OnTryIgniteBlock(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting
  ) => FurnaceTapVerbs.TryIgnite(byEntity, pos, secondsIgniting);

  /// <inheritdoc cref="FurnaceTapVerbs.IgniteOver"/>
  public void OnTryIgniteBlockOver(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting,
    ref EnumHandling handling
  ) => FurnaceTapVerbs.IgniteOver(byEntity, pos, secondsIgniting, ref handling);

  /// <summary>A hearth lights no torch.</summary>
  public EnumIgniteState OnTryIgniteStack(
    EntityAgent byEntity,
    BlockPos pos,
    ItemSlot slot,
    float secondsIgniting
  ) => EnumIgniteState.NotIgnitable;

  #endregion

  #region Interaction

  private readonly ClickPipeline _clicks;

  /// <summary>The cupola hearth block, answering its clicks through one pipeline.</summary>
  public BlockCupolaHearth() =>
    _clicks = new ClickPipeline()
      .Before("unbuilt", Unbuilt)
      .Before("band", HeldPress.Once(PartIronClick.Iron))
      .Before("unhoop", PartIronClick.Unhoop)
      .Rule("tap", TapHole)
      .Rule("held block", HeldBlock);

  /// <summary>The taps of a built hearth; until it is built, the construction.</summary>
  public ClickPipeline Clicks => _clicks;

  private static BlockEntityCupolaFurnace? Furnace(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
    as BlockEntityCupolaFurnace;

  private static ClickAnswer Unbuilt(StructureClick click) =>
    Furnace(click) is { IsConstructed: false } furnace
    && furnace.IsChargeItem(click.Held)
    && !furnace.TakesHeld(click.Held)
    && !click.PaysStage
      ? ClickAnswer.Refused("iiex-hearth-unbuilt")
      : ClickAnswer.Pass;

  // A tap's cell is the tap's; every other cell of a built hearth swallows an empty hand but for the build-outline
  // gesture.
  private static ClickAnswer TapHole(StructureClick click) {
    if (Furnace(click) is not { IsConstructed: true } furnace)
      return ClickAnswer.Pass;
    if (furnace.HoleAt(click.ClickedCell) is { } hole)
      return FurnaceTapVerbs.Answer(
        click.World,
        click.Player,
        new BlockSelection {
          Position = click.ClickedCell,
          Face = click.PrincipalSelection.Face,
        },
        hole
      );
    return click is { Held: null } and not { Shift: true, Ctrl: true }
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;
  }

  private static ClickAnswer HeldBlock(StructureClick click) =>
    Furnace(click) != null
    && click.ClickedCell.Equals(click.PrincipalSelection.Position)
    && HearthPartStages.HoldsBlockToPlace(click.Player)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private static bool Building(
    IWorldAccessor world,
    BlockSelection principalSel
  ) =>
    world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is BlockEntityCupolaFurnace { IsConstructed: false };

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    CrowbarHold.IsHeldBy(byPlayer)
      ? BrickUnhoop.Step(
        secondsUsed,
        world,
        byPlayer,
        PartIronClick.CellSel(principalSel, clickedCell)
      )
      : Building(world, principalSel)
        && base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    CrowbarHold.IsHeldBy(byPlayer)
      ? BrickUnhoop.Step(secondsUsed, world, byPlayer, blockSel)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (CrowbarHold.IsHeldBy(byPlayer))
      BrickUnhoop.Stop(secondsUsed, world, byPlayer, blockSel);
    else
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (CrowbarHold.IsHeldBy(byPlayer))
      BrickUnhoop.Stop(
        secondsUsed,
        world,
        byPlayer,
        PartIronClick.CellSel(principalSel, clickedCell)
      );
    else if (Building(world, principalSel))
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  bool IFillerInteractionTarget.TakesHeldBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos clickedCell
  ) {
    if (
      BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityCupolaFurnace>(
        world,
        clickedCell
      )
      is not { } furnace
    )
      return false;
    ItemStack? held = byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    return furnace.IsConstructed
      ? held?.Block is BlockShankLadle && furnace.HoleAt(clickedCell) != null
      : furnace.TakesHeld(held);
  }

  (
    Block Placed,
    BlockPos Cell,
    string? Refusal
  )? IFillerInteractionTarget.ParkedPose(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection aimed
  ) =>
    BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityCupolaFurnace>(
      world,
      aimed.Position
    )
      is { } furnace
      ? FurnaceTapVerbs.ParkedLadle(
        world,
        byPlayer,
        furnace.HoleAt(aimed.Position)
      )
      : null;

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) =>
    [
      .. Help(world, principalSel.Position, clickedCell),
      .. HearthPartStages.ProjectionHelp(this, world, principalSel.Position),
    ];

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. Help(world, selection.Position, selection.Position),
      .. HearthPartStages.ProjectionHelp(this, world, selection.Position),
    ];

  /// <summary>The next stage's materials while the hearth is unfinished. Once built, the tap's verbs at a tap's
  /// cell, and the crowbar's on an ironed course.</summary>
  private WorldInteraction[] Help(
    IWorldAccessor world,
    BlockPos principal,
    BlockPos clicked
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principal)
      is not BlockEntityCupolaFurnace furnace
    )
      return [];
    if (furnace.IsConstructed)
      return
      [
        .. furnace.HoleAt(clicked) is { } hole
          ? FurnaceTapVerbs.TapHelp(world, Code.Domain, hole)
          : [],
        .. BrickUnhoop.Help(world, clicked),
      ];
    return furnace.ConstructionHelp ?? [];
  }

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new(
        "iiex:handbook-control-cupolahearth-taps",
        FurnaceTapVerbs.HandbookTapHelp(capi.World, Code.Domain)
      ),
    ];

  #endregion
}

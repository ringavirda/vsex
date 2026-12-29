using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Ladle.Blocks;

/// <summary>
/// The static ladle: a 3 x 3 x 3 megablock holding a bath of liquid metal over a bottom nozzle. The principal
/// is the middle of the second level; the lever stands on its east in the north frame.
/// </summary>
[BlockRegister]
public partial class BlockLadle
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    IFillerInteractionTarget,
    IFillerNeighbourTarget,
    ICrowbarVerb,
    IClickPipelineHost,
    ISurfaceSource {
  /// <summary>Error: the stopper is opened on a bath under its melting point, which passes nothing.</summary>
  public const string TooColdError = "iiex-ladle-toocold";

  #region Code-first definition

  /// <summary>The cells of the lever in the north frame, relative to the principal: the east column, the principal's
  /// level and the one above, and the south cell of the principal's level that holds the grip.</summary>
  public static readonly IReadOnlyList<Vec3i> LeverCells =
  [
    new(1, 0, 0),
    new(1, 1, 0),
    new(1, 0, 1),
  ];

  /// <summary>The ladle's footprint in the north frame: the two upper levels whole around the principal, and at
  /// the lowest the two standards north and south of the outlet cell, which stays free. Every cell off the lever's
  /// column takes an attached block, so a support held in the hand is placed by the click on the cell.</summary>
  private static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Origin(-1, -1)
        .Layer(
          -1,
          """
          . + .
          . . .
          . + .
          """
        )
        .Layer(
          0,
          """
          + + #
          + 0 #
          + + #
          """
        )
        .Layer(
          1,
          """
          + + #
          + + #
          + + #
          """
        )
    );

  /// <summary>The control id of the stopper's lever.</summary>
  public const string StopperControl = "stopper";

  /// <summary>The name of the stage that lays the lining's last course, from which the bath is drawn.</summary>
  public const string BathStage = LadleLayout.Stages.Lining2;

  private const string SlagRegion = "slag";

  private static readonly AssetLocation SurfaceShape = new("iiex:molten/ladle");

  /// <summary>The bath's metal surface as the shape's surface file gives it.</summary>
  internal static SurfaceRegion MetalSurface =>
    MoltenSurfaces.Of(SurfaceShape, MoltenSurfaces.Metal);

  /// <summary>The slag surface on the bath as the shape's surface file gives it.</summary>
  internal static SurfaceRegion SlagSurface =>
    MoltenSurfaces.Of(SurfaceShape, SlagRegion);

  /// <summary>The panels of the slag surface, which the shape draws in the slag texture at the bath's height.</summary>
  public static IReadOnlyList<string> SlagSurfaceElements =>
    SlagSurface.Elements;

  /// <summary>The panels of the metal's surface, which the shape draws at the bath's height.</summary>
  public static IReadOnlyList<string> MetalSurfaceElements =>
    MetalSurface.Elements;

  /// <inheritdoc/>
  public IEnumerable<SurfaceUse> SurfaceUses() {
    yield return MoltenSurfaces.Use(
      SurfaceShape,
      MoltenSurfaces.Metal,
      SlagRegion
    );
  }

  private static ConstructionStage Lining(
    ConstructionStage s,
    string domain,
    int bricks,
    int stage
  ) =>
    s.RequireRefractory(domain, bricks, $"brick{stage}")
      .Tool(StageTools.Trowel);

  /// <summary>The ladle's block definition for <paramref name="domain"/>.</summary>
  /// <param name="domain">The mod domain the block registers in.</param>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "molten-ladle", "molten/ladle")
        .HiddenInHand()
        .Class<BlockLadle>()
        .EntityClass<BlockEntityLadle>()
        .HandbookPage("iiex-moltencanals")
        .EntityBehavior("ClipActions")
        .ClipAction(
          new ClipAction("open")
          {
            Pose = ClipPose.Play,
            State = BlockEntityLadle.OpenKey,
            When = 1,
          }
        )
        .ClipAction(
          new ClipAction("shut")
          {
            Pose = ClipPose.Play,
            State = BlockEntityLadle.OpenKey,
            When = 0,
          }
        )
        .ClipAction(
          new ClipAction("fill")
          {
            Pose = ClipPose.Frame,
            State = BlockEntityLadle.LevelKey,
          }
        )
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .Behavior("ExOrientable")
        .NoDrops()
        .Behavior("BlockEntityInteract")
        .Construction(c =>
          c.Stage("stand", _ => { })
            .Stage(
              "bottom",
              s => s.RequireIronPlate(domain, 3).Tool(StageTools.Hammer)
            )
            .Stage(
              "shell1",
              s => s.RequireIronPlate(domain, 2).Tool(StageTools.Hammer)
            )
            .Stage(
              "shell2",
              s => s.RequireIronPlate(domain, 2).Tool(StageTools.Hammer)
            )
            .Stage(
              "shell3",
              s =>
                s.RequireIronPlate(domain, 1)
                  .RequireIronRod(domain, 4)
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(8),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Hammer)
            )
            .Stage("floor", s => Lining(s, domain, 4, 5))
            .Stage("lining1", s => Lining(s, domain, 3, 6))
            .Stage("lining2", s => Lining(s, domain, 3, 7))
            .Stage(
              "nozzle",
              s =>
                s.Require(
                    "game:clay-fire",
                    4,
                    $"{domain}:rcc-ingredient-fireclay"
                  )
                  .RequireIronRod(domain, 2)
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(4),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "lever",
              s =>
                s.RequireIronRod(domain, 1)
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                    1,
                    $"{domain}:rcc-ingredient-lever"
                  )
                  .RequireIronPlate(domain, 1)
                  .Require(
                    $"{domain}:{FastenerItemDefinitions.BoltCode}",
                    BoltBundles.Of(2),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
        )
        .SideVariant()
        .Attribute("placed", new { front = "east", worked = true })
        .ShapeSpunPerOrientation("iiex:molten/ladle")
        .ShapeSelectiveElements("Stand/*")
        .RootKey(
          "shapeInventory",
          new { @base = $"{domain}:molten/ladle-held" }
        )
        .Texture("front1", "game:block/clay/refractory/tier1/front1")
        .Texture("charcoal", "game:block/coal/charcoal")
        .Texture("coke", "game:block/coal/coke")
        .CreativeCommon("*-n")
        .Layout("iiex:molten/ladle")
        .FillerOffsets([.. Footprint.Where(c => c.AllowAttach)])
        .Resistance(4f)
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  #endregion

  /// <summary>Emits incandescent block light off the hot metal the bath holds.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) {
    if (pos != null && blockAccessor.GetBlockEntity(pos) is BlockEntityLadle be) {
      byte val = be.LitGlow;
      if (val > 0)
        return [8, 7, val];
    }
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  #region Placement

  /// <summary>1 so that the aimed cell is the middle of the bottom row, the outlet cell; 0 when the cell below the
  /// placing cell is a canal, which then stands in the outlet cell.</summary>
  public override int PlacingLift(IWorldAccessor world, BlockPos placing) =>
    world.BlockAccessor.GetBlock(placing.DownCopy()) is BlockMoltenCanal
      ? 0
      : 1;

  #endregion

  #region Interaction

  /// <summary>Whether the click at <paramref name="principalSel"/> is on the stopper's control.</summary>
  /// <param name="world">The world of the click.</param>
  /// <param name="principalSel">The selection at the principal's cell, with the box id the player aimed at.</param>
  private bool OnStopper(IWorldAccessor world, BlockSelection principalSel) =>
    ControlHit
      .Of(
        this,
        world.BlockAccessor.GetBlockEntity(principalSel.Position),
        principalSel
      )
      .Id == StopperControl;

  /// <summary>Whether a click with a held ladle support on <paramref name="clickedCell"/> is the ladle's: any cell of
  /// it, without sneak. The click places the support through <see cref="BlockLadleSupport.TryPlaceBlock"/>.</summary>
  public bool TakesHeldBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos clickedCell
  ) =>
    byPlayer.Entity?.Controls is not { ShiftKey: true }
    && byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block
      is BlockLadleSupport;

  /// <summary>The held support stands where its click puts it, looking at the ladle, refused for the reason
  /// <see cref="BlockEntityLadle.SupportPose"/> gives.</summary>
  public (Block Placed, BlockPos Cell, string? Refusal)? ParkedPose(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection aimed
  ) =>
    byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block
      is BlockLadleSupport held
    && BlockEntityLadle.At(world.BlockAccessor, aimed.Position) is { } ladle
      ? ladle.SupportPose(byPlayer, held, aimed)
      : null;

  private readonly ClickPipeline _clicks;

  public BlockLadle() =>
    _clicks = new ClickPipeline()
      .LeavesToPlacement(c =>
        !c.ClickedCell.Equals(c.PrincipalSelection.Position)
        && TakesHeldBlock(c.World, c.Player, c.ClickedCell)
      )
      .Before("crowbar", Crowbar)
      .Rule("stopper", WorkStopper)
      .Rule("chisel", ChipOut)
      .Rule("cover", Cover);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    !OnStopper(world, principalSel) && MoltenBar.IsHeldBy(byPlayer)
      ? MoltenBar.Step(secondsUsed, world, byPlayer, principalSel)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (!OnStopper(world, principalSel) && MoltenBar.IsHeldBy(byPlayer))
      MoltenBar.Stop(secondsUsed, world, byPlayer, principalSel);
    else
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  // Off the stopper only, which moves whatever the hand holds.
  private ClickAnswer Crowbar(StructureClick click) {
    BlockSelection selection = click.PrincipalSelection;
    if (
      OnStopper(click.World, selection)
      || click.World.BlockAccessor.GetBlockEntity(selection.Position)
        is not BlockEntityLadle be
    )
      return ClickAnswer.Pass;
    if (MoltenBar.Start(click.World, click.Player, selection))
      return ClickAnswer.Taken;
    if (
      !be.IsLiquid || !CrowbarHold.Claim(click.World, click.Player, selection)
    )
      return ClickAnswer.Pass;
    if (click.World.Side == EnumAppSide.Server)
      (click.Player as IServerPlayer)?.SendIngameError(MoltenBar.LiquidError);
    return ClickAnswer.Taken;
  }

  private ClickAnswer WorkStopper(StructureClick click) {
    BlockPos principal = click.PrincipalSelection.Position;
    if (!OnStopper(click.World, click.PrincipalSelection))
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, principal);
    if (
      click.World.Side == EnumAppSide.Server
      && click.World.BlockAccessor.GetBlockEntity(principal)
        is BlockEntityLadle be
    ) {
      be.SetStopper(!be.StopperOpen);
      if (be.StopperOpen && be.TooColdToPour)
        (click.Player as IServerPlayer)?.SendIngameError(TooColdError);
    }
    return ClickAnswer.Taken;
  }

  private static ClickAnswer ChipOut(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityLadle be
    && MoltenChisel.TryChisel(
      click.World,
      click.Player,
      click.PrincipalSelection.Position,
      be,
      ExSounds.AnvilHit,
      yOffset: 0.5
    ) != ChiselOutcome.NotChiseling
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private static ClickAnswer Cover(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityLadle be
    && be.TryCover(click.Player)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  /// <summary>Continues the crowbar hold; any other use is the base's.</summary>
  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    MoltenBar.IsHeldBy(byPlayer)
      ? MoltenBar.Step(secondsUsed, world, byPlayer, blockSel)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  /// <summary>Ends the crowbar hold, breaking the set bath out; any other use is the base's.</summary>
  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (MoltenBar.IsHeldBy(byPlayer))
      MoltenBar.Stop(secondsUsed, world, byPlayer, blockSel);
    else
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  /// <summary>Whether a crowbar would break the set bath out, see <see cref="MoltenBar.Acts"/>.</summary>
  public bool CrowbarActs(IBlockAccessor blocks, BlockPos pos) =>
    MoltenBar.Acts(blocks, pos);

  private static WorldInteraction[] ToolHelp(
    IWorldAccessor world,
    BlockPos principal
  ) =>
    [
      .. MoltenBar.Help(world, principal),
      .. world.BlockAccessor.GetBlockEntity(principal) is BlockEntityLadle be
      && ((IChiselableMolten)be).CanChiselOut
        ? [MoltenChisel.ChiselHelp(world, IiexLang.BlockhelpLadleChisel)]
        : Array.Empty<WorldInteraction>(),
    ];

  private static WorldInteraction[] CoverHelp(
    IWorldAccessor world,
    BlockPos principal
  ) =>
    world.BlockAccessor.GetBlockEntity(principal)
      is BlockEntityLadle { IsConstructed: true, Held: > 0, Cover: null }
      ?
      [
        new WorldInteraction
        {
          ActionLangCode = IiexLang.BlockhelpLadleCover,
          MouseButton = EnumMouseButton.Right,
          Itemstacks = LadleCover.Stacks(world),
        },
      ]
      : [];

  /// <summary>The help of the principal cell: the crowbar and chisel verbs on a set bath, and the cover on a bare
  /// one.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      .. ToolHelp(world, selection.Position),
      .. CoverHelp(world, selection.Position),
    ];

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not BlockEntityLadle be
    )
      return [];
    if (!be.IsConstructed)
      return be.ConstructionHelp ?? [];
    if (!OnStopper(world, principalSel))
      return
      [
        .. ToolHelp(world, principalSel.Position),
        .. CoverHelp(world, principalSel.Position),
      ];
    return
    [
      new WorldInteraction
      {
        ActionLangCode = be.StopperOpen
          ? IiexLang.BlockhelpLadleShut
          : IiexLang.BlockhelpLadleOpen,
        MouseButton = EnumMouseButton.Right,
      },
    ];
  }

  /// <summary>Re-checks the supports when a block beside the ladle's principal changes.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    (
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityLadle
    )?.CheckSupports();
  }

  void IFillerNeighbourTarget.OnFillerNeighbourChanged(
    IWorldAccessor world,
    BlockPos principalPos,
    BlockPos fillerPos,
    BlockPos neighbourPos
  ) =>
    (
      world.BlockAccessor.GetBlockEntity(principalPos) as BlockEntityLadle
    )?.CheckSupports();

  /// <summary>Breaks each attached support with its drops, then the ladle goes as any megablock does.</summary>
  public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos) {
    if (
      world.Side == EnumAppSide.Server
      && world.BlockAccessor.GetBlockEntity(pos) is BlockEntityLadle be
    )
      be.BreakSupports();
    base.OnBlockRemoved(world, pos);
  }

  /// <summary>Refuses the break while the bath is liquid, Creative players aside: the principal stays, so every
  /// filler stays with it. A bath that has set drops as metal bits.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityLadle be) {
      if (
        be.IsLiquid
        && byPlayer?.WorldData.CurrentGameMode != EnumGameMode.Creative
      ) {
        (byPlayer as IServerPlayer)?.SendIngameError("iiex-ladleliquid");
        world.BlockAccessor.MarkBlockModified(pos);
        world.BlockAccessor.MarkBlockEntityDirty(pos);
        return;
      }
      if (
        world.Side == EnumAppSide.Server
        && byPlayer?.WorldData.CurrentGameMode == EnumGameMode.Creative
      )
        be.BreakSupports(byPlayer);
      if (world.Side == EnumAppSide.Server && !be.IsLiquid)
        foreach (ItemStack bits in be.BreakRecovery())
          world.SpawnItemEntity(bits, pos.ToVec3d().Add(0.5, 0.5, 0.5));
    }
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
  }

  #endregion
}

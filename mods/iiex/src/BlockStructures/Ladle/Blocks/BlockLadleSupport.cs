using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten.Blocks;
using IronIndustryExpanded.BlockStructures;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Ladle.Blocks;

/// <summary>
/// An input support of the static ladle: a 1 x 3 x 1 megablock whose principal, at the top, is the launder (a molten
/// cell) and whose two fillers below it are the trestle. It stands only against a ladle, which places it; its
/// <c>side</c> is the direction it looks, toward the ladle.
/// </summary>
[BlockRegister]
public partial class BlockLadleSupport
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    ICrowbarVerb,
    IClickPipelineHost,
    IFinishedLook {
  /// <summary>The clay stop on the launder's end, drawn while no canal joins it.</summary>
  internal const string StopElement = "End/*";

  /// <inheritdoc/>
  public string[] FinishedElements =>
    [.. ExRightClickConstructable.Staged(this) ?? [], StopElement];

  /// <summary>The refusal for a placement made through no ladle cell of an input side.</summary>
  public const string NeedLadle = "iiex-ladlesupport-needladle";

  /// <summary>The refusal for the side the lever stands on.</summary>
  public const string LeverSide = "iiex-ladlesupport-leverside";

  /// <summary>The refusal for a side that already carries a support.</summary>
  public const string SideTaken = "iiex-ladlesupport-sidetaken";

  /// <summary>The refusal for the side the outlet canal leaves by.</summary>
  public const string OutletSide = "iiex-ladlesupport-outletside";

  /// <summary>The refusal for a column that holds a block.</summary>
  public const string ColumnTaken = "iiex-ladlesupport-columntaken";

  /// <summary>Vanilla's refusal for a column cell an entity stands in.</summary>
  public const string EntityIntersecting = "entityintersecting";

  /// <summary>Vanilla's refusal for a column cell another player has claimed.</summary>
  public const string Claimed = "claimed";

  /// <summary>The refusal for a column with nothing solid under it.</summary>
  public const string NoGround = "iiex-ladlesupport-noground";

  /// <summary>The name of the construction stage that builds the launder.</summary>
  public const string LaunderStage = LadlesupportLayout.Stages.Launder;

  private static readonly string[] InfoLineKeys =
  [
    "iiex:ladle-launder-set",
    "iiex:ladle-waits-canal-launder",
    "iiex:ladle-waits-launder-metal",
    "iiex:ladle-waits-launder-set",
    "iiex:ladle-waits-launder-full",
  ];

  /// <summary>The support's block definition for <paramref name="domain"/>.</summary>
  /// <param name="domain">The mod domain the block registers in.</param>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "molten-ladlesupport", "molten/ladlesupport")
        .HiddenInHand()
        .Class<BlockLadleSupport>()
        .EntityClass<BlockEntityLadleSupport>()
        .HandbookPage("iiex-moltencanals")
        .Attribute("infoLines", InfoLineKeys)
        .EntityBehavior<BEBehaviorMoltenCell>()
        .NoDrops()
        .Material(EnumBlockMaterial.Metal)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .MaxStackSize(1)
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .Construction(c =>
          c.Stage("trestle", _ => { })
            .Stage(
              "launder",
              s =>
                s.Require(
                  $"{domain}:cast-ladlesupport-launder",
                  1,
                  $"{domain}:rcc-ingredient-ladlelaunder"
                )
            )
            .Stage(
              "lining",
              s =>
                s.Require(
                  "game:clay-fire",
                  2,
                  $"{domain}:rcc-ingredient-fireclay"
                )
            )
        )
        .SideVariant()
        .Attribute("placed", new { turned = false })
        .ShapeSpunPerOrientation("iiex:molten/ladlesupport", 90)
        .ShapeSelectiveElements("Trestle/*")
        .CreativeCommon("*-n")
        .Layout("iiex:molten/ladlesupport")
        .Resistance(4f)
        .LightAbsorption(0)
        .SolidNonOpaque(),
    ];

  /// <summary>Emits incandescent block light off the hot metal the launder holds.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) {
    if (
      pos != null
      && blockAccessor.GetBlockEntity(pos) is BlockEntityLadleSupport be
    ) {
      byte val = be.LitGlow;
      if (val > 0)
        return [8, 7, val];
    }
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  /// <summary>The face this support looks at, toward its ladle.</summary>
  public BlockFacing FacingLadle =>
    ExOrientation.FacingFromSide(Variant["side"]) ?? BlockFacing.NORTH;

  /// <summary>2, so that off a ladle the preview stands the trestle's feet on the aimed ground.</summary>
  public override int PlacingLift(IWorldAccessor world, BlockPos placing) => 2;

  /// <summary>Never: a support stands only through a ladle, so a placement made anywhere else previews refused.</summary>
  protected override bool HasRoom(IWorldAccessor world, BlockPos pos) => false;

  public override bool CanPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    failureCode = NeedLadle;
    return false;
  }

  /// <summary>Places the support through the ladle cell the player clicked, whatever cell the selection offers.
  /// A click on anything else refuses with <see cref="NeedLadle"/>.</summary>
  public override bool TryPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack itemstack,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    BlockPos clicked = blockSel.DidOffset
      ? blockSel.Position.AddCopy(blockSel.Face.Opposite)
      : blockSel.Position;
    if (BlockEntityLadle.At(world.BlockAccessor, clicked) is not { } ladle) {
      failureCode = NeedLadle;
      return false;
    }
    return ladle.TryAttachSupport(
      byPlayer,
      itemstack,
      clicked,
      blockSel,
      ref failureCode
    );
  }

  private readonly ClickPipeline _clicks;

  public BlockLadleSupport() =>
    _clicks = new ClickPipeline()
      .Before("crowbar", Crowbar)
      .Rule("chisel", ChipOut);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  private static ClickAnswer Crowbar(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityLadleSupport
    && MoltenBar.Start(click.World, click.Player, click.PrincipalSelection)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private static ClickAnswer ChipOut(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityLadleSupport be
    && MoltenChisel.TryChisel(
      click.World,
      click.Player,
      click.PrincipalSelection.Position,
      be,
      ExSounds.StoneCrush
    ) != ChiselOutcome.NotChiseling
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

  /// <summary>Ends the crowbar hold, breaking the set launder out; any other use is the base's.</summary>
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

  /// <summary>Whether a crowbar would break the set launder out, see <see cref="MoltenBar.Acts"/>.</summary>
  public bool CrowbarActs(IBlockAccessor blocks, BlockPos pos) =>
    MoltenBar.Acts(blocks, pos);

  /// <summary>The crowbar and chisel verbs on a set launder.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] help =
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      .. MoltenBar.Help(world, selection.Position),
    ];
    return
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is IChiselableMolten { CanChiselOut: true }
      ? [.. help, MoltenChisel.ChiselHelp(world, IiexLang.BlockhelpLadleChisel)]
      : help;
  }

  public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos) {
    BlockPos ladlePos = pos.AddCopy(FacingLadle, 2).Down();
    if (world.BlockAccessor.GetBlockEntity(ladlePos) is BlockEntityLadle ladle)
      ladle.ClearSupport(FacingLadle.Opposite);
    base.OnBlockRemoved(world, pos);
  }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var spills = MoltenSpill.LiquidAt(world, [pos]);
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    int lowest = pos.Y - 2;
    MoltenSpill.Land(
      world,
      spills.Select(s =>
        (new BlockPos(s.Pos.X, lowest, s.Pos.Z, s.Pos.dimension), s.Charge)
      )
    );
  }

  /// <summary>The placed kit, and the metal of a solidified launder beside it.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    ItemStack[] kit = base.GetDrops(
      world,
      pos,
      byPlayer,
      dropQuantityMultiplier
    );
    if (
      world.BlockAccessor.GetBlockEntity(pos)
        is BlockEntityLadleSupport { Launder: { Solidified: true } cell }
      && cell.GetRecoveryDrop(world) is { } metal
    )
      return [.. kit, metal];
    return kit;
  }
}

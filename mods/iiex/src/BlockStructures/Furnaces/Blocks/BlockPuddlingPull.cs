using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The puddling damper's pull: the catch plates, two pins and the ring on the front of the stack's foot, one
/// cell. Right-click on the ring lifts it to the other pin and throws the damper of the
/// <see cref="BlockPuddlingTop"/> the chain runs to; without a chain the click passes on. Chain in the hand with a
/// hammer in the off hand strings the top straight above to it; a held crowbar takes the chain off.</summary>
[BlockRegister]
public partial class BlockPuddlingPull
  : BlockFilledMegastructure,
    IExBlockDefProvider,
    IClickPipelineHost,
    ICrowbarVerb {
  /// <summary>The id of the ring's control box.</summary>
  public const string PullControl = "pull";

  private const string NoPullCode = "iiex-chain-nopull";
  private const string NoTopCode = "iiex-chain-notop";
  private const string TopUnbuiltCode = "iiex-chain-topunbuilt";
  private const string BlockedCode = "iiex-chain-blocked";
  private const string TooFewCode = "iiex-chain-toofew";
  private const string PartCode = "iiex-chain-part";
  private const string NoHammerCode = "exlib-handassembly-needstool";

  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(
          domain,
          BlockFurnaceCoreBase.FurnaceCode,
          "furnace/puddlingpull"
        )
        .Class<BlockPuddlingPull>()
        .EntityClass<BlockEntityPuddlingPull>()
        .EntityBehavior("Motion")
        .Material(EnumBlockMaterial.Metal)
        .MaxStackSize(1)
        .HiddenInHand()
        .Behavior("MultiblockStructure")
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .Construction(c =>
          c.Stage("base", _ => { })
            .Stage(
              "bolts",
              s =>
                s.Require(
                    $"{domain}:bolt",
                    BoltBundles.Of(8),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
        )
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "puddlingpull")
        .SideVariant()
        .Attribute("placed", new { front = "south", worked = true })
        .ShapeByTypePerOrientation("iiex:furnace/puddlingpull", 0)
        .RootKeyByType("attributesByType", "*-n", SlotTurn(-30))
        .RootKeyByType("attributesByType", "*-s", SlotTurn(-30))
        .RootKeyByType("attributesByType", "*-e", SlotTurn(-60))
        .RootKeyByType("attributesByType", "*-w", SlotTurn(-60))
        .ShapeSelectiveElements("Stage0/*")
        .CreativeCommon("*-n")
        .HandbookPage("iiex-puddlingfurnace")
        .Layout("iiex:furnace/puddlingpull")
        .Replaceable(400)
        .Resistance(6f)
        .LightAbsorption(0)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .SolidNonOpaque(),
    ];

  // The slot view's turn: a yaw in degrees that keeps the plate's face to the player on its side.
  private static object SlotTurn(double yaw) =>
    new { itemViews = new { guiRotation = new[] { -22.6, yaw, 0 } } };

  #endregion

  #region Interaction

  private readonly ClickPipeline _clicks;

  public BlockPuddlingPull() =>
    _clicks = new ClickPipeline()
      .Before("crowbar", Crowbar)
      .Before("chain", Hang)
      .Rule("pull", Pull);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  private static BlockEntityPuddlingPull? EntityAt(
    IBlockAccessor blocks,
    BlockPos pos
  ) => blocks.GetBlockEntity(pos) as BlockEntityPuddlingPull;

  private static ClickAnswer Crowbar(StructureClick click) =>
    CrowbarHold.Claim(click.World, click.Player, click.PrincipalSelection)
    && EntityAt(click.World.BlockAccessor, click.PrincipalSelection.Position)
      is { ChainedTop: not null }
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  /// <summary>What a click with chain in hand on a pull does.</summary>
  /// <param name="Answer">The answer of the click.</param>
  /// <param name="Top">The top the chain would hang from; null where none stands above.</param>
  /// <param name="Lengths">Lengths it takes; 0 where the click hangs none.</param>
  /// <param name="WantsHammer">Whether the click only says that the hammer is missing.</param>
  private readonly record struct ChainHang(
    ClickAnswer Answer,
    BlockEntityPuddlingTop? Top,
    int Lengths = 0,
    bool WantsHammer = false
  );

  private static ChainHang Hanging(
    IBlockAccessor blocks,
    BlockPos pos,
    IPlayer player,
    ItemStack? held
  ) {
    if (
      held?.Collectible.Code
        is not { Domain: "iiex", Path: ChainItemDefinitions.ChainCode }
      || EntityAt(blocks, pos) is not { } pull
    )
      return default;
    bool creative = player.WorldData.CurrentGameMode == EnumGameMode.Creative;
    BlockEntityPuddlingTop? top = pull.TopAbove;
    if (!OffHandHammer.Held(player.Entity, creative))
      return top is { Chain: > 0 }
        ? default
        : new(ClickAnswer.Taken, top, WantsHammer: true);
    if (!pull.IsConstructed)
      return new(ClickAnswer.Refused(NoPullCode), top);
    if (top == null)
      return new(ClickAnswer.Refused(NoTopCode), null);
    // A top chained already keeps its chain; on this pull the click is the ring's.
    if (top.Chain > 0)
      return default;
    if (!top.IsConstructed)
      return new(ClickAnswer.Refused(TopUnbuiltCode), top);
    if (pull.ChainBlocked(top))
      return new(ClickAnswer.Refused(BlockedCode), top);
    if (pull.PartInColumn(top))
      return new(ClickAnswer.Refused(PartCode), top);
    int lengths = BlockEntityPuddlingTop.LengthsFor(top.Pos.Y - pos.Y);
    if (!creative && held.StackSize < lengths)
      return new(ClickAnswer.Refused(TooFewCode, lengths, held.StackSize), top);
    return new(ClickAnswer.Taken, top, lengths);
  }

  private static ClickAnswer Hang(StructureClick click) {
    BlockPos pos = click.PrincipalSelection.Position;
    ChainHang hang = Hanging(
      click.World.BlockAccessor,
      pos,
      click.Player,
      click.Held
    );
    if (hang.WantsHammer)
      BlockCastIronShaft.TellNeedsTool(
        click.Player,
        click.World.BlockAccessor.GetBlock(pos)
      );
    if (hang is not { Lengths: > 0, Top: { } top })
      return hang.Answer;
    ControlPress.Take(click.Player, pos);
    if (click.World.Side == EnumAppSide.Server) {
      if (click.Player.WorldData.CurrentGameMode != EnumGameMode.Creative) {
        ItemSlot slot = click.Player.InventoryManager.ActiveHotbarSlot;
        slot.TakeOut(hang.Lengths);
        slot.MarkDirty();
      }
      top.Hang(hang.Lengths, top.Pos.Y - pos.Y);
    }
    return hang.Answer;
  }

  /// <summary>The chain a click with the held chain at <paramref name="selection"/> would hang, refused where the
  /// click hangs none. Client side only.</summary>
  /// <param name="player">The player aiming, the chain in the main hand.</param>
  /// <param name="selection">The block aimed at.</param>
  /// <returns>Null off a pull, with no top above it, and under a top that has a chain.</returns>
  internal static AimedPlacement? ChainGhost(
    IPlayer player,
    BlockSelection selection
  ) {
    IBlockAccessor blocks = player.Entity.World.BlockAccessor;
    BlockPos pos = selection.Position;
    ChainHang hang = Hanging(
      blocks,
      pos,
      player,
      player.InventoryManager.ActiveHotbarSlot?.Itemstack
    );
    if (hang.Top?.ChainGhost(pos) is not { } mesh)
      return null;
    return new AimedPlacement(
      blocks.GetBlock(pos),
      pos,
      hang.WantsHammer ? NoHammerCode : hang.Answer.Code,
      mesh
    );
  }

  /// <summary>Whether a crowbar held here would take a chain off.</summary>
  public bool CrowbarActs(IBlockAccessor blocks, BlockPos pos) =>
    EntityAt(blocks, pos)?.ChainedTop is not null;

  /// <summary>Continues the crowbar hold; any other use is the base's.</summary>
  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    CrowbarHold.IsHeldBy(byPlayer)
      ? CrowbarActs(world.BlockAccessor, blockSel.Position)
        && CrowbarHold.Holding(secondsUsed, byPlayer)
      : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  /// <summary>Ends the crowbar hold, giving the chain back; any other use is the base's.</summary>
  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (!CrowbarHold.IsHeldBy(byPlayer)) {
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
      return;
    }
    if (
      world.Side != EnumAppSide.Server
      || !CrowbarHold.Claim(world, byPlayer, blockSel)
      || !CrowbarHold.Released(secondsUsed, byPlayer)
      || EntityAt(world.BlockAccessor, blockSel.Position)
        ?.ChainedTop?.TakeChain()
        is not { } chain
    )
      return;
    world.GiveOrDrop(
      byPlayer,
      chain,
      blockSel.Position.ToVec3d().Add(0.5, 0.5, 0.5)
    );
  }

  private static ClickAnswer Pull(StructureClick click) {
    BlockPos principal = click.PrincipalSelection.Position;
    IBlockAccessor blocks = click.World.BlockAccessor;
    if (
      blocks.GetBlockEntity(principal) is not BlockEntityPuddlingPull pull
      || ControlHit
        .Of(blocks.GetBlock(principal), pull, click.PrincipalSelection)
        .Id != PullControl
      || pull.ChainedTop is not { } top
    )
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, principal);
    if (click.World.Side == EnumAppSide.Server)
      top.Toggle();
    return ClickAnswer.Taken;
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    BlockEntity? entity = world.BlockAccessor.GetBlockEntity(
      selection.Position
    );
    if (entity is not BlockEntityPuddlingPull pull)
      return [];
    if (!pull.IsConstructed)
      return pull.ConstructionHelp ?? [];
    if (pull.ChainedTop is null)
      return [];
    WorldInteraction off = CrowbarHold.Help(
      world,
      "iiex:blockhelp-puddling-chainoff"
    );
    return ControlHit.Of(this, entity, selection).Id == PullControl
      ?
      [
        new()
        {
          ActionLangCode = IiexLang.ChimneycapHelpToggle,
          MouseButton = EnumMouseButton.Right,
        },
        off,
      ]
      : [off];
  }

  #endregion
}

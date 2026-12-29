using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Furnaces;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using IIgnitable = Vintagestory.GameContent.IIgnitable;

namespace IronIndustryExpanded.Structures.Crafting.OfficeTable;

/// <summary>A counter built on site with candles fitted at any time after, its window opened by
/// <see cref="BlockEntityCandleCounter.OnInteract"/>. Sneak and an empty hand, off the candles' cell, take the
/// board or the book off. A flame held on the candles lights them at once. A break drops the office table's frame
/// and what was paid.</summary>
/// <remarks>The press that lights the candles does nothing more: a held button opens no window.</remarks>
public abstract class BlockCandleCounter
  : BlockFilledMegastructure,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IIgnitable {
  /// <summary>A candle counter, answering its clicks through one pipeline.</summary>
  protected BlockCandleCounter() =>
    _clicks = new ClickPipeline()
      .Rule("light", LightCandles)
      .Rule("fit candles", FitCandles)
      .Rule("candles", TendCandles)
      .Rule("change", Change)
      .Rule("window", Window);

  private readonly ClickPipeline _clicks;

  // World milliseconds at which a player's held item last met candles it was lighting. Sneaking, the press never
  // reaches LightCandles, and the client starts the item's use again every 250 ms while the button is down.
  private static readonly ConditionalWeakTable<
    EntityAgent,
    StrongBox<long>
  > HeldFlames = new();

  /// <summary>Until the counter is built, the construction; then candle fitting, the candles, the changes of
  /// table and the window.</summary>
  public ClickPipeline Clicks => _clicks;

  /// <summary>The item the candle fitting is paid in.</summary>
  public const string CandleCode = "game:candle";

  /// <summary>Candles the fitting takes.</summary>
  public const int CandleCount = 3;

  /// <summary>The error code shown when the held stack holds fewer than <see cref="CandleCount"/> candles.</summary>
  public const string CandlesShortCode = "iiex-designtable-candlesshort";

  /// <summary>The error code of a change refused because a slot holds something.</summary>
  public const string ClearCode = "iiex-officetable-clear";

  /// <summary>The error code of a change refused because a cell the new table needs is taken.</summary>
  public const string BlockedCode = "iiex-officetable-blocked";

  /// <summary>The error code of a change refused because the hotbar lacks a material.</summary>
  public const string ShortCode = "iiex-officetable-short";

  /// <summary>The error code of a written book refused as a ledger's payment.</summary>
  public const string WrittenBookCode = "iiex-officetable-writtenbook";

  private const string TakeOffHelp = "iiex:blockhelp-officetable-takeoff";

  /// <summary>Hue, saturation and brightness of the lit candles.</summary>
  public static readonly byte[] LitHsv = [5, 7, 12];

  /// <summary>The block every counter drops when broken.</summary>
  public const string DropCode = "crafting-officetable-n";

  /// <summary>The cell the candles stand in, relative to the principal at the drawn orientation.</summary>
  protected abstract Vec3i CandleOffset { get; }

  /// <summary>The full lang code of the interaction line that opens the window; null for a counter with no
  /// window, which leaves a click the candles do not take to the held item.</summary>
  protected abstract string? OpenHelpCode { get; }

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    [new ItemStack(world.GetBlock(new AssetLocation(Code.Domain, DropCode)))];

  private BlockPos CandleCell(BlockPos principal) {
    Vec3i off = ExOrientation.RotateOffset(CandleOffset, StructureAngle);
    return principal.AddCopy(off.X, off.Y, off.Z);
  }

  #region Light

  /// <summary>The candles' warm, dim glow while they are fitted and lit.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) =>
    pos != null
    && blockAccessor.GetBlockEntity(pos)
      is BlockEntityCandleCounter { CandlesBurn: true }
      ? LitHsv
      : base.GetLightHsv(blockAccessor, pos, stack);

  #endregion

  #region Interaction

  private static BlockEntityCandleCounter? Counter(
    IWorldAccessor world,
    BlockPos pos
  ) => world.BlockAccessor.GetBlockEntity(pos) as BlockEntityCandleCounter;

  /// <summary>Whether the clicked cell is the one the candles stand in.</summary>
  private bool IsCandleCell(BlockPos principal, BlockPos clicked) =>
    clicked.Equals(CandleCell(principal));

  private static bool HoldsCandles(IPlayer? byPlayer) =>
    byPlayer?.Entity?.RightHandItemSlot?.Itemstack?.Collectible?.Code
    == new AssetLocation(CandleCode);

  private static bool IsFlame(ItemStack? held) =>
    held?.Block?.HasBehavior<BlockBehaviorCanIgnite>() == true
    || held?.Item is ItemFirestarter;

  /// <summary>Lights the fitted candles on the server as soon as a flame is held to their cell.</summary>
  /// <param name="byEntity">The player holding the flame; its current selection names the clicked cell.</param>
  /// <param name="pos">The counter's principal cell.</param>
  /// <param name="secondsIgniting">Seconds the flame has been held; not read.</param>
  /// <returns><see cref="EnumIgniteState.NotIgnitablePreventDefault"/> on the cell of fitted candles, lit or not,
  /// so the flame does nothing more there; <see cref="EnumIgniteState.NotIgnitable"/> anywhere else.</returns>
  public EnumIgniteState OnTryIgniteBlock(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting
  ) {
    var player = (byEntity as EntityPlayer)?.Player;
    BlockPos? aimed = (
      player?.CurrentBlockSelection ?? byEntity.Controls?.HandUsingBlockSel
    )?.Position;
    if (
      aimed == null
      || !IsCandleCell(pos, aimed)
      || Counter(byEntity.World, pos)
        is not { IsConstructed: true, CandlesFitted: true } counter
    )
      return EnumIgniteState.NotIgnitable;
    if (!counter.Lit || StillHeld(byEntity))
      HeldFlames.GetOrCreateValue(byEntity).Value = byEntity
        .World
        .ElapsedMilliseconds;
    if (byEntity.World.Side == EnumAppSide.Server && !counter.Lit)
      counter.SetLit(true);
    return EnumIgniteState.NotIgnitablePreventDefault;
  }

  /// <summary>Nothing: the candles are lit before any hold ends.</summary>
  public void OnTryIgniteBlockOver(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting,
    ref EnumHandling handling
  ) { }

  /// <summary>The candles light no torch.</summary>
  public EnumIgniteState OnTryIgniteStack(
    EntityAgent byEntity,
    BlockPos pos,
    ItemSlot slot,
    float secondsIgniting
  ) => EnumIgniteState.NotIgnitable;

  // An empty hand on burning candles puts them out.
  private static bool TrySnuffCandles(
    BlockEntityCandleCounter counter,
    IPlayer byPlayer
  ) {
    if (
      !counter.CandlesFitted
      || !counter.Lit
      || byPlayer.InventoryManager.ActiveHotbarSlot?.Itemstack != null
    )
      return false;
    counter.SetLit(false);
    return true;
  }

  // The counter a verb may work on: none until it is built, nor for a sneaking click with a block.
  private static BlockEntityCandleCounter? Built(StructureClick click) =>
    Counter(click.World, click.PrincipalSelection.Position)
      is { IsConstructed: true } counter
    && !StationClick.PlacesBlock(click.Player)
      ? counter
      : null;

  private static bool StillHeld(EntityAgent byEntity) =>
    HeldFlames.TryGetValue(byEntity, out StrongBox<long>? at)
    && byEntity.World.ElapsedMilliseconds - at.Value < FlameRefusal.HoldGapMs;

  // Taken from the held item: its use ends at once, and the game's next start would open the window.
  private ClickAnswer LightCandles(StructureClick click) {
    BlockPos principal = click.PrincipalSelection.Position;
    if (
      !IsFlame(click.Held)
      || !IsCandleCell(principal, click.ClickedCell)
      || Counter(click.World, principal)
        is not { IsConstructed: true, CandlesFitted: true } counter
      || (counter.Lit && !StillHeld(click.Player.Entity))
    )
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, principal);
    HeldFlames.Remove(click.Player.Entity);
    if (click.World.Side == EnumAppSide.Server)
      counter.SetLit(true);
    return ClickAnswer.Taken;
  }

  private ClickAnswer FitCandles(StructureClick click) {
    if (
      Built(click) is not { CandlesFitted: false }
      || !HoldsCandles(click.Player)
    )
      return ClickAnswer.Pass;
    return click.Player.Entity.RightHandItemSlot.StackSize < CandleCount
      ? ClickAnswer.Refused(CandlesShortCode)
      : _clicks.Construct(click);
  }

  private ClickAnswer TendCandles(StructureClick click) {
    BlockPos principal = click.PrincipalSelection.Position;
    if (
      Built(click) is not { } counter
      || !IsCandleCell(principal, click.ClickedCell)
      || !TrySnuffCandles(counter, click.Player)
    )
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, principal);
    return ClickAnswer.Taken;
  }

  private ClickAnswer Change(StructureClick click) {
    if (Built(click) is not { } counter)
      return ClickAnswer.Pass;
    BlockPos principal = click.PrincipalSelection.Position;
    return TryChange(
      click.World,
      click.Player,
      principal,
      counter,
      IsCandleCell(principal, click.ClickedCell)
    )
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;
  }

  private ClickAnswer Window(StructureClick click) {
    if (Built(click) is not { } counter || OpenHelpCode == null)
      return ClickAnswer.Pass;
    counter.OnInteract(click.Player);
    return ClickAnswer.Taken;
  }

  /// <summary>The change of a built counter a click asks for: here, the take-off.</summary>
  /// <returns>True when the click was a change's own, refused or not; false when it asks for none.</returns>
  protected virtual bool TryChange(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos,
    BlockEntityCandleCounter counter,
    bool onCandles
  ) {
    if (
      byPlayer.Entity?.Controls.ShiftKey != true
      || byPlayer.InventoryManager.ActiveHotbarSlot?.Itemstack != null
    )
      return false;
    if (!onCandles)
      TakeOff(world, byPlayer, pos, counter);
    return true;
  }

  /// <summary>The interaction lines of the changes a built counter takes.</summary>
  /// <param name="world">The world the table stands in.</param>
  /// <param name="counter">The table's entity.</param>
  protected virtual WorldInteraction[] ChangeHelp(
    IWorldAccessor world,
    BlockEntityCandleCounter counter
  ) =>
    [
      new WorldInteraction
      {
        ActionLangCode = TakeOffHelp,
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
        RequireFreeHand = true,
      },
    ];

  /// <summary>The counter block of this block's domain and side.</summary>
  protected Block Counterpart(IWorldAccessor world, string code) =>
    world.GetBlock(new AssetLocation(Code.Domain, $"{code}-{LastCodePart()}"));

  // A change needs the right to build there, no padlock or reinforcement against it and empty slots; the
  // first refusal is the one said.
  private static bool MayChange(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos,
    BlockEntityCandleCounter counter
  ) {
    if (
      !world.Claims.TryAccess(byPlayer, pos, EnumBlockAccessFlags.BuildOrBreak)
    )
      return false;
    var server = byPlayer as IServerPlayer;
    if (BlockLock.TakingRefusal(world, byPlayer, pos) is { } refusal) {
      server?.SendIngameError(
        refusal,
        Lang.GetL(server.LanguageCode, "game:placefailure-" + refusal)
      );
      return false;
    }
    if (counter.Inventory.All(slot => slot.Empty))
      return true;
    server?.SendIngameError(ClearCode);
    return false;
  }

  private static int StageOf(Block table, BlockEntityCandleCounter counter) =>
    TableChange.Stages(table).Length - (counter.CandlesFitted ? 1 : 2);

  /// <summary>Pays <paramref name="target"/>'s board or book from the player's hotbar and stands it in this
  /// table's place; an order book in hand is taken whole and its orders go with it. The client only takes the press.</summary>
  protected bool Finish(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos,
    BlockEntityCandleCounter counter,
    Block target
  ) {
    ControlPress.Take(byPlayer, pos);
    if (
      world.Side != EnumAppSide.Server
      || !MayChange(world, byPlayer, pos, counter)
    )
      return true;

    var server = byPlayer as IServerPlayer;
    List<FillerCell> cells = ((BlockFilledMegastructure)target)
      .ReservedCellsAt(world, pos)
      .FindAll(c =>
        world.BlockAccessor.GetBlockEntity(c.Pos)
          is not BlockEntityStructureFiller { Principal: { } owner }
        || !owner.Equals(pos)
      );
    if (CellClaims.Refuse(world, byPlayer, cells))
      return true;
    if (!StructureFillers.CanPlace(world, cells, byPlayer)) {
      server?.SendIngameError(BlockedCode);
      return true;
    }
    if (
      StructureFillers.EntityInTheWay(world, target, pos, cells, built: true)
      != null
    ) {
      server?.SendIngameError(
        "entityintersecting",
        Lang.GetL(server.LanguageCode, "game:placefailure-entityintersecting")
      );
      return true;
    }

    ItemSlot hand = byPlayer.Entity.RightHandItemSlot;
    Dictionary<string, string> wildCards = TableChange.WildCards(counter);
    ITreeAttribute? orders = null;
    if (hand.Itemstack is { Collectible: ItemOrderBook } book) {
      wildCards["book"] = book.Attributes.GetString(
        ItemOrderBook.PaidKey,
        ItemOrderBook.DefaultPaid
      );
      orders =
        book.Attributes.GetTreeAttribute(ItemOrderBook.BookKey)?.Clone()
        as ITreeAttribute;
      hand.TakeOut(1);
      hand.MarkDirty();
    } else {
      if (target is BlockLedger && BlockLedger.IsWritten(hand.Itemstack)) {
        server?.SendIngameError(WrittenBookCode);
        return true;
      }
      ExRightClickConstruction payment = TableChange.Construction(
        world.Api,
        target,
        pos,
        TableChange.Fitted(target) - 1,
        wildCards
      );
      if (!payment.OnInteract(byPlayer.Entity, hand)) {
        server?.SendIngameError(ShortCode);
        return true;
      }
      wildCards = payment.StoredWildCards;
    }
    TableChange.To(
      world,
      pos,
      target,
      StageOf(target, counter),
      wildCards,
      orders
    );
    return true;
  }

  /// <summary>What a take-off gives the player: here, the materials of the board or book stage.</summary>
  /// <param name="world">The world the table stands in.</param>
  /// <param name="counter">The table's entity, before the change.</param>
  /// <param name="wildCards">The variants its paid stages are paid in.</param>
  protected virtual ItemStack[] TakenOff(
    IWorldAccessor world,
    BlockEntityCandleCounter counter,
    Dictionary<string, string> wildCards
  ) =>
    TableChange
      .Construction(
        world.Api,
        this,
        counter.Pos,
        TableChange.Fitted(this),
        wildCards
      )
      .GetDrops(1f, world.Rand);

  private void TakeOff(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos,
    BlockEntityCandleCounter counter
  ) {
    ControlPress.Take(byPlayer, pos);
    if (
      world.Side != EnumAppSide.Server
      || !MayChange(world, byPlayer, pos, counter)
    )
      return;

    Dictionary<string, string> wildCards = TableChange.WildCards(counter);
    ItemStack[] taken = TakenOff(world, counter, wildCards);
    TableChange.OweTop(wildCards);
    TableChange.Unfit(this, wildCards);
    Block bare = Counterpart(world, "crafting-officetable");
    TableChange.To(world, pos, bare, StageOf(bare, counter), wildCards);
    foreach (ItemStack stack in taken)
      world.GiveOrDrop(byPlayer, stack, pos.ToVec3d().Add(0.5, 1, 0.5), true);
  }

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    WorldInteraction[] help = GetPlacedBlockInteractionHelp(
      world,
      principalSel,
      forPlayer
    );
    if (!IsCandleCell(principalSel.Position, clickedCell))
      return help;
    help = [.. help.Where(line => line.ActionLangCode != TakeOffHelp)];
    if (
      Counter(world, principalSel.Position)
      is not { CandlesFitted: true } counter
    )
      return help;

    return
    [
      .. help,
      counter.Lit
        ? new WorldInteraction
        {
          ActionLangCode = "iiex:blockhelp-designtable-snuff",
          MouseButton = EnumMouseButton.Right,
        }
        : new WorldInteraction
        {
          ActionLangCode = "iiex:blockhelp-designtable-light",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
          Itemstacks = BlockBehaviorCanIgnite
            .CanIgniteStacks(world.Api, true)
            .ToArray(),
        },
    ];
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var baseHelp =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    if (
      Counter(world, selection.Position) is not { IsConstructed: true } counter
    )
      return baseHelp;

    return
    [
      .. baseHelp,
      .. !counter.CandlesFitted && HoldsCandles(forPlayer)
        ? new[]
        {
          new WorldInteraction
          {
            ActionLangCode = "iiex:blockhelp-designtable-fitcandles",
            MouseButton = EnumMouseButton.Right,
          },
        }
        : [],
      .. ChangeHelp(world, counter),
      .. OpenHelpCode is { } open
        ? new[]
        {
          new WorldInteraction
          {
            ActionLangCode = open,
            MouseButton = EnumMouseButton.Right,
          },
        }
        : [],
    ];
  }

  #endregion
}

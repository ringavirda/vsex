using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Tapping;

/// <summary>The clicks on a tap-hole, as a hearth's tap cell takes them.</summary>
public static class FurnaceTapVerbs {
  internal static readonly AssetLocation FireClayCode = new("game:clay-fire");

  private static readonly ConditionalWeakTable<
    IWorldAccessor,
    ItemStack[]
  > _fireClayStacks = new();
  private static readonly ConditionalWeakTable<
    IWorldAccessor,
    ItemStack[]
  > _ladleStacks = new();

  /// <summary>The fire-clay stacks the plugging hint draws in the player's hand, resolved once per world.</summary>
  internal static ItemStack[] FireClayStacks(IWorldAccessor world) =>
    _fireClayStacks.GetValue(
      world,
      w =>
        w.GetItem(FireClayCode) is { } clay
          ? [new ItemStack(clay, IiexValues.TapPlugClayCost)]
          : []
    );

  internal static ItemStack[] RabbleStacks(
    IWorldAccessor world,
    string domain
  ) =>
    world.GetItem(
      new AssetLocation(domain, PuddlingToolItemDefinitions.RabbleCode)
    )
      is { } rabble
      ? [new ItemStack(rabble)]
      : [];

  /// <summary>The ladles the placing hint draws in the player's hand: each construction at its north side, resolved once per world.</summary>
  internal static ItemStack[] LadleStacks(IWorldAccessor world) =>
    _ladleStacks.GetValue(
      world,
      w =>
        w.Blocks.Where(b =>
            b is BlockShankLadle && BlockShankLadle.SideOf(b) == "n"
          )
          .Select(b => new ItemStack(b))
          .ToArray()
    );

  /// <summary>Gives the player who broke a plug out <see cref="IiexConfig.TapUnplugClayRefund"/> fire clay,
  /// dropped at <paramref name="pos"/> if it does not fit. Creative players get none. Server side only.</summary>
  internal static void RefundPlugClay(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos
  ) {
    if (
      IiexValues.TapUnplugClayRefund <= 0
      || byPlayer.WorldData.CurrentGameMode == EnumGameMode.Creative
      || world.GetItem(FireClayCode) is not { } clay
    )
      return;

    ItemStack stack = new(clay, IiexValues.TapUnplugClayRefund);
    world.GiveOrDrop(byPlayer, stack, pos.ToVec3d().Add(0.5, 0.6, 0.5));
  }

  /// <summary>Three verbs on a tap: the rabble breaks a plug out and opens it (a bare hand is refused), a lit
  /// flame on an open tap blows the furnace in, and fire clay on an open tap plugs it again. A plain click with
  /// a shank ladle sets it under the spout, open or plugged.</summary>
  /// <param name="world">The world the click happens in; the plug and the clay are changed on the server only.</param>
  /// <param name="byPlayer">The player, holding the item the verb is read from.</param>
  /// <param name="selection">The clicked cell.</param>
  /// <param name="tap">The tap-hole the cell hosts.</param>
  /// <returns>Whether the click was handled.</returns>
  public static bool Interact(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection selection,
    IFurnaceTap tap
  ) {
    ClickAnswer answer = Answer(world, byPlayer, selection, tap);
    if (answer.Code is { } code && world.Side == EnumAppSide.Server)
      (byPlayer as IServerPlayer)?.SendIngameError(code, null, answer.Args);
    return answer.Handled;
  }

  /// <summary><see cref="Interact"/> without sending a refusal's line.</summary>
  internal static ClickAnswer Answer(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection selection,
    IFurnaceTap tap
  ) {
    ItemSlot? activeSlot = byPlayer.InventoryManager.ActiveHotbarSlot;
    ItemStack? held = activeSlot?.Itemstack;

    if (
      held?.Block is BlockShankLadle
      && !byPlayer.Entity.Controls.ShiftKey
      && !byPlayer.Entity.Controls.CtrlKey
    )
      return TryParkLadle(world, byPlayer, tap, activeSlot!);

    if (tap.IsPlugged) {
      // Breaking the plug takes the rabble; any other held item is placed instead.
      if (held == null)
        return ClickAnswer.Refused(PlugInPlace);
      if (!IsRabble(held, tap.Block))
        return ClickAnswer.Pass;

      if (world.Side == EnumAppSide.Server) {
        tap.SetPlugged(false, byPlayer.PlayerUID);
        RefundPlugClay(world, byPlayer, selection.Position);
      }
      PlayPlugSound(world, selection.Position, byPlayer, ExSounds.StoneCrush);
      return ClickAnswer.Taken;
    }

    // Open: fire clay stops it again; anything else falls through.
    if (!IsFireClay(held))
      return ClickAnswer.Pass;

    if (held!.StackSize < IiexValues.TapPlugClayCost)
      return ClickAnswer.Refused("iiex-tapnotenoughclay");

    if (world.Side == EnumAppSide.Server) {
      tap.SetPlugged(true);
      if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative) {
        activeSlot!.TakeOut(IiexValues.TapPlugClayCost);
        activeSlot.MarkDirty();
      }
    }
    PlayPlugSound(world, selection.Position, byPlayer, ExSounds.Build);
    return ClickAnswer.Taken;
  }

  private static bool IsRabble(ItemStack held, Block tapBlock) =>
    held.Collectible.Code is { } code
    && code.Domain == tapBlock.Code.Domain
    && code.Path == PuddlingToolItemDefinitions.RabbleCode;

  /// <summary>The pose the held shank ladle parks in at <paramref name="tap"/>: the variant its placement picks for <paramref name="byPlayer"/> in the spout cell.</summary>
  /// <param name="world">World the tap is in; read only.</param>
  /// <param name="byPlayer">Player holding the ladle.</param>
  /// <param name="tap">The tap-hole aimed at; null gives no pose.</param>
  /// <returns>The placed variant, the spout cell and the lang key of the error <see cref="TryParkLadle"/> would give (wet ladle, shank cell without room, spout cell taken), null when it gives none; null when no ladle is held, the tap has no spout or the variant is missing.</returns>
  internal static (Block Placed, BlockPos Cell, string? Refusal)? ParkedLadle(
    IWorldAccessor world,
    IPlayer byPlayer,
    IFurnaceTap? tap
  ) {
    if (
      byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Block
        is not BlockShankLadle ladle
      || tap?.SpoutPos() is not { } spout
    )
      return null;
    BlockSelection target = SpoutTarget(spout);
    if (ladle.PlacedBlock(world, byPlayer, target) is not { } placed)
      return null;
    string failure = "";
    string? refusal =
      BlockShankLadle.IsWet(ladle) ? "game:ingameerror-iiex-ladlewet"
      : ladle.CanPlaceBlock(world, byPlayer, target, ref failure) ? null
      : failure switch {
        "notenoughspace" => "game:ingameerror-iiex-ladlenoroom",
        "notreplaceable" => "game:ingameerror-iiex-ladlenospout",
        "" or "__ignore__" => null,
        _ => "game:placefailure-" + failure,
      };
    return (placed, spout, refusal);
  }

  private static BlockSelection SpoutTarget(BlockPos spout) =>
    new() {
      Position = spout,
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };

  // The click parks the ladle or is refused with a message; a spout with no support under it, or a placement
  // that fails without one, leaves it to the ladle's own placement.
  private static bool TakesLadle(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack ladle,
    BlockPos spout
  ) {
    if (BlockShankLadle.IsWet(ladle.Block))
      return true;
    if (!BlockMoltenCanalTap.HasSolidSupportBelow(world, spout))
      return false;
    string failure = "";
    return ladle.Block.CanPlaceBlock(
        world,
        byPlayer,
        SpoutTarget(spout),
        ref failure
      ) || failure is not ("" or "__ignore__");
  }

  // The game keeps its placement failures under placefailure-{code}, where a Refused answer does not look.
  private static ClickAnswer PlacementRefused(IPlayer byPlayer, string failure) {
    (byPlayer as IServerPlayer)?.SendIngameError(
      failure,
      Lang.Get("game:placefailure-" + failure)
    );
    return ClickAnswer.Taken;
  }

  /// <summary>Sets the held shank ladle in the spout cell through the ladle's own placement, shank toward the player.</summary>
  private static ClickAnswer TryParkLadle(
    IWorldAccessor world,
    IPlayer byPlayer,
    IFurnaceTap tap,
    ItemSlot slot
  ) {
    ItemStack ladle = slot.Itemstack!;
    if (
      tap.SpoutPos() is not { } spout
      || !TakesLadle(world, byPlayer, ladle, spout)
    )
      return ClickAnswer.Pass;
    if (world.Side == EnumAppSide.Client)
      return ClickAnswer.Taken;

    if (BlockShankLadle.IsWet(ladle.Block))
      return ClickAnswer.Refused("iiex-ladlewet");

    string failure = "";
    BlockSelection target = SpoutTarget(spout);
    if (!ladle.Block.TryPlaceBlock(world, byPlayer, ladle, target, ref failure)) {
      return failure switch {
        "notenoughspace" => ClickAnswer.Refused("iiex-ladlenoroom"),
        "notreplaceable" => ClickAnswer.Refused("iiex-ladlenospout"),
        "" or "__ignore__" => ClickAnswer.Pass,
        _ => PlacementRefused(byPlayer, failure),
      };
    }

    if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative) {
      slot.TakeOut(1);
      slot.MarkDirty();
    }
    ExSounds.Play(world.Api, spout, ExSounds.Ingot, 0.7f);
    return ClickAnswer.Taken;
  }

  private static void PlayPlugSound(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    AssetLocation sound
  ) => ExSounds.PlayAt(world, pos, sound, byPlayer);

  /// <summary>Whether the held stack is a flame that can set something alight; vanilla's own
  /// <c>*-lit-*</c> marker, deliberately not the firestarter.</summary>
  private static bool CanIgnite(ItemStack? stack) =>
    stack?.Block?.HasBehavior<BlockBehaviorCanIgnite>() == true;

  internal const string AlreadyLit = "iiex-tapalreadylit";
  private const string PlugInPlace = "iiex-tap-plugneedsrabble";

  /// <summary>The in-game error of a flame refused at an open tap, with the arguments of its text.</summary>
  internal static (string Code, object[] Args) BlowInRefusal(
    BlockEntityFurnaceCore core
  ) {
    if (core is not BlockEntityShaftFurnace { BlownIn: false } shaft)
      return (AlreadyLit, []);
    if (shaft.IsFlooded)
      return ("iiex-tapflooded", []);
    if (shaft.ChargeWouldCatch)
      return ("iiex-tapnoblast", []);
    int lacking = shaft.ColumnsWithoutRacewayFuel;
    return lacking > 1
      ? ("iiex-tapnocoke-columns", [lacking])
      : ("iiex-tapnocoke", []);
  }

  /// <summary>Seconds a flame is held at a tap before the furnace catches, as at a vanilla bloomery.</summary>
  internal const float IgniteHoldSeconds = 4f;

  /// <summary>The held flame's answer for a shaft hearth: ignitable while the tap the player looks at is open, the
  /// structure stands complete and the charge would catch, held for <see cref="IgniteHoldSeconds"/> to light it. A
  /// plugged tap, an incomplete structure, a furnace already blown in and a charge that would not catch suppress the
  /// default hold, so no fire block is set in front of the tap; the refusal is sent to the player once a hold. Not
  /// ignitable where the player looks at no tap or holds no lit flame, the firestarter included.</summary>
  /// <param name="byEntity">The player holding the flame; its current selection names the clicked cell.</param>
  /// <param name="principal">The hearth's principal cell.</param>
  /// <param name="secondsIgniting">Seconds the flame has been held.</param>
  internal static EnumIgniteState TryIgnite(
    EntityAgent byEntity,
    BlockPos principal,
    float secondsIgniting
  ) {
    if (
      !CanIgnite(byEntity.RightHandItemSlot?.Itemstack)
      || AimedTap(byEntity, principal) is not var (furnace, tap)
    )
      return EnumIgniteState.NotIgnitable;
    if (tap.IsPlugged) {
      FlameRefusal.Say(byEntity, furnace.BlownIn ? AlreadyLit : PlugInPlace);
      return EnumIgniteState.NotIgnitablePreventDefault;
    }
    if (!furnace.StructureComplete) {
      FlameRefusal.Say(
        byEntity,
        furnace.BlownIn ? AlreadyLit : IgniteRefusals.Incomplete
      );
      return EnumIgniteState.NotIgnitablePreventDefault;
    }
    if (!furnace.CanBlowIn) {
      (string code, object[] args) = BlowInRefusal(furnace);
      FlameRefusal.Say(byEntity, code, args);
      return EnumIgniteState.NotIgnitablePreventDefault;
    }
    return secondsIgniting >= IgniteHoldSeconds
      ? EnumIgniteState.IgniteNow
      : EnumIgniteState.Ignitable;
  }

  /// <summary>Lights the furnace through the tap the player looks at when the game ends a torch's hold, on the server
  /// only; a torch's hold ends at vanilla's 3.2 s and a firestarter's at <see cref="IgniteHoldSeconds"/>.</summary>
  /// <param name="byEntity">The player holding the flame.</param>
  /// <param name="principal">The hearth's principal cell.</param>
  /// <param name="secondsIgniting">Seconds the flame was held.</param>
  /// <param name="handling">Set to prevent the default fire block when a tap is looked at.</param>
  internal static void IgniteOver(
    EntityAgent byEntity,
    BlockPos principal,
    float secondsIgniting,
    ref EnumHandling handling
  ) {
    if (AimedTap(byEntity, principal) is not var (furnace, tap))
      return;
    handling = EnumHandling.PreventDefault;
    if (
      byEntity.World.Side == EnumAppSide.Server
      && !tap.IsPlugged
      && furnace.TryLightFromTap(tap.Pos)
    )
      FlameRefusal.Skip(byEntity, AlreadyLit);
  }

  private static (BlockEntityShaftFurnace Furnace, IFurnaceTap Tap)? AimedTap(
    EntityAgent byEntity,
    BlockPos principal
  ) {
    if (
      byEntity.World.BlockAccessor.GetBlockEntity(principal)
        is not BlockEntityShaftFurnace furnace
      || furnace
        is BlockEntityCupolaFurnace { IsConstructed: false }
          or BlockEntityBlastFurnaceCold { IsConstructed: false }
      || (byEntity as EntityPlayer)?.Player?.CurrentBlockSelection?.Position
        is not { } cell
      || furnace.TapAt(cell) is not { } tap
    )
      return null;
    return (furnace, tap);
  }

  /// <summary>The verbs the tap-hole of a shaft hearth offers a player: the rabble breaks a plugged tap open; an
  /// open one takes a held flame while its furnace is unlit, the shank ladle at its spout and fire clay.</summary>
  /// <param name="world">The world the help is drawn in.</param>
  /// <param name="domain">The domain of the hearth's block, which names the rabble.</param>
  /// <param name="hole">The tap-hole the player looks at.</param>
  internal static WorldInteraction[] TapHelp(
    IWorldAccessor world,
    string domain,
    FurnaceTapHole hole
  ) {
    List<WorldInteraction> verbs = [];
    if (hole.IsPlugged)
      verbs.Add(
        new() {
          ActionLangCode = "iiex:blockhelp-tap-unplug",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = RabbleStacks(world, domain),
        }
      );
    if (
      !hole.IsPlugged
      && hole.Furnace
        is not null
          and not BlockEntityShaftFurnace { BlownIn: true }
    )
      verbs.Add(BlowInHelp(world));
    if (
      hole.SpoutPos() is { } spout
      && !hole.HasSinkBelow()
      && BlockMoltenCanalTap.HasSolidSupportBelow(world, spout)
    )
      verbs.Add(LadleHelp(world));
    if (!hole.IsPlugged)
      verbs.Add(PlugHelp(world));
    return [.. verbs];
  }

  /// <summary>Every verb a shaft hearth's taps take, as the handbook lists them.</summary>
  /// <param name="world">The client world.</param>
  /// <param name="domain">The domain of the hearth's block, which names the rabble.</param>
  internal static WorldInteraction[] HandbookTapHelp(
    IWorldAccessor world,
    string domain
  ) =>
    [
      new()
      {
        ActionLangCode = "iiex:blockhelp-tap-unplug",
        MouseButton = EnumMouseButton.Right,
        Itemstacks = RabbleStacks(world, domain),
      },
      BlowInHelp(world),
      LadleHelp(world),
      PlugHelp(world),
    ];

  private static WorldInteraction BlowInHelp(IWorldAccessor world) =>
    new() {
      ActionLangCode = "iiex:blockhelp-tap-blowin",
      HotKeyCode = "shift",
      MouseButton = EnumMouseButton.Right,
      Itemstacks =
      [
        .. BlockBehaviorCanIgnite.CanIgniteStacks(world.Api, false),
      ],
    };

  private static WorldInteraction LadleHelp(IWorldAccessor world) =>
    new() {
      ActionLangCode = "iiex:blockhelp-tap-placecontent",
      MouseButton = EnumMouseButton.Right,
      Itemstacks = LadleStacks(world),
    };

  private static WorldInteraction PlugHelp(IWorldAccessor world) =>
    new() {
      ActionLangCode = "iiex:blockhelp-tap-plug",
      MouseButton = EnumMouseButton.Right,
      Itemstacks = FireClayStacks(world),
    };

  internal static bool IsFireClay(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
    && code.Domain == FireClayCode.Domain
    && code.Path == FireClayCode.Path;
}

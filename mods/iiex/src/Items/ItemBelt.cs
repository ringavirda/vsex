using System;
using System.Collections.Generic;
using System.Text;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Items;

/// <summary>
/// The leather belt: a click on a fitted pulley holds the belt's first end, a click on a second fitted pulley
/// strings the belt between the two and spends it, open, or crossed with sneak held on the second click. A
/// refused second click clears the first end. While an end is held, the belt a second click would string is projected.
/// </summary>
[ItemRegister]
public class ItemBelt : Item {
  /// <summary>Stack attribute holding the belt's wear, 0 to 1; absent on a new belt.</summary>
  public const string WearKey = "beltWear";

  /// <summary>The HUD line shown while an end is held and no refusal applies.</summary>
  public const string HeldLine = "iiex:belt-held";

  /// <summary>The refusal code for a pulley that already holds or carries a belt.</summary>
  public const string TakenCode = "iiex-belt-taken";

  /// <summary>The refusal code for a second click on the pulley the first end is held at.</summary>
  public const string SameCode = "iiex-belt-same";

  /// <summary>The refusal code for a first end whose pulley is gone or in an unloaded chunk.</summary>
  public const string GoneCode = "iiex-belt-gone";

  /// <summary>Every refusal code a click can show, each resolved through <c>ingameerror-</c>.</summary>
  public static readonly IReadOnlyList<string> Refusals =
  [
    TakenCode,
    SameCode,
    GoneCode,
    BeltPath.NotParallel,
    BeltPath.Plane,
    BeltPath.Reach,
    BeltPath.Overlap,
    BeltPath.Blocked,
    BeltPath.CrossBelt,
  ];

  private const string FirstKey = "beltFirst";

  /// <summary>Steps of the durability bar a belt shows: one per per cent of wear.</summary>
  public const int BarSteps = 100;

  /// <summary>The wear a belt stack carries.</summary>
  /// <returns>0 to 1; 0 for a stack with none.</returns>
  public static float WearOf(ItemStack stack) =>
    stack.Attributes.GetFloat(WearKey);

  public override int GetMaxDurability(ItemStack itemstack) => BarSteps;

  public override int GetRemainingDurability(ItemStack itemstack) =>
    BarSteps - (int)MathF.Round(WearOf(itemstack) * BarSteps);

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
    if (inSlot.Itemstack is { } stack && WearOf(stack) > 0f)
      dsc.AppendLine(
        Lang.Get("iiex:belt-wear", (WearOf(stack) * 100f).ToString("0"))
      );
  }

  /// <summary>Handles a click of the belt in <paramref name="slot"/> on the cell at <paramref name="pos"/>. The
  /// work is done on the server only.</summary>
  /// <param name="world">The world of either side.</param>
  /// <param name="player">The player clicking.</param>
  /// <param name="slot">The player's active slot, holding a belt.</param>
  /// <param name="pos">The cell clicked.</param>
  /// <param name="crossed">Whether sneak is held; it strings the belt crossed on a second click and does nothing on a first.</param>
  /// <returns>True when the cell, or the principal of the filler in it, carries a fitted pulley, so the click is the belt's whether or not it was allowed.</returns>
  public static bool Use(
    IWorldAccessor world,
    IPlayer player,
    ItemSlot slot,
    BlockPos pos,
    bool crossed
  ) {
    if (PulleyAt(world, pos) is not { } pulley)
      return false;
    if (world.Side != EnumAppSide.Server || slot.Itemstack is not { } stack)
      return true;
    BlockPos? first = ReadFirst(stack);
    if (first == null) {
      if (Carries(pulley))
        Refuse(player, TakenCode);
      else
        Hold(stack, pulley.Pulley.Cell);
      slot.MarkDirty();
      return true;
    }
    stack.Attributes.RemoveAttribute(FirstKey);
    string? code = TryString(
      world,
      first,
      pulley.Pulley.Cell,
      WearOf(stack),
      crossed
    );
    if (code != null)
      Refuse(player, code);
    else if (player.WorldData.CurrentGameMode != EnumGameMode.Creative)
      slot.TakeOut(1);
    slot.MarkDirty();
    return true;
  }

  /// <summary>Strings a belt between two fitted pulleys: the first pulley's <see cref="BEBehaviorMpBelt"/> is
  /// connected to the second at the ratio of their sizes, with the wear given.</summary>
  /// <param name="world">The server world.</param>
  /// <param name="first">The cell of the pulley the belt starts at; it holds the link.</param>
  /// <param name="second">The cell of the pulley the belt ends at.</param>
  /// <param name="wear">The wear the strung belt starts with, 0 to 1.</param>
  /// <param name="crossed">True strings the belt crossed, which turns the second pulley against the first; false strings it open.</param>
  /// <returns>Null when the belt was strung; otherwise the first refusal code of <see cref="Refusals"/> that applies, with nothing changed.</returns>
  public static string? TryString(
    IWorldAccessor world,
    BlockPos first,
    BlockPos second,
    float wear,
    bool crossed
  ) {
    var (code, near, far) = Judge(world, first, second);
    if (code != null)
      return code;
    if (near?.Belt is not { } belt || far == null)
      return GoneCode;
    belt.Connect(
      NodeKey.Centre(first),
      NodeKey.Centre(second),
      near.Pulley.Size,
      far.Pulley.Size,
      crossed
    );
    belt.Wear = wear;
    near.Fit.ResetWatch(wear);
    BeltPaths.Of(world.Api)?.Claim(near.Fit);
    near.Fit.Blockentity.MarkDirty(true);
    ExSounds.PlayAt(
      world,
      first,
      IiexSounds.BeltFit,
      null,
      false,
      LineSounds.OneShotRange,
      LineSounds.BeltFitVolume
    );
    return null;
  }

  /// <summary>Runs the checks of a second click and changes nothing.</summary>
  /// <param name="world">The world of either side.</param>
  /// <param name="first">The cell of the pulley the first end is held at.</param>
  /// <param name="second">The principal cell of the pulley aimed at.</param>
  /// <param name="whole">True runs every check; false skips the claimed-path check, which needs the server's belt
  /// paths.</param>
  /// <returns>The first refusal code of <see cref="Refusals"/> that applies, or null when the belt fits; with the two
  /// pulleys when both were found.</returns>
  internal static (string? Code, Fitted? Near, Fitted? Far) Judge(
    IWorldAccessor world,
    BlockPos first,
    BlockPos second,
    bool whole = true
  ) {
    if (first.Equals(second))
      return (SameCode, null, null);
    if (
      PulleyAt(world, first) is not { } near
      || PulleyAt(world, second) is not { } far
    )
      return (GoneCode, null, null);
    if (Carries(near) || Carries(far))
      return (TakenCode, near, far);
    if (near.Belt == null)
      return (GoneCode, near, far);
    BeltPulley a = near.Pulley;
    BeltPulley b = far.Pulley;
    List<BlockPos> claimed = [.. near.Fit.HeldCells(), .. far.Fit.HeldCells()];
    string? refused =
      whole && BeltPaths.Of(world.Api) is { } paths
        ? paths.Check(a, b, claimed)
        : BeltPath.Check(world.BlockAccessor, a, b, claimed);
    return (refused, near, far);
  }

  /// <summary>What the belt in <paramref name="slot"/> shows while an end is held: the held cell, the strap a second
  /// click on the aimed pulley would string, and the line for the HUD.</summary>
  /// <param name="world">The client world.</param>
  /// <param name="slot">The player's active slot.</param>
  /// <param name="selection">The block aimed at; may be null.</param>
  /// <param name="crossed">Whether sneak is held, which strings the belt crossed.</param>
  /// <param name="answers">The server's answers; null judges on the client's checks alone. Asked on each change of the
  /// aimed pulley or of <paramref name="crossed"/>, and dropped when no end is held or no pulley is aimed.</param>
  /// <returns>Null without a belt in the slot holding a first end. The strap is null when no fitted pulley is aimed or
  /// the held one is gone; it is refused by the server's answer once it arrives, until then by the client's checks of
  /// <see cref="Judge"/>.</returns>
  internal static BeltAim? Aim(
    IWorldAccessor world,
    ItemSlot slot,
    BlockSelection? selection,
    bool crossed,
    BeltAnswers? answers
  ) {
    if (
      slot.Itemstack is not { Collectible: ItemBelt } stack
      || ReadFirst(stack) is not { } held
    ) {
      answers?.Drop();
      return null;
    }
    string line = Lang.Get(HeldLine);
    if (
      selection == null
      || PulleyAt(world, selection.Position) is not { } aimed
    ) {
      answers?.Drop();
      return new BeltAim(held, null, line);
    }
    var key = new BeltKey(held.Copy(), aimed.Pulley.Cell.Copy(), crossed);
    (bool answered, string? code) = answers?.Ask(key) ?? (false, null);
    if (!answered)
      code = Judge(world, held, aimed.Pulley.Cell, whole: false).Code;
    BeltStrap? strap = PulleyAt(world, held) is { } near
      ? new BeltStrap(
        near.Pulley,
        aimed.Pulley,
        PulleyItemDefinitions.DrawnRimRadius(near.Pulley.Size),
        PulleyItemDefinitions.DrawnRimRadius(aimed.Pulley.Size),
        crossed,
        code != null
      )
      : null;
    if (code != null)
      line = Lang.Get("game:ingameerror-" + code);
    return new BeltAim(held, strap, line);
  }

  private BeltProjection? _projection;
  private BeltAnswers? _answers;

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    if (api is ICoreClientAPI capi)
      _projection = new BeltProjection(
        capi,
        player =>
          Aim(
            capi.World,
            player.InventoryManager.ActiveHotbarSlot,
            player.CurrentBlockSelection,
            player.Entity.Controls.ShiftKey,
            _answers ??= capi.ModLoader.GetModSystem<BeltAimSystem>()?.Answers
          )
      );
  }

  public override void OnUnloaded(ICoreAPI api) {
    _projection?.Dispose();
    _projection = null;
    base.OnUnloaded(api);
  }

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handling
  ) {
    IPlayer? player = (byEntity as EntityPlayer)?.Player;
    if (
      blockSel != null
      && player != null
      && byEntity.World.Claims.TryAccess(
        player,
        blockSel.Position,
        EnumBlockAccessFlags.Use
      )
      && Use(
        byEntity.World,
        player,
        slot,
        blockSel.Position,
        byEntity.Controls.ShiftKey
      )
    ) {
      handling = EnumHandHandling.PreventDefault;
      return;
    }
    base.OnHeldInteractStart(
      slot,
      byEntity,
      blockSel,
      entitySel,
      firstEvent,
      ref handling
    );
  }

  /// <summary>The held-item help: the first click while no end is held, the open and the crossed second click once one is.</summary>
  public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot) {
    List<WorldInteraction> help =
    [
      .. base.GetHeldInteractionHelp(inSlot) ?? [],
    ];
    if (inSlot.Itemstack is { } stack && ReadFirst(stack) != null) {
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:heldhelp-belt-open",
          MouseButton = EnumMouseButton.Right,
        }
      );
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:heldhelp-belt-crossed",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
        }
      );
    } else
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:heldhelp-belt-hold",
          MouseButton = EnumMouseButton.Right,
        }
      );
    return [.. help];
  }

  internal sealed record Fitted(
    BeltPulley Pulley,
    BEBehaviorPulley Fit,
    BEBehaviorMpBelt? Belt
  );

  internal static Fitted? PulleyAt(IWorldAccessor world, BlockPos pos) {
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityStructureFiller {
        Principal: { } principal
      }
    )
      pos = principal;
    if (
      world.BlockAccessor.GetBlockEntity(pos) is not { } entity
      || entity.GetBehavior<BEBehaviorPulley>() is not { Fitted: true } fit
      || entity.Block is not BlockCastIronShaft { Orientation: { } orientation }
    )
      return null;
    return new Fitted(
      new BeltPulley(
        pos.Copy(),
        BEBehaviorPulley.AxisOf(orientation),
        fit.Size
      ),
      fit,
      entity.GetBehavior<BEBehaviorMpBelt>()
    );
  }

  internal static bool Carries(Fitted pulley) => pulley.Belt?.FarCell != null;

  internal static BlockPos? ReadFirst(ItemStack stack) =>
    stack.Attributes.GetTreeAttribute(FirstKey) is { } tree
      ? new BlockPos(tree.GetInt("x"), tree.GetInt("y"), tree.GetInt("z"))
      : null;

  private static void Hold(ItemStack stack, BlockPos pos) {
    var tree = stack.Attributes.GetOrAddTreeAttribute(FirstKey);
    tree.SetInt("x", pos.X);
    tree.SetInt("y", pos.Y);
    tree.SetInt("z", pos.Z);
  }

  private static void Refuse(IPlayer player, string code) =>
    (player as IServerPlayer)?.SendIngameError(code);
}

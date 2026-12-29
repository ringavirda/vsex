using System.Runtime.CompilerServices;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.Shared;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;

/// <summary>
/// Makes a collectible a casing iron: on any cell of a built puddling furnace part or its stack foot a click fits the iron
/// on the course, buckstay or tie-rod it tints, paid from the held stack and the carried bolts. A click on anything else
/// is left to the collectible.
/// </summary>
[CollectibleBehaviorRegister]
public class CollectibleBehaviorCasingIron(CollectibleObject collObj)
  : CollectibleBehavior(collObj) {
  private ExCoursePreview? _preview;

  /// <summary>Tints the cells the held iron would fit on the aimed course and the cells of a refused fit. Built on the first call; client side only.</summary>
  /// <param name="capi">The client API.</param>
  /// <param name="player">The local player, holding this collectible in the active slot.</param>
  public void Preview(ICoreClientAPI capi, IPlayer player) {
    _preview ??= new ExCoursePreview(
      capi,
      "iiex:casing-preview-" + collObj.Code.Path
    );
    ItemSlot? slot = player.InventoryManager?.ActiveHotbarSlot;
    if (CasingFit.IronOf(slot?.Itemstack) is not { } iron)
      return;
    bool free = player.WorldData.CurrentGameMode == EnumGameMode.Creative;
    int available = free ? int.MaxValue : slot!.StackSize;
    int bolts = free
      ? int.MaxValue
      : CasingFit.Carried(player, CasingFit.BoltCode);
    _preview.Drive(
      player,
      collObj,
      player.CurrentBlockSelection,
      sel =>
        CasingFit.Preview(
          player.Entity.World,
          sel.Position,
          iron,
          available,
          bolts,
          free || CasingFit.HoldsWrench(player)
        )
    );
  }

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handHandling,
    ref EnumHandling handling
  ) {
    base.OnHeldInteractStart(
      slot,
      byEntity,
      blockSel,
      entitySel,
      firstEvent,
      ref handHandling,
      ref handling
    );
    if (
      blockSel == null
      || !CasingFit.IsCasingCell(byEntity.World, blockSel.Position)
    )
      return;
    if (HeldPress.Repeats(firstEvent, ref handHandling)) {
      handling = EnumHandling.PreventSubsequent;
      return;
    }
    IPlayer? player = (byEntity as EntityPlayer)?.Player;
    if (
      player != null
      && !byEntity.World.Claims.TryAccess(
        player,
        blockSel.Position,
        EnumBlockAccessFlags.BuildOrBreak
      )
    ) {
      handHandling = EnumHandHandling.PreventDefault;
      handling = EnumHandling.PreventSubsequent;
      return;
    }
    bool free = player?.WorldData.CurrentGameMode == EnumGameMode.Creative;
    if (
      CasingFit.TryFit(
        byEntity.World,
        slot,
        player,
        blockSel,
        free,
        out string failureCode,
        out object[] failureArgs
      )
    ) {
      handHandling = EnumHandHandling.PreventDefault;
      handling = EnumHandling.PreventSubsequent;
      _preview?.Clear();
    } else if (failureCode is not ("" or CasingFit.UnbuiltCode)) {
      handHandling = EnumHandHandling.PreventDefault;
      handling = EnumHandling.PreventSubsequent;
      (byEntity.World.Api as ICoreClientAPI)?.TriggerIngameError(
        this,
        failureCode,
        Lang.Get("placefailure-" + failureCode, failureArgs)
      );
    }
  }
}

/// <summary>Attaches <see cref="CollectibleBehaviorCasingIron"/> to the collectibles that are casing iron.</summary>
public static class CasingIrons {
  /// <summary>The codes of the collectibles <see cref="Attach"/> makes casing iron.</summary>
  public static readonly string[] Codes =
  [
    "iiex:castplate-casing",
    "iiex:castbuckstay",
    "iiex:band",
  ];

  /// <summary>Attaches the behaviour to each of <see cref="Codes"/> that does not carry it, ahead of its other behaviours, so a click on a casing cell is the iron's before ground storage can take it. Run once the items are registered, from <c>AssetsFinalize</c>, on both sides.</summary>
  /// <remarks>On a client API the first call also registers the held tick that drives each behaviour's preview, since a collectible behaviour has no held-idle hook; it does so even when the behaviours were already attached through items the server side shares, and only once per client API.</remarks>
  /// <returns>How many collectibles gained the behaviour.</returns>
  public static int Attach(ICoreAPI api) {
    int attached = 0;
    foreach (string code in Codes) {
      Item? item = api.World.GetItem(new AssetLocation(code));
      if (
        item == null
        || item.GetCollectibleBehavior<CollectibleBehaviorCasingIron>(false)
          != null
      )
        continue;
      var behavior = new CollectibleBehaviorCasingIron(item);
      behavior.Initialize(new JsonObject(new JObject()));
      item.CollectibleBehaviors = [behavior, .. item.CollectibleBehaviors];
      attached++;
    }
    if (api is ICoreClientAPI capi && Ticking.TryAdd(capi, null))
      capi.Event.RegisterGameTickListener(_ => Tick(capi), 50);
    return attached;
  }

  private static readonly ConditionalWeakTable<
    ICoreClientAPI,
    object?
  > Ticking = new();

  private static void Tick(ICoreClientAPI capi) {
    if (capi.World.Player is not { } player)
      return;
    player
      .InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible?.GetCollectibleBehavior<CollectibleBehaviorCasingIron>(
        false
      )
      ?.Preview(capi, player);
  }
}

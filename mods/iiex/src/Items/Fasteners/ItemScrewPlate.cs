using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Items.Fasteners;

/// <summary>
/// The screw plate: held in the main hand with bolt or vice screw blanks in the off hand, a held right click
/// threads one blank every <see cref="HoldSeconds"/> (bolt) or <see cref="ViceScrewHoldSeconds"/> (vice screw)
/// while blanks last. Each part wears the plate <see cref="FormingRecipeDefinitions.HandThreadingWear"/> points.
/// </summary>
[ItemRegister]
public class ItemScrewPlate : Item {
  /// <summary>The seconds of one held click that thread one bolt blank.</summary>
  public const float HoldSeconds = 2f;

  /// <summary>The seconds of one held click that thread one vice screw blank: <see cref="HoldSeconds"/> scaled by the
  /// screw's material units over a bolt's. An estimate.</summary>
  public const float ViceScrewHoldSeconds =
    HoldSeconds
    * ViceItemDefinitions.ScrewUnits
    / FastenerItemDefinitions.BoltUnits;

  /// <summary>The refusal code for an off hand holding no threadable blank, resolved through <c>ingameerror-</c>.</summary>
  public const string NoBlankCode = "iiex-screwplate-noblank";

  private const string ThreadedKey = "threaded";

  /// <summary>What one blank is threaded into, by the product's code path, and the seconds of the hold.</summary>
  internal readonly record struct Threading(string Product, float Seconds);

  /// <summary>The threadings by the blank's code path.</summary>
  internal static readonly Dictionary<string, Threading> Threadings = new() {
    [FastenerItemDefinitions.BoltBlankCode] = new(
      FastenerItemDefinitions.BoltCode,
      HoldSeconds
    ),
    [ViceItemDefinitions.ScrewBlankCode] = new(
      ViceItemDefinitions.ScrewCode,
      ViceScrewHoldSeconds
    ),
  };

  private Threading? ThreadingOf(ItemSlot slot) =>
    BlockEntityFastenerBench.PartWorkedBench(slot.Itemstack) is null
    && slot.Itemstack?.Collectible.Code is { } code
    && code.Domain == Code.Domain
    && Threadings.TryGetValue(code.Path, out Threading threading)
      ? threading
      : null;

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handling
  ) {
    if (ThreadingOf(byEntity.LeftHandItemSlot) is null) {
      // Unhandled, so the server never hears of this click: the line is the client's to show.
      if (firstEvent && byEntity.World.Api is ICoreClientAPI capi) {
        string code = BlockEntityFastenerBench.PartWorkedBench(
          byEntity.LeftHandItemSlot.Itemstack
        )
          is { } machine
          ? BenchLines.PartWorked(machine)
          : NoBlankCode;
        capi.TriggerIngameError(this, code, Lang.Get("ingameerror-" + code));
      }
      return;
    }
    slot.Itemstack!.TempAttributes.RemoveAttribute(ThreadedKey);
    handling = EnumHandHandling.PreventDefault;
  }

  public override bool OnHeldInteractStep(
    float secondsUsed,
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel
  ) {
    if (
      slot.Empty || ThreadingOf(byEntity.LeftHandItemSlot) is not { } threading
    )
      return false;
    if (byEntity.World.Side != EnumAppSide.Server)
      return true;
    ITreeAttribute attributes = slot.Itemstack!.TempAttributes;
    int done = attributes.GetInt(ThreadedKey);
    if (secondsUsed < (done + 1) * threading.Seconds)
      return true;
    attributes.SetInt(ThreadedKey, done + 1);
    Thread(slot, byEntity, threading);
    return !slot.Empty && ThreadingOf(byEntity.LeftHandItemSlot) is not null;
  }

  public override void OnHeldInteractStop(
    float secondsUsed,
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel
  ) {
    if (slot.Empty)
      return;
    slot.Itemstack!.TempAttributes.RemoveAttribute(ThreadedKey);
  }

  public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot) =>
    [
      .. base.GetHeldInteractionHelp(inSlot) ?? [],
      new WorldInteraction
      {
        ActionLangCode = "iiex:screwplate-help-thread",
        MouseButton = EnumMouseButton.Right,
      },
    ];

  private void Thread(ItemSlot slot, EntityAgent byEntity, Threading threading) {
    IWorldAccessor world = byEntity.World;
    ItemSlot blanks = byEntity.LeftHandItemSlot;
    ItemStack blank = blanks.Itemstack;
    blanks.TakeOut(1);
    blanks.MarkDirty();
    var product = new ItemStack(
      world.GetItem(new AssetLocation(Code.Domain, threading.Product))
    );
    StockHeat.Carry(world, blank, product);
    world.GiveOrDrop(
      (byEntity as EntityPlayer)?.Player,
      product,
      byEntity.Pos.XYZ
    );
    DamageItem(
      world,
      byEntity,
      slot,
      FormingRecipeDefinitions.HandThreadingWear
    );
    slot.MarkDirty();
  }
}

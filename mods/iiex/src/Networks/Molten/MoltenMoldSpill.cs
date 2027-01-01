using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using IronIndustryExpanded.Structures.Casting.CastMold;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Networks.Molten;

/// <summary>A tool mold holding liquid metal may only be carried in the active hand; elsewhere it spills.</summary>
public static class MoltenMoldSpill {
  /// <summary>Spill notification code, resolved client-side from "game:ingameerror-{code}".</summary>
  public const string ErrorCode = "iiex-moltenspill";

  /// <summary>Whether a block gets the enhanced mold handling (spill, burn, carry).</summary>
  public static bool IsHandledMold(Block? block) =>
    block is BlockCastMold
    || (IiexValues.EnhanceVanillaMolds && block is BlockToolMold);

  /// <summary>Strips a slotted mold's molten contents and notifies the player; returns true if it spilled. With
  /// <paramref name="feet"/> set, the metal puddles there when an iron floor lies under it
  /// (<see cref="MoltenSpill.Land"/>) and is lost otherwise; a fire there is laid to
  /// <paramref name="startedByUid"/>, empty for nobody.</summary>
  public static bool SpillIfMolten(
    ItemSlot? slot,
    IWorldAccessor world,
    IServerPlayer? notify,
    BlockPos? feet = null,
    string startedByUid = ""
  ) {
    if (slot?.Itemstack is not { } stack || !IsHandledMold(stack.Block))
      return false;

    var (contents, fill) = MoltenContents.Read(
      stack,
      MoltenContents.MoldUnitsKey,
      world
    );
    if (contents?.Collectible == null || fill <= 0)
      return false;

    if (!MoltenMetal.IsLiquid(world, contents))
      return false;

    stack.Attributes?.RemoveAttribute("blockEntityAttributes");
    slot.MarkDirty();
    if (feet != null)
      MoltenSpill.Land(
        world,
        feet,
        contents.Collectible.Code.ToString(),
        MoltenMetal.GetTemperature(world, contents),
        fill,
        startedByUid
      );
    notify?.SendIngameError(ErrorCode);
    return true;
  }

  /// <summary>Error code for refusing to hand over a liquid mold into occupied hands.</summary>
  public const string NeedEmptyHandsCode = "iiex-needemptyhands";

  /// <summary>True when <paramref name="contents"/>/<paramref name="units"/> describe metal that is still liquid.</summary>
  public static bool IsLiquidContent(
    IWorldAccessor world,
    ItemStack? contents,
    int units
  ) =>
    contents?.Collectible != null
    && units > 0
    && MoltenMetal.IsLiquid(world, contents);

  /// <summary>Returns true and notifies the player when a liquid mold's pickup must be refused for an occupied active hand.</summary>
  public static bool DenyLiquidPickup(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack? contents,
    int units
  ) {
    if (!IsLiquidContent(world, contents, units))
      return false;
    if (byPlayer.InventoryManager?.ActiveHotbarSlot?.Empty == true)
      return false;

    (byPlayer as IServerPlayer)?.SendIngameError(NeedEmptyHandsCode);
    return true;
  }

  /// <summary>Hands <paramref name="stack"/> to the player: a liquid mold into the active hand, anything else to the inventory or <paramref name="dropPos"/>.</summary>
  public static void GiveMoldStack(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack stack,
    bool liquid,
    Vec3d dropPos
  ) {
    var active = byPlayer.InventoryManager?.ActiveHotbarSlot;
    if (liquid && active?.Empty == true) {
      active.Itemstack = stack;
      active.MarkDirty();
      return;
    }

    world.GiveOrDrop(byPlayer, stack, dropPos);
  }
}

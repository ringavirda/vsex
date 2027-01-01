using System;
using System.Collections.Generic;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Networks.Molten.Canals;

/// <summary>
/// What a mold parked under a tap holds: one metal with slag over it, kept as the content stack, its
/// metal units and a slag count. A mold with any slag, or whose content is slag alone, is ruined: it cannot be
/// lifted while liquid, and once set it gives the empty mold with bits of the metal and lumps of the slag.
/// </summary>
internal static class MoldBath {
  /// <summary>Error code for lifting a ruined mold that has not set.</summary>
  internal const string RuinedHotError = "iiex-mold-ruinedhot";

  /// <summary>Units of a bit or lump the ruined cast breaks into.</summary>
  internal const int ScrapUnits = 5;

  private static string SlagCode =>
    MetalRegistry.MoltenItemOf("slag").ToString();

  /// <summary>Whether the mold holds slag, over a metal or alone, or puddling cinder.</summary>
  internal static bool IsRuined(ItemStack? content, int units, int slag) =>
    content?.Collectible != null
    && units > 0
    && (
      slag > 0
      || MoltenMetal.IsSlag(content.Collectible.Code.ToString())
      || MoltenMetal.IsSeparateSlag(content.Collectible.Code.ToString())
    );

  /// <summary>The stack a surface is drawn in: slag when any lies over the metal, else the metal.</summary>
  internal static ItemStack? SurfaceStack(
    IWorldAccessor world,
    ItemStack? content,
    int slag
  ) =>
    content == null || slag <= 0
      ? content
      : MoltenMetal.CreateStack(
        world,
        SlagCode,
        MoltenMetal.GetTemperature(world, content)
      ) ?? content;

  /// <summary>Refuses, with <see cref="RuinedHotError"/>, lifting a ruined mold whose cast is liquid.</summary>
  /// <returns>True when the lift is refused.</returns>
  internal static bool DenyHotLift(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack? content,
    int units,
    int slag
  ) {
    if (
      !IsRuined(content, units, slag)
      || !MoltenMoldSpill.IsLiquidContent(world, content, units)
    )
      return false;
    (byPlayer as IServerPlayer)?.SendIngameError(RuinedHotError);
    return true;
  }

  /// <summary>The bits of the metal and the lumps of the slag a ruined cast breaks into, 5 u each.</summary>
  internal static List<ItemStack> Scrap(
    IWorldAccessor world,
    ItemStack? content,
    int units,
    int slag
  ) {
    var stacks = new List<ItemStack>();
    if (content?.Collectible == null || units <= 0)
      return stacks;
    var code = content.Collectible.Code;
    float temperature = MoltenMetal.GetTemperature(world, content);
    void Add(AssetLocation metal, int amount) {
      if (
        amount > 0
        && MoltenChisel.BuildRecovery(
          world,
          metal,
          temperature,
          amount,
          ScrapUnits,
          slagFallback: true
        )
          is { } stack
      )
        stacks.Add(stack);
    }
    Add(code, units);
    Add(MetalRegistry.MoltenItemOf("slag"), slag);
    return stacks;
  }

  /// <summary>Hands <paramref name="stacks"/> to the player, dropping at <paramref name="dropPos"/> what the
  /// inventory cannot hold.</summary>
  internal static void Give(
    IWorldAccessor world,
    IPlayer byPlayer,
    List<ItemStack> stacks,
    Vec3d dropPos
  ) {
    foreach (ItemStack stack in stacks)
      world.GiveOrDrop(byPlayer, stack, dropPos);
  }

  /// <summary>Lets a ruined cast go where its mold is broken: liquid puddles at <paramref name="pos"/> by the
  /// spill rule, set drops as <see cref="Scrap"/>.</summary>
  /// <param name="startedByUid">The breaking player, whose a fire is; empty for nobody.</param>
  internal static void Release(
    IWorldAccessor world,
    BlockPos pos,
    ItemStack? content,
    int units,
    int slag,
    string startedByUid
  ) {
    if (content?.Collectible == null || units <= 0)
      return;
    if (MoltenMoldSpill.IsLiquidContent(world, content, units)) {
      float temperature = MoltenMetal.GetTemperature(world, content);
      MoltenSpill.Land(
        world,
        pos,
        content.Collectible.Code.ToString(),
        temperature,
        units,
        startedByUid
      );
      if (slag > 0)
        MoltenSpill.Land(world, pos, SlagCode, temperature, slag, startedByUid);
      return;
    }
    foreach (ItemStack stack in Scrap(world, content, units, slag))
      world.SpawnItemEntity(stack, pos.ToVec3d().Add(0.5, 0.5, 0.5));
  }
}

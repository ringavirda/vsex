using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace ExpandedLib.Assembling;

/// <summary>Stops the vanilla placement path from setting an opted-in block in survival, and sets its first candidate in creative.</summary>
internal static class HandAssemblyGate {
  /// <summary>Refuses a survival placement of an opted-in block outside the assembly handler. The player is told which tool the block needs only when the off hand does not hold it and hand assembly offers a placement at the aim that no padlock or network refuses; otherwise the refusal says nothing.</summary>
  /// <param name="world">The world the block would be placed in.</param>
  /// <param name="player">The placing player.</param>
  /// <param name="itemstack">The held stack; a stack of a block with no <c>handAssembly</c> attribute is not refused.</param>
  /// <param name="selection">The aim, or the cell the game would place in, marked <see cref="BlockSelection.DidOffset"/>.</param>
  /// <param name="failureCode">Set to <c>__ignore__</c> on a refusal, so the game adds no line of its own.</param>
  /// <returns>True when the placement is refused.</returns>
  public static bool Refuses(
    IWorldAccessor world,
    IPlayer player,
    ItemStack itemstack,
    BlockSelection selection,
    ref string failureCode
  ) {
    if (
      itemstack.Block is not { } block
      || HandAssemblySpec.Of(block) is not { } spec
      || IsCreative(player)
    )
      return false;

    failureCode = "__ignore__";
    if (
      HandAssemblyServer.HoldsTool(player.Entity.LeftHandItemSlot, spec.Tool)
      || !Lays(world, player, block, selection)
    )
      return true;

    string code = HandAssemblyServer.NeedsTool;
    string? langCode = HandAssemblyServer.LanguageOf(player);
    string message = HandAssemblyServer.Line(
      langCode,
      code,
      HandAssemblyServer.ToolNoun(world, spec.Tool, langCode)
    );
    if (player is IServerPlayer serverPlayer)
      serverPlayer.SendIngameError(code, message);
    else if (world.Api is ICoreClientAPI capi)
      capi.TriggerIngameError(block, code, message);
    return true;
  }

  private static bool Lays(
    IWorldAccessor world,
    IPlayer player,
    Block part,
    BlockSelection selection
  ) {
    BlockPos cell = HandAssemblyTarget
      .Resolve(world.BlockAccessor, selection, part)
      .Cell;
    // The game hands over the cell itself; a further offset means that cell is taken.
    if (selection.DidOffset && !cell.Equals(selection.Position))
      return false;
    return HandAssemblyCandidates
      .Of(world, player, part, selection)
      .Any(c =>
        HandAssemblyServer.BarsJoined(world, player, cell, c) == null
        && HandAssemblyServer.BarsMember(world, cell, c) == null
      );
  }

  /// <summary>In creative, places the first candidate of the aim, fixed, with no fastener recorded.</summary>
  /// <param name="world">The world placed in.</param>
  /// <param name="player">The placing player.</param>
  /// <param name="itemstack">The held stack.</param>
  /// <param name="selection">The aim.</param>
  /// <param name="failureCode">Set to <c>exlib-handassembly-notoffered</c> when the aim offers no placement.</param>
  /// <param name="result">Whether the block was placed; meaningful only when this returns true.</param>
  /// <returns>True when the gate decided the placement (creative and an opted-in block), false when the caller places as it always did.</returns>
  public static bool PlacesFirst(
    IWorldAccessor world,
    IPlayer player,
    ItemStack itemstack,
    BlockSelection selection,
    ref string failureCode,
    out bool result
  ) {
    result = false;
    if (
      itemstack.Block is not { } block
      || HandAssemblySpec.Of(block) == null
      || !IsCreative(player)
    )
      return false;

    // A client's placing is a press the control left to the game.
    if (world.Side == EnumAppSide.Client)
      failureCode = "__ignore__";
    else
      result = HandAssemblyServer.PlaceFirst(
        world,
        player,
        block,
        itemstack,
        selection,
        ref failureCode
      );
    return true;
  }

  internal static bool IsCreative(IPlayer player) =>
    player.WorldData.CurrentGameMode == EnumGameMode.Creative;
}

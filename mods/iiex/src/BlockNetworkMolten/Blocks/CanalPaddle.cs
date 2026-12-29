using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockNetworkMolten.Blocks;

/// <summary>The puddler's paddle on a level canal cell or a start: a press pushes the liquid in the struck
/// cell into the next cell the player faces, and holding the button strokes again every
/// <see cref="StrokeSeconds"/> on the cell then looked at.</summary>
internal static class CanalPaddle {
  /// <summary>Seconds between two strokes of one held press.</summary>
  public const float StrokeSeconds = 0.5f;

  /// <summary>Milliseconds the swing animation runs.</summary>
  internal const int SwingMs = 400;

  internal const string SwingAnimation =
    PuddlingToolItemDefinitions.HitAnimation;

  private static readonly Dictionary<string, int> _strokes = [];

  private static ItemStack[]? _paddleStacks;

  public static bool IsHeldBy(IPlayer byPlayer) =>
    byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible?.Code
      is { } code
    && code.Path == PuddlingToolItemDefinitions.PaddleCode;

  private static bool Claims(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos
  ) =>
    IsHeldBy(byPlayer)
    && world.BlockAccessor.GetBlock(pos)
      is BlockMoltenCanal { TakesPaddle: true }
    && world.Claims.TryAccess(byPlayer, pos, EnumBlockAccessFlags.BuildOrBreak);

  /// <summary>Claims the click while the struck cell holds liquid, or holds set metal, which the server
  /// answers with an error; an empty cell is not claimed. The server makes the first stroke at once.</summary>
  public static bool Start(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (
      !Claims(world, byPlayer, blockSel.Position)
      || world.BlockAccessor.GetBlockEntity(blockSel.Position)
        is not BlockEntityMoltenCanal { IsCellEmpty: false } be
    )
      return false;
    if (world.Side != EnumAppSide.Server)
      return true;
    _strokes[byPlayer.PlayerUID] = 0;
    if (be.Solidified)
      (byPlayer as IServerPlayer)?.SendIngameError("iiex-paddle-struckset");
    else
      Stroke(world, byPlayer, blockSel.Position);
    return true;
  }

  /// <summary>Whether the hold goes on, always; on the server, every <see cref="StrokeSeconds"/> of the hold
  /// strokes the cell looked at.</summary>
  public static bool Step(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (world.Side != EnumAppSide.Server)
      return true;
    int due = (int)(secondsUsed / StrokeSeconds);
    if (due > _strokes.GetValueOrDefault(byPlayer.PlayerUID))
      Stroke(world, byPlayer, blockSel.Position);
    _strokes[byPlayer.PlayerUID] = due;
    return true;
  }

  /// <summary>Ends the hold.</summary>
  public static void Stop(IPlayer byPlayer) =>
    _strokes.Remove(byPlayer.PlayerUID);

  /// <summary>One stroke toward the player's horizontal facing: on a push the player swings and the
  /// metal sounds; a refusal is sent to the player, and nothing swings. A cell without liquid is ignored.
  /// A padlock against the player on the struck cell or the canal cell ahead refuses the stroke.</summary>
  private static void Stroke(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos
  ) {
    if (
      !Claims(world, byPlayer, pos)
      || world.BlockAccessor.GetBlockEntity(pos)
        is not BlockEntityMoltenCanal { HasMoltenMetal: true } be
    )
      return;

    BlockFacing face = BlockFacing.HorizontalFromYaw(byPlayer.Entity.Pos.Yaw);
    BlockPos ahead = pos.AddCopy(face);
    if (
      Locked(world, byPlayer, pos)
      || (
        world.BlockAccessor.GetBlockEntity(ahead) is BlockEntityMoltenCanal
        && Locked(world, byPlayer, ahead)
      )
    ) {
      (byPlayer as IServerPlayer)?.SendIngameError("iiex-paddle-locked");
      return;
    }
    PaddleOutcome outcome = be.PushOn(face);
    if (outcome != PaddleOutcome.Pushed) {
      (byPlayer as IServerPlayer)?.SendIngameError(ErrorOf(outcome));
      return;
    }
    ExSounds.PlayAt(world, pos, ExSounds.PourMetal);
    Swing(world, byPlayer);
  }

  private static bool Locked(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos
  ) =>
    BlockLock.Refuses(world, byPlayer, new BlockSelection { Position = pos });

  private static void Swing(IWorldAccessor world, IPlayer byPlayer) {
    EntityPlayer? entity = byPlayer.Entity;
    if (entity == null)
      return;
    entity.AnimManager?.StartAnimation(SwingAnimation);
    world.RegisterCallback(
      _ => entity.AnimManager?.StopAnimation(SwingAnimation),
      SwingMs
    );
    if (byPlayer is IServerPlayer player)
      world.Api.ModLoader.GetModSystem<PaddleSwingSystem>()?.Send(player);
  }

  /// <summary>The paddle hint of a cell holding liquid; empty otherwise.</summary>
  public static WorldInteraction[] Help(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityMoltenCanal { HasMoltenMetal: true }
    && world.BlockAccessor.GetBlock(pos)
      is BlockMoltenCanal { TakesPaddle: true }
      ?
      [
        new WorldInteraction
        {
          ActionLangCode = "iiex:blockhelp-canal-paddle",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = PaddleStacks(world),
        },
      ]
      : [];

  private static ItemStack[]? PaddleStacks(IWorldAccessor world) {
    Item? paddle = world.GetItem(
      new AssetLocation("iiex", PuddlingToolItemDefinitions.PaddleCode)
    );
    return paddle == null ? null : _paddleStacks ??= [new ItemStack(paddle)];
  }

  /// <summary>The in-game error code of a refused stroke.</summary>
  public static string ErrorOf(PaddleOutcome outcome) =>
    outcome switch {
      PaddleOutcome.Set => "iiex-paddle-struckset",
      PaddleOutcome.NoJoint => "iiex-paddle-nojoint",
      PaddleOutcome.Plated => "iiex-paddle-plated",
      PaddleOutcome.NoTarget => "iiex-paddle-notarget",
      PaddleOutcome.SetAhead => "iiex-paddle-setahead",
      PaddleOutcome.SlagAhead => "iiex-paddle-slagahead",
      PaddleOutcome.MetalAhead => "iiex-paddle-metalahead",
      PaddleOutcome.Uphill => "iiex-paddle-uphill",
      _ => "iiex-paddle-full",
    };
}

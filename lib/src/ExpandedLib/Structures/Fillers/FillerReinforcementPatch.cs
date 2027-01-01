using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Structures;

/// <summary>Turns every read and write of a reinforcement at any cell of a structure to the one cell that answers for
/// it, the principal's, so one record guards the whole structure whichever cell is reinforced, struck or asked
/// about.</summary>
/// <remarks>Records an older exlib left on filler cells are moved to the principal on the server, the first time any cell
/// is asked about with every chunk of the structure loaded. Their strengths add up under the principal's own record, or
/// under their owner when it has none. Filler records of several owners with none at the principal stay where they are,
/// and the strongest answers.</remarks>
[HarmonyPatch]
internal static class FillerReinforcementPatch {
  private const string RecordsKey = "reinforcements";

  private static readonly MethodInfo? Read = AccessTools.Method(
    typeof(ModSystemBlockReinforcement),
    "getOrCreateReinforcmentsAt"
  );

  private static readonly MethodInfo? Save = AccessTools.Method(
    typeof(ModSystemBlockReinforcement),
    "SaveReinforcments"
  );

  // ClearReinforcement is left out: it wipes the cell a block is placed in.
  private static IEnumerable<MethodBase> TargetMethods() =>
    new[]
    {
      nameof(ModSystemBlockReinforcement.TryRemoveReinforcement),
      nameof(ModSystemBlockReinforcement.IsReinforced),
      nameof(ModSystemBlockReinforcement.IsLockedForInteract),
      nameof(ModSystemBlockReinforcement.TryLock),
      nameof(ModSystemBlockReinforcement.GetReinforcment),
      nameof(ModSystemBlockReinforcement.ConsumeStrength),
      nameof(ModSystemBlockReinforcement.StrengthenBlock),
    }.Select(name =>
      AccessTools.Method(typeof(ModSystemBlockReinforcement), name)
    );

  [HarmonyPrefix]
  private static void ToRecord(
    ModSystemBlockReinforcement __instance,
    ICoreAPI ___api,
    ref BlockPos pos
  ) {
    if (___api?.World is { } world && pos != null)
      pos = RecordCell(__instance, world, PrincipalOf(world, pos));
  }

  /// <summary>The principal's cell for a filler cell with one; <paramref name="pos"/> itself for any other.</summary>
  internal static BlockPos PrincipalOf(IWorldAccessor world, BlockPos pos) =>
    world.BlockAccessor.GetBlock(pos) is BlockStructureFiller filler
    && filler.TryGetPrincipal(world, pos, out BlockPos principal, out _)
      ? principal
      : pos;

  private static BlockPos RecordCell(
    ModSystemBlockReinforcement system,
    IWorldAccessor world,
    BlockPos principal
  ) {
    if (
      Read == null
      || Save == null
      || world.BlockAccessor.GetBlock(principal) is not IFillerHost host
    )
      return principal;
    var chunks =
      new Dictionary<
        (int, int, int),
        (BlockPos At, Dictionary<int, BlockReinforcement> Records)
      >();
    bool allLoaded = true;
    Dictionary<int, BlockReinforcement>? RecordsAt(BlockPos at) {
      const int size = GlobalConstants.ChunkSize;
      (int, int, int) key = (at.X / size, at.InternalY / size, at.Z / size);
      if (chunks.TryGetValue(key, out var known))
        return known.Records;
      if (
        Read.Invoke(system, [at])
        is not Dictionary<int, BlockReinforcement> records
      ) {
        allLoaded = false;
        return null;
      }
      chunks[key] = (at, records);
      return records;
    }

    BlockReinforcement? own = RecordsAt(principal)
      ?.GetValueOrDefault(IndexOf(principal));
    var strays = new List<(BlockPos At, BlockReinforcement Record)>();
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        host,
        principal,
        host.StructureAngle
      )
    )
      if (
        !cell.Pos.Equals(principal)
        && RecordsAt(cell.Pos) is { } records
        && records.TryGetValue(IndexOf(cell.Pos), out var stray)
        && PrincipalOf(world, cell.Pos).Equals(principal)
      )
        strays.Add((cell.Pos, stray));
    if (strays.Count == 0)
      return principal;

    var (strongestAt, strongest) = strays.MaxBy(s => s.Record.Strength);
    bool oneOwner = strays.All(s =>
      s.Record.PlayerUID == strongest.PlayerUID
      && s.Record.GroupUid == strongest.GroupUid
    );
    if (
      world.Side != EnumAppSide.Server
      || !allLoaded
      || (own == null && !oneOwner)
    )
      return own == null ? strongestAt : principal;

    BlockReinforcement kept = own ?? strongest;
    kept.Strength = (own?.Strength ?? 0) + strays.Sum(s => s.Record.Strength);
    if (!kept.Locked && strays.Find(s => s.Record.Locked).Record is { } locked) {
      kept.Locked = true;
      kept.LockedByItemCode = locked.LockedByItemCode;
    }
    foreach (var (at, _) in strays)
      RecordsAt(at)!.Remove(IndexOf(at));
    RecordsAt(principal)![IndexOf(principal)] = kept;
    foreach (var (at, records) in chunks.Values)
      Save.Invoke(system, [records, at]);
    return principal;
  }

  // The key the game's records of a chunk have.
  private static int IndexOf(BlockPos pos) {
    const int size = GlobalConstants.ChunkSize;
    return (pos.Y % size << 16) | (pos.Z % size << 8) | (pos.X % size);
  }
}

/// <summary>One blast takes a structure's strength once, however many of its cells it reaches, and a structure that had
/// strength when the blast first reached it stands through the rest of that blast.</summary>
[HarmonyPatch(typeof(BlockBehaviorReinforcable))]
internal static class FillerBlastPatch {
  // By the centre the game hands every cell of one blast, the cells reached of each structure that held.
  private static readonly ConditionalWeakTable<
    BlockPos,
    Dictionary<BlockPos, HashSet<BlockPos>>
  > _held = new();

  [HarmonyPrefix]
  [HarmonyPatch(nameof(BlockBehaviorReinforcable.OnBlockExploded))]
  private static bool OncePerStructure(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    ref EnumHandling handling
  ) {
    BlockPos principal = FillerReinforcementPatch.PrincipalOf(world, pos);
    if (
      explosionCenter == null
      || world.BlockAccessor.GetBlock(principal) is not IFillerHost
    )
      return true;
    var held = _held.GetOrCreateValue(explosionCenter);
    // A blast reaches a cell once: the same cell again is a new blast from the same centre.
    if (held.TryGetValue(principal, out var reached) && reached.Add(pos.Copy())) {
      handling = EnumHandling.PreventDefault;
      return false;
    }
    held.Remove(principal);
    if (
      world
        .Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>()
        ?.GetReinforcment(principal) is { Strength: > 0 }
    )
      held[principal.Copy()] = [pos.Copy()];
    return true;
  }
}

/// <summary>A padlock used on a filler cell locks the principal: the game asks the clicked block itself whether it can be
/// locked.</summary>
[HarmonyPatch(typeof(ItemPadlock))]
internal static class FillerPadlockPatch {
  [HarmonyPrefix]
  [HarmonyPatch(nameof(ItemPadlock.OnHeldInteractStart))]
  private static void ToPrincipal(
    EntityAgent byEntity,
    ref BlockSelection? blockSel
  ) {
    if (blockSel?.Position == null)
      return;
    BlockPos principal = FillerReinforcementPatch.PrincipalOf(
      byEntity.World,
      blockSel.Position
    );
    if (principal.Equals(blockSel.Position))
      return;
    blockSel = blockSel.Clone();
    blockSel.Position = principal.Copy();
  }
}

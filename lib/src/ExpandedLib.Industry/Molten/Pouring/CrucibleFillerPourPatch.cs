using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using ExpandedLib.Structures;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Molten;

/// <summary>Lets <see cref="BlockSmeltedContainer"/> pour on any cell of a multi-cell sink: its lookups of a sink at
/// the aimed cell also reach the principal of a structure filler.</summary>
/// <remarks>The ladle goes through <see cref="MoltenSinks"/>, which finds no sink on a filler's own block entity, so
/// neither path offsets a hit twice.</remarks>
[HarmonyPatch]
internal static class CrucibleFillerPourPatch {
  private static IEnumerable<MethodBase> TargetMethods() =>
    [
      AccessTools.Method(
        typeof(BlockSmeltedContainer),
        nameof(BlockSmeltedContainer.OnHeldInteractStart)
      ),
      AccessTools.Method(
        typeof(BlockSmeltedContainer),
        nameof(BlockSmeltedContainer.OnHeldInteractStep)
      ),
      AccessTools.Method(
        typeof(BlockSmeltedContainer),
        nameof(BlockSmeltedContainer.OnHeldInteractStop)
      ),
    ];

  // Each target casts the block entity at the aimed cell to the sink interface. The lookup before the cast stays as it
  // is, for other mods patch the call itself; a cast that gives null asks for the principal of a filler.
  [HarmonyTranspiler]
  private static IEnumerable<CodeInstruction> Transpiler(
    IEnumerable<CodeInstruction> instructions,
    MethodBase __originalMethod
  ) {
    MethodInfo orPrincipal = AccessTools.Method(
      typeof(CrucibleFillerPourPatch),
      nameof(OrPrincipal)
    );
    int Argument(Type type) =>
      1
      + Array.FindIndex(
        __originalMethod.GetParameters(),
        p => p.ParameterType == type
      );
    foreach (CodeInstruction instruction in instructions) {
      yield return instruction;
      if (
        instruction.opcode != OpCodes.Isinst
        || !Equals(instruction.operand, typeof(ILiquidMetalSink))
      )
        continue;
      yield return CodeInstruction.LoadArgument(Argument(typeof(EntityAgent)));
      yield return CodeInstruction.LoadArgument(
        Argument(typeof(BlockSelection))
      );
      yield return new CodeInstruction(OpCodes.Call, orPrincipal);
    }
  }

  private static ILiquidMetalSink? OrPrincipal(
    ILiquidMetalSink? aimed,
    EntityAgent byEntity,
    BlockSelection blockSel
  ) {
    if (aimed != null)
      return aimed;
    BlockPos pos = blockSel.Position;
    ILiquidMetalSink? sink = SinkAt(
      byEntity.World.BlockAccessor,
      pos,
      out BlockPos at
    );
    return sink == null || at == pos
      ? sink
      : new FillerSink(
        sink,
        new Vec3i(pos.X - at.X, pos.Y - at.Y, pos.Z - at.Z)
      );
  }

  /// <summary>The sink a crucible aimed at a cell pours into: the cell's own block entity, or a structure filler's
  /// principal.</summary>
  /// <param name="blocks">The blocks the cell is among.</param>
  /// <param name="pos">The aimed cell.</param>
  /// <param name="at">Receives the sink's own cell; <paramref name="pos"/> itself when the cell is no filler's.</param>
  /// <returns>The sink, or null when the cell takes no pour.</returns>
  internal static ILiquidMetalSink? SinkAt(
    IBlockAccessor blocks,
    BlockPos pos,
    out BlockPos at
  ) {
    at = pos;
    BlockEntity? aimed = blocks.GetBlockEntity(pos);
    if (aimed is ILiquidMetalSink own)
      return own;
    if (aimed is not BlockEntityStructureFiller { Principal: { } principal })
      return null;
    at = principal;
    return blocks.GetBlockEntity(principal) as ILiquidMetalSink;
  }

  // The principal's sink as seen from a filler cell: a hit in that cell is offset into the principal's.
  private sealed class FillerSink(ILiquidMetalSink sink, Vec3i offset)
    : ILiquidMetalSink {
    public bool CanReceiveAny => sink.CanReceiveAny;

    public bool CanReceive(ItemStack metal) => sink.CanReceive(metal);

    public void BeginFill(Vec3d hitPosition) =>
      sink.BeginFill(hitPosition.AddCopy(offset.X, offset.Y, offset.Z));

    public void ReceiveLiquidMetal(
      ItemStack metal,
      ref int amount,
      float temperature
    ) => sink.ReceiveLiquidMetal(metal, ref amount, temperature);

    public void OnPourOver() => sink.OnPourOver();
  }
}

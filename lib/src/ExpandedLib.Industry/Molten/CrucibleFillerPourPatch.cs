using System.Collections.Generic;
using System.Linq;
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

  // Each target asks the block accessor for the aimed block entity and casts it to the sink interface; the lookup is
  // swapped, the cast left in place.
  [HarmonyTranspiler]
  private static IEnumerable<CodeInstruction> Transpiler(
    IEnumerable<CodeInstruction> instructions
  ) {
    // AccessTools reports the name ambiguous beside the generic overload.
    MethodInfo lookup = typeof(IBlockAccessor)
      .GetMethods()
      .Single(m =>
        m.Name == nameof(IBlockAccessor.GetBlockEntity)
        && !m.IsGenericMethodDefinition
      );
    var code = new List<CodeInstruction>(instructions);
    for (int i = 0; i + 1 < code.Count; i++) {
      if (
        !code[i].Calls(lookup)
        || code[i + 1].opcode != OpCodes.Isinst
        || !Equals(code[i + 1].operand, typeof(ILiquidMetalSink))
      )
        continue;
      code[i].opcode = OpCodes.Call;
      code[i].operand = AccessTools.Method(
        typeof(CrucibleFillerPourPatch),
        nameof(SinkFor)
      );
    }
    return code;
  }

  private static ILiquidMetalSink? SinkFor(IBlockAccessor blocks, BlockPos pos) {
    BlockEntity? at = blocks.GetBlockEntity(pos);
    if (at is ILiquidMetalSink own)
      return own;
    return
      at is BlockEntityStructureFiller { Principal: { } principal }
      && blocks.GetBlockEntity(principal) is ILiquidMetalSink sink
      ? new FillerSink(
        sink,
        new Vec3i(pos.X - principal.X, pos.Y - principal.Y, pos.Z - principal.Z)
      )
      : null;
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

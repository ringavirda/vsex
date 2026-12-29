using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace IronIndustryExpanded.Patches.Anvil;

/// <summary>Moves the anvil entity's work grid up to the cast anvil's face for a <see cref="BlockEntityCastAnvil"/>
/// only: its voxel boxes, and the strike that reads a voxel back from a box. Vanilla's anvils keep their 10.</summary>
[HarmonyPatch(typeof(BlockEntityAnvil))]
public static class CastAnvilEntityPatches {
  private static readonly MethodInfo FaceHeightOf = AccessTools.Method(
    typeof(CastAnvilEntityPatches),
    nameof(FaceHeight)
  );

  [HarmonyTranspiler]
  [HarmonyPatch("RegenMeshAndSelectionBoxes")]
  public static IEnumerable<CodeInstruction> RegenTranspiler(
    IEnumerable<CodeInstruction> code
  ) => Replace(code, OpCodes.Add);

  [HarmonyTranspiler]
  [HarmonyPatch("OnUseOver", typeof(IPlayer), typeof(int))]
  public static IEnumerable<CodeInstruction> UseOverTranspiler(
    IEnumerable<CodeInstruction> code
  ) => Replace(code, OpCodes.Sub);

  /// <summary>Takes the strike over when the selection box is one of a cast anvil's horn: the blow goes to the server
  /// as one packet and vanilla's voxel strike is skipped. Every other index runs vanilla's.</summary>
  [HarmonyPrefix]
  [HarmonyPatch("OnUseOver", typeof(IPlayer), typeof(int))]
  public static bool UseOverPrefix(
    BlockEntityAnvil __instance,
    int selectionBoxIndex
  ) {
    if (
      __instance is not BlockEntityCastAnvil anvil
      || !anvil.IsHornBox(selectionBoxIndex)
    )
      return true;
    anvil.SendBlow();
    return false;
  }

  /// <summary>The face height in voxels the anvil's work grid starts at.</summary>
  public static int FaceHeight(BlockEntityAnvil anvil) =>
    anvil is BlockEntityCastAnvil
      ? BlockCastAnvil.FaceHeight
      : BlockCastAnvil.VanillaFaceHeight;

  /// <summary>Replaces each vanilla face height of 10 that is added to or subtracted from a value, per
  /// <paramref name="arithmetic"/>, with a call to <see cref="FaceHeight"/> on the entity.</summary>
  public static IEnumerable<CodeInstruction> Replace(
    IEnumerable<CodeInstruction> code,
    OpCode arithmetic
  ) {
    List<CodeInstruction> list = [.. code];
    for (int i = 0; i < list.Count; i++) {
      bool face =
        list[i].LoadsConstant(BlockCastAnvil.VanillaFaceHeight)
        && i + 1 < list.Count
        && list[i + 1].opcode == arithmetic;
      if (!face) {
        yield return list[i];
        continue;
      }
      yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(list[i]);
      yield return new CodeInstruction(OpCodes.Call, FaceHeightOf);
    }
  }
}

/// <summary>Lifts the work mesh and the recipe outline of a cast anvil by <see cref="BlockCastAnvil.Raise"/>, by
/// swapping the renderer's two model-matrix translations for one that adds it when the renderer's anvil is a
/// <see cref="BlockEntityCastAnvil"/>.</summary>
[HarmonyPatch(typeof(AnvilWorkItemRenderer))]
public static class CastAnvilRendererPatches {
  private static readonly AccessTools.FieldRef<
    AnvilWorkItemRenderer,
    BlockEntityAnvil
  > Anvil = AccessTools.FieldRefAccess<AnvilWorkItemRenderer, BlockEntityAnvil>(
    "beAnvil"
  );

  private static readonly MethodInfo Translate = AccessTools.Method(
    typeof(Matrixf),
    nameof(Matrixf.Translate),
    [typeof(double), typeof(double), typeof(double)]
  );

  private static readonly MethodInfo Raised = AccessTools.Method(
    typeof(CastAnvilRendererPatches),
    nameof(RaisedTranslate)
  );

  [HarmonyTranspiler]
  [HarmonyPatch("OnRenderFrame")]
  public static IEnumerable<CodeInstruction> FrameTranspiler(
    IEnumerable<CodeInstruction> code
  ) => Raise(code);

  [HarmonyTranspiler]
  [HarmonyPatch("RenderRecipeOutLine")]
  public static IEnumerable<CodeInstruction> OutlineTranspiler(
    IEnumerable<CodeInstruction> code
  ) => Raise(code);

  /// <summary>Replaces every <c>Matrixf.Translate(double, double, double)</c> call with
  /// <see cref="RaisedTranslate"/>, passing the renderer as its last argument.</summary>
  public static IEnumerable<CodeInstruction> Raise(
    IEnumerable<CodeInstruction> code
  ) {
    foreach (CodeInstruction instruction in code) {
      if (!instruction.Calls(Translate)) {
        yield return instruction;
        continue;
      }
      yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(
        instruction
      );
      yield return new CodeInstruction(OpCodes.Call, Raised);
    }
  }

  /// <summary>Translates <paramref name="matrix"/> by the given offset, <see cref="BlockCastAnvil.Raise"/> higher
  /// when <paramref name="renderer"/> draws a cast anvil.</summary>
  public static Matrixf RaisedTranslate(
    Matrixf matrix,
    double x,
    double y,
    double z,
    AnvilWorkItemRenderer renderer
  ) =>
    matrix.Translate(
      x,
      Anvil(renderer) is BlockEntityCastAnvil ? y + BlockCastAnvil.Raise : y,
      z
    );
}

/// <summary>Lifts a vanilla helve hammer's head over a cast anvil by <see cref="BlockCastAnvil.HelveLift"/>,
/// drawn only: the strikes are counted before the angle floors, so they are unchanged.</summary>
[HarmonyPatch(typeof(BEHelveHammer))]
public static class CastAnvilHelvePatch {
  private static readonly AccessTools.FieldRef<
    BEHelveHammer,
    BlockEntityAnvil
  > Target = AccessTools.FieldRefAccess<BEHelveHammer, BlockEntityAnvil>(
    "targetAnvil"
  );

  [HarmonyPostfix]
  [HarmonyPatch(nameof(BEHelveHammer.Angle), MethodType.Getter)]
  public static void AnglePostfix(BEHelveHammer __instance, ref float __result) {
    if (Target(__instance) is BlockEntityCastAnvil)
      __result += BlockCastAnvil.HelveLift;
  }
}

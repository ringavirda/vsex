using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using IronIndustryExpanded.Patches.Anvil;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The patches that move vanilla's anvil work to the cast anvil's face: what each rewrites in the
/// vanilla method, and what each helper answers for a cast anvil and for vanilla's.</summary>
public class CastAnvilPatchTests {
  private static readonly BindingFlags Any =
    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

  private static MethodBase Method(string name, params System.Type[] args) =>
    typeof(BlockEntityAnvil).GetMethod(name, Any, null, args, null)!;

  private static List<CodeInstruction> Original(MethodBase method) =>
    PatchProcessor.GetOriginalInstructions(method);

  private static int Calls(IEnumerable<CodeInstruction> code, string name) =>
    code.Count(i => i.operand is MethodInfo m && m.Name == name);

  private static T Uninitialized<T>() =>
    (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

  // Fails when the regen transpiler is dropped (the 10 stays) or rewrites a constant other than the one added.
  [Fact]
  public void The_regen_patch_swaps_the_one_added_face_height_for_the_entitys() {
    MethodBase regen = Method("RegenMeshAndSelectionBoxes");
    List<CodeInstruction> before = Original(regen);

    List<CodeInstruction> after =
    [
      .. CastAnvilEntityPatches.RegenTranspiler(before),
    ];

    Assert.Equal(1, Calls(after, nameof(CastAnvilEntityPatches.FaceHeight)));
    Assert.Equal(before.Count + 1, after.Count);
    Assert.Equal(
      before.Count(i => i.LoadsConstant(10)) - 1,
      after.Count(i => i.LoadsConstant(10))
    );
  }

  // Fails when the strike transpiler is dropped, so a strike reads its voxel two layers up.
  [Fact]
  public void The_strike_patch_swaps_the_one_subtracted_face_height_for_the_entitys() {
    MethodBase useOver = Method("OnUseOver", typeof(IPlayer), typeof(int));
    List<CodeInstruction> before = Original(useOver);

    List<CodeInstruction> after =
    [
      .. CastAnvilEntityPatches.UseOverTranspiler(before),
    ];

    Assert.Equal(1, Calls(after, nameof(CastAnvilEntityPatches.FaceHeight)));
    Assert.Equal(
      before.Count(i => i.LoadsConstant(10)) - 1,
      after.Count(i => i.LoadsConstant(10))
    );
  }

  // Fails when the helper answers 12 for vanilla's anvil, or 10 for a cast anvil.
  [Fact]
  public void The_face_height_is_the_cast_anvils_for_it_and_vanillas_for_vanilla() {
    Assert.Equal(
      BlockCastAnvil.FaceHeight,
      CastAnvilEntityPatches.FaceHeight(new BlockEntityCastAnvil())
    );
    Assert.Equal(
      BlockCastAnvil.VanillaFaceHeight,
      CastAnvilEntityPatches.FaceHeight(new BlockEntityAnvil())
    );
  }

  // Fails when the constructor stops lifting the particles' base, or lifts vanilla's.
  [Fact]
  public void Sparks_start_at_the_face_of_each_anvil() {
    FieldInfo field = typeof(BlockEntityAnvil).GetField("voxYOff", Any)!;

    Assert.Equal(
      BlockCastAnvil.FaceHeight / 16f,
      (float)field.GetValue(new BlockEntityCastAnvil())!
    );
    Assert.Equal(
      BlockCastAnvil.VanillaFaceHeight / 16f,
      (float)field.GetValue(new BlockEntityAnvil())!
    );
  }

  // Fails when a translation is left unswapped in either method, or a label on it is lost.
  [Theory]
  [InlineData("OnRenderFrame")]
  [InlineData("RenderRecipeOutLine")]
  public void Each_renderer_translation_becomes_the_raised_one(string name) {
    MethodBase method = typeof(AnvilWorkItemRenderer).GetMethod(name, Any)!;
    List<CodeInstruction> before = Original(method);
    int translations = Calls(before, nameof(Matrixf.Translate));

    List<CodeInstruction> after = [.. CastAnvilRendererPatches.Raise(before)];

    Assert.Equal(1, translations);
    Assert.Equal(0, Calls(after, nameof(Matrixf.Translate)));
    Assert.Equal(
      translations,
      Calls(after, nameof(CastAnvilRendererPatches.RaisedTranslate))
    );
    Assert.Equal(
      before.SelectMany(i => i.labels).Count(),
      after.SelectMany(i => i.labels).Count()
    );
    CodeInstruction call = after.First(i =>
      i.operand is MethodInfo m
      && m.Name == nameof(CastAnvilRendererPatches.RaisedTranslate)
    );
    Assert.Equal(OpCodes.Ldarg_0, after[after.IndexOf(call) - 1].opcode);
  }

  // Fails when the raise is applied to vanilla's renderer, or not applied to a cast anvil's.
  [Fact]
  public void The_raised_translation_adds_the_rise_for_a_cast_anvil_only() {
    double Y(BlockEntityAnvil anvil) {
      var renderer = Uninitialized<AnvilWorkItemRenderer>();
      typeof(AnvilWorkItemRenderer)
        .GetField("beAnvil", Any)!
        .SetValue(renderer, anvil);
      var matrix = new Matrixf();
      CastAnvilRendererPatches.RaisedTranslate(
        matrix.Identity(),
        1,
        2,
        3,
        renderer
      );
      return matrix.Values[13];
    }

    Assert.Equal(2, Y(new BlockEntityAnvil()), 4);
    Assert.Equal(2 + BlockCastAnvil.Raise, Y(new BlockEntityCastAnvil()), 4);
  }

  // Fails when the helve's lift is applied to vanilla's anvil or not to a cast anvil.
  [Fact]
  public void The_helve_head_lifts_over_a_cast_anvil_only() {
    float Angle(BlockEntityAnvil? anvil) {
      var hammer = Uninitialized<BEHelveHammer>();
      typeof(BEHelveHammer)
        .GetField("targetAnvil", Any)!
        .SetValue(hammer, anvil);
      float result = 0.25f;
      CastAnvilHelvePatch.AnglePostfix(hammer, ref result);
      return result;
    }

    Assert.Equal(0.25f, Angle(new BlockEntityAnvil()), 5);
    Assert.Equal(0.25f, Angle(null), 5);
    Assert.Equal(
      0.25f + BlockCastAnvil.HelveLift,
      Angle(new BlockEntityCastAnvil()),
      5
    );
    Assert.True(BlockCastAnvil.HelveLift > 0);
  }
}

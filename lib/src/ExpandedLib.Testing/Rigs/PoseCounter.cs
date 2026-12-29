using System;
using System.Collections.Generic;
using System.Numerics;
using ExpandedLib.Motion;
using HarmonyLib;

namespace ExpandedLib.Testing;

// Counts the poses ShapeMotion computes on the calling thread, those of a sweep among them, from the first use of this
// class in the process.
internal static class PoseCounter {
  [ThreadStatic]
  private static long _poses;

  static PoseCounter() {
    var harmony = new Harmony("exlib.testing.posecounter");
    harmony.Patch(
      AccessTools.Method(
        typeof(ShapeMotion),
        nameof(ShapeMotion.Pose),
        [
          typeof(IReadOnlyList<MotionClip>),
          typeof(IReadOnlyList<MotionOffset>),
          typeof(string),
        ]
      ),
      prefix: new HarmonyMethod(typeof(PoseCounter), nameof(Posing))
    );
    harmony.Patch(
      AccessTools.Method(typeof(ShapeMotion), "Own"),
      postfix: new HarmonyMethod(typeof(PoseCounter), nameof(Swept))
    );
  }

  internal static long Count => _poses;

  private static void Posing() => _poses++;

  private static void Swept(Matrix4x4? __result) {
    if (__result != null)
      _poses++;
  }
}

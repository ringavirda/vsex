using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Sets a placed ladle or support to its last construction stage and reads the stage it stands at.</summary>
internal static class LadleBuild {
  private static ExRightClickConstruction Construction(BlockEntity be) =>
    (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        be.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;

  /// <summary>Marks every stage of <paramref name="be"/> built.</summary>
  public static void Finish(BlockEntity be) {
    ExRightClickConstruction c = Construction(be);
    c.CurrentCompletedStage = c.Stages.Length - 1;
  }

  /// <summary>Marks the stages up to <paramref name="stage"/> of <paramref name="be"/> built.</summary>
  public static void To(BlockEntity be, int stage) =>
    Construction(be).CurrentCompletedStage = stage;

  /// <summary>The index of the last stage built on <paramref name="be"/>.</summary>
  public static int Stage(BlockEntity be) =>
    Construction(be).CurrentCompletedStage;
}

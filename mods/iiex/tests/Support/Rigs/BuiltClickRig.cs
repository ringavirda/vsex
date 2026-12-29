using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Tests;

/// <summary>Stands a finished machine's real construction behaviour and the block behaviour that carries a click to
/// it, in place of <see cref="RccFake"/>, which passes every click.</summary>
internal static class BuiltClickRig {
  /// <summary>Replaces <paramref name="be"/>'s construction with a finished real one of
  /// <paramref name="stages"/> stages.</summary>
  /// <returns>Disposing it puts back the behaviors <paramref name="block"/> had: the block is shared by the
  /// world.</returns>
  public static System.IDisposable Stand(
    BlockEntity be,
    Block block,
    int stages
  ) {
    var rcc = new ExRightClickConstructable(be);
    ReflectionHelpers.SetField(
      rcc,
      "rcc",
      new ExRightClickConstruction {
        Stages = RccFake.Stages(block, stages),
        CurrentCompletedStage = stages - 1,
      }
    );
    be.Behaviors.RemoveAll(b => b is ExRightClickConstructable);
    be.Behaviors.Add(rcc);
    var restore = new Restore(
      block,
      block.BlockBehaviors,
      block.CollectibleBehaviors
    );
    var click = new BlockBehaviorBlockEntityInteract(block);
    block.BlockBehaviors = [click];
    block.CollectibleBehaviors = [click];
    return restore;
  }

  private sealed class Restore(
    Block block,
    BlockBehavior[] behaviors,
    CollectibleBehavior[] collectible
  ) : System.IDisposable {
    public void Dispose() {
      block.BlockBehaviors = behaviors;
      block.CollectibleBehaviors = collectible;
    }
  }
}

using Vintagestory.API.Common;

namespace IronIndustryExpanded.Tests;

/// <summary>Gives a hand-configured block the construction its definition declares: an entity of it reads unbuilt
/// until a construction behaviour is planted.</summary>
internal static class DeclaredConstruction {
  public static void On(Block block) =>
    block.BlockEntityBehaviors = [
      new BlockEntityBehaviorType { Name = "ExRightClickConstructable" },
    ];
}

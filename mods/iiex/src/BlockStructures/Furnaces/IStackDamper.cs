namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>The damper on a furnace's stack.</summary>
public interface IStackDamper {
  /// <summary>Whether the damper stands open, letting the stack pull.</summary>
  bool IsOpen { get; }
}

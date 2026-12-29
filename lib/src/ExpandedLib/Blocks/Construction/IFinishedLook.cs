namespace ExpandedLib.Blocks;

/// <summary>A block whose standing look is only some elements of its shape: one with construction stages whose
/// finished look is not what its stages add, such as a hearth whose stages leave a part to be drawn by what was paid,
/// or one without stages whose shape holds every state of its ends, such as a shaft. The see-through preview of such a
/// block draws these elements.</summary>
public interface IFinishedLook {
  /// <summary>The element selectors of the block with every stage built if it has any, nothing in it and nothing added to it since,
  /// such as a lining or a band, as <c>CompositeShape.SelectiveElements</c> takes them.</summary>
  string[] FinishedElements { get; }
}

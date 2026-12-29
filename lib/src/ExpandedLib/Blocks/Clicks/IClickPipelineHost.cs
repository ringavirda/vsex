namespace ExpandedLib.Blocks;

/// <summary>A block whose right-clicks, on its own cell and on its footprint, are answered by one
/// <see cref="ClickPipeline"/>.</summary>
/// <remarks>A filler hands its click to the pipeline, and a <see cref="Structures.BlockFilledMegastructure"/> does
/// the same with one on its own cell; any other block calls <see cref="ClickPipeline.Run"/> from its
/// <c>OnBlockInteractStart</c>. A host that is also a <see cref="Structures.IFillerInteractionTarget"/> keeps that
/// interface's other members and leaves its <c>OnFillerInteractStart</c> to the default, which runs the pipeline.
/// Once every stage but an optional one or one past <see cref="ClickPipeline.WorksFrom"/> is built, the block's
/// <see cref="ExRightClickConstructable"/> takes no click outside
/// <see cref="ClickPipeline.Construct"/>.</remarks>
public interface IClickPipelineHost {
  /// <summary>The block's pipeline, one per block and the same on every call.</summary>
  ClickPipeline Clicks { get; }
}

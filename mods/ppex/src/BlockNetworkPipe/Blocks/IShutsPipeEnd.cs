namespace PipesAndPowerExpanded.BlockNetworkPipe.Blocks;

/// <summary>Marks a machine's block that shuts a pipe end on any of its faces, whether or not the face is
/// solid. A block that hosts fillers, and its fillers, do so without it.</summary>
public interface IShutsPipeEnd { }

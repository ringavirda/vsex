namespace ExpandedLib.Structures;

/// <summary>A block entity whose structure carries fittings mounted on its laid blocks that are no stage of any
/// part. A setup's <c>complete</c> calls it, on the harness and on a server, once the layout stands and every part
/// has its last stage; not when <c>to</c> stops short of it.</summary>
public interface IStructureFittings {
  /// <summary>Mounts every fitting the standing structure still lacks, as a player's clicks would; nothing is
  /// paid. Server side only. A block that is not there is not placed, and what is already fitted stays.</summary>
  void FitRemaining();
}

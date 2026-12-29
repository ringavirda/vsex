namespace ExpandedLib.Industry.MechanicalPower;

/// <summary>A machine whose "mpshaft" port on a footprint cell, a <see cref="BEBehaviorMpDrivePort"/>, couples only
/// while the machine says so. Implemented by the principal's block entity.</summary>
public interface IMpDriveHost {
  /// <summary>True while the port couples the main that meets it. Asked on every graph walk, on the client
  /// and the server; a change takes effect on a run when the host's <see cref="MpDriveJoin.Sync"/> runs.</summary>
  bool DriveOpen { get; }
}

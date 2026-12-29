namespace ExpandedLib.Events;

/// <summary>What a listener reads off a network that turns: implemented explicitly by a network type, so the
/// type's public surface does not change.</summary>
internal interface ITurningRun {
  /// <summary>The network's reference speed in rad/s, signed.</summary>
  float SpeedRadS { get; }

  /// <summary>The torque the network carries, in N*m, zero or more.</summary>
  float TorqueNm { get; }
}

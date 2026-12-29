namespace IronIndustryExpanded.BlockNetworkEnergy;

/// <summary>The mp-energy network's unit of load: one unit is 35 kW, 7,000 N m at 5 rad/s. A scale
/// that every load and drive converts at, not a tunable.</summary>
public static class NetworkUnit {
  /// <summary>Torque in N m that one network unit stands for.</summary>
  public const float TorqueNm = 7000f;

  /// <summary>Angle in rad/s the network turns at speed 1.</summary>
  public const float RadPerSecond = 5f;
}

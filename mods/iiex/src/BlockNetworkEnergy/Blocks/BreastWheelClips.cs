using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

namespace IronIndustryExpanded.BlockNetworkEnergy.Blocks;

/// <summary>The clips of the breast wheel: <see cref="TurnClip"/> is set each frame from the run's angle at
/// the port, and <see cref="SluiceClip"/> travels to the synced <see cref="SluiceKey"/> frame, the keyframe of the
/// sluice's notch.</summary>
public static class BreastWheelClips {
  /// <summary>The clip that turns the wheel, its rim gearing and the pinion with its coupling lip.</summary>
  public const string TurnClip = "turn";

  /// <summary>The clip that lowers the shuttle and turns the handwheel; one 30-frame clip from shut to full open.</summary>
  public const string SluiceClip = "sluice";

  /// <summary>The synced tree attribute that holds the wheel's turns a second.</summary>
  public const string WheelRevsKey = "wheelRevs";

  /// <summary>The synced tree attribute that holds the frame of the <see cref="SluiceClip"/> the sluice's notch
  /// stands at, one of <see cref="SluiceFrames"/>.</summary>
  public const string SluiceKey = "sluice";

  /// <summary>The keyframes of the <see cref="SluiceClip"/>, one for each notch from shut to full open.</summary>
  public static readonly int[] SluiceFrames = [0, 7, 15, 22, 29];
}

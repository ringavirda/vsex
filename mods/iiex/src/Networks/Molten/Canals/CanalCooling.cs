using ExpandedLib.Industry.Molten;

namespace IronIndustryExpanded.Networks.Molten.Canals;

/// <summary>
/// The cooling rate of metal in a canal cell (<see cref="MoltenCooling"/>): a lined channel 4 voxels wide, whose section a
/// cell's capacity fills at its full depth whatever it holds.
/// </summary>
public static class CanalCooling {
  /// <summary>Width, in voxels, of the channel in the canal shapes.</summary>
  public const float ChannelWidth = 4f;

  /// <summary>Length, in voxels, of one canal block's channel.</summary>
  public const float ChannelLength = 16f;

  /// <summary>Surface over volume (1 per voxel) of a canal block's channel at <c>IiexConfig.CanalDefaultUnitCapacity</c>:
  /// floor, metal line and the two wetted walls.</summary>
  public static float SurfaceOverVolume =>
    MoltenCooling.OpenVessel(
      IiexValues.CanalDefaultUnitCapacity,
      ChannelWidth * ChannelLength,
      2f * ChannelLength
    );

  /// <summary>Cooling rate ( deg C per game hour) of metal in a canal cell.</summary>
  public static float Rate => MoltenCooling.Rate(SurfaceOverVolume);
}

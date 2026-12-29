namespace ExpandedLib.Industry.Molten;

/// <summary>The temperature a <see cref="MoltenHold"/> takes when metal arrives in one that is not empty. An empty hold
/// takes the arriving temperature under each.</summary>
public enum ArrivalHeat {
  /// <summary>The mean by units of what stands, slag included, and what arrives: canal cells, hosted cells and
  /// ladles.</summary>
  Mean,

  /// <summary>The arriving temperature when the arriving code is the bottom layer's, else the mean: moulds.</summary>
  Incoming,
}

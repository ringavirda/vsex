namespace ExpandedLib.Industry.Molten;

/// <summary>What <see cref="MoltenHold.UpdateThermal"/> changed, for the owner to mark itself dirty by.</summary>
public enum MoltenThermalChange {
  /// <summary>Nothing.</summary>
  None,

  /// <summary>The temperature moved by 1 deg C or more.</summary>
  Temperature,

  /// <summary>The metal set, whether or not the temperature moved.</summary>
  Set,
}

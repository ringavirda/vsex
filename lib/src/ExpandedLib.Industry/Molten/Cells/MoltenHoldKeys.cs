namespace ExpandedLib.Industry.Molten;

/// <summary>The tree keys a <see cref="MoltenHold"/> is saved under. Each owner names its own; a changed name leaves
/// the metal in older saves unread.</summary>
/// <param name="Amount">Units of the bottom layer (int).</param>
/// <param name="Type">Molten-item code of the bottom layer (string).</param>
/// <param name="Temp">Temperature in deg C (float).</param>
/// <param name="Solid">Whether the metal has set (bool); null when the owner does not store it.</param>
/// <param name="Slag">Units of slag over the metal (int), absent at 0; null when the owner does not store it.</param>
/// <param name="Sound">Units that stood when slag first came (int), absent while no slag stands; null when the owner
/// does not store it.</param>
public readonly record struct MoltenHoldKeys(
  string Amount,
  string Type,
  string Temp,
  string? Solid = null,
  string? Slag = null,
  string? Sound = null
) {
  /// <summary>Key of the metal's own stack (itemstack, written even when null) for an owner that stores the stack in
  /// place of a code and a temperature; <see cref="Type"/> and <see cref="Temp"/> are then unused. Null for one that
  /// stores a code.</summary>
  public string? Stack { get; init; }

  /// <summary>The names of an owner that stores the metal's stack and its units.</summary>
  /// <param name="stack">The stack's key.</param>
  /// <param name="amount">Units of the bottom layer (int).</param>
  /// <param name="slag">Units of slag over the metal (int), absent at 0; null when the owner does not store it.</param>
  public static MoltenHoldKeys OfStack(
    string stack,
    string amount,
    string? slag = null
  ) => new(amount, "", "", Slag: slag) { Stack = stack };
}

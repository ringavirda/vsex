namespace SteelmakingExpanded.BlockStructures.BlastFurnace;

/// <summary>Operating state of the blast furnace.</summary>
public enum BlastFurnaceState {
  /// <summary>Not lit.</summary>
  Idle,

  /// <summary>Lit and heating up, but not yet hot enough to melt iron.</summary>
  Firing,

  /// <summary>Hot enough to melt iron; producing molten iron and slag.</summary>
  Melting,
}

/// <summary>What is putting the fire out, as the readout on the door names it.</summary>
public enum GoingOutCause {
  /// <summary>Nothing is.</summary>
  None,

  /// <summary>Too little burden in the hearth.</summary>
  Burden,

  /// <summary>No air at working pressure at any tuyere.</summary>
  NoBlast,

  /// <summary>Something other than air at a tuyere.</summary>
  WrongGas,

  /// <summary>The door stands open.</summary>
  DoorOpen,

  /// <summary>The exhaust is choked. It keeps a furnace from starting and only stalls a lit one.</summary>
  Exhaust,

  /// <summary>An unlit pile touches neither a burning pile nor one the fire will reach.</summary>
  Spread,
}

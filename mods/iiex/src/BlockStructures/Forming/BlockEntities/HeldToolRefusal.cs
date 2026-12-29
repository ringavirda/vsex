namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>Why a held-feed machine refuses to mount a piece.</summary>
public enum HeldToolRefusal {
  /// <summary>Mounted.</summary>
  None,

  /// <summary>A piece is already mounted.</summary>
  Occupied,

  /// <summary>No job here works the piece, or the slot is empty.</summary>
  NoJob,

  /// <summary>The machine's last construction stage is not paid.</summary>
  Unbuilt,
}

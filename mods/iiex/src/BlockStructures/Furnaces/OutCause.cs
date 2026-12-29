namespace IronIndustryExpanded.BlockStructures.Furnaces;

/// <summary>Why a shaft furnace went out. The values are saved.</summary>
public enum OutCause {
  /// <summary>Lit, or never lit.</summary>
  None = 0,

  /// <summary>The fuel at the tuyeres burned away.</summary>
  CokeGone = 1,

  /// <summary>The pool reached the tuyeres.</summary>
  Flooded = 2,

  /// <summary>The exhaust had nowhere to go.</summary>
  Choked = 3,

  /// <summary>A banked hearth cooled under <see cref="IiexConfig.BankOutTemp"/>.</summary>
  Banked = 4,
}

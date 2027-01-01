namespace IronIndustryExpanded.Structures.Furnaces;

/// <summary>The in-game error codes a refused held flame answers with, each text also the block info line.</summary>
internal static class IgniteRefusals {
  public const string Incomplete = "iiex-igniteincomplete";
  public const string Choked = "iiex-ignitechoked";
  public const string Unbuilt = "iiex-igniteunbuilt";
  public const string Casing = "iiex-ignitecasing";
  public const string FootBrick = "iiex-ignitefootbrick";
  public const string FootUncased = "iiex-ignitefootuncased";
  public const string FootUnlined = "iiex-ignitefootunlined";
  public const string PartsUnlined = "iiex-ignitepartsunlined";
  public const string FootTwoBricks = "iiex-ignitefoottwobricks";
  public const string NoCharge = "iiex-ignitenocharge";

  /// <summary>The lang key of <paramref name="code"/>'s text, for the block info line.</summary>
  public static string Info(string code) => "game:ingameerror-" + code;
}

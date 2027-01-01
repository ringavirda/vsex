namespace IronIndustryExpanded.Tests;

/// <summary>The facing token of a shear or a rolling mill that a test names by the two-orientation token the machine
/// had: <c>ns</c> or <c>we</c> for the shear's shaft axis, and for the mill's axle axis.</summary>
internal static class FormerOrientations {
  public static string Shear(string former) =>
    former switch {
      "ns" => "n",
      "we" => "w",
      _ => former,
    };

  public static string Mill(string former) => former == "we" ? "n" : "w";
}

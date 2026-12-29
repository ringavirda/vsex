using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;

namespace IronIndustryExpanded.BlockStructures.Forming.BlockEntities;

/// <summary>
/// The tool the lathe's swivelling box shows at each frame of a job's clip, and the shape elements each tool owns. A job
/// with no tooling shows the cutter rod.
/// </summary>
internal static class LatheTools {
  /// <summary>The cutter rod's element, the tool of the box at rest.</summary>
  public const string CutterRod = "CutterRod";

  /// <summary>The boring bar's element.</summary>
  public const string BoringBar = "BoringBar";

  /// <summary>The long boring bar's element. It shares the boring bar's packing.</summary>
  public const string BoringBarLong = "BoringBarLong";

  /// <summary>The parting blade's element.</summary>
  public const string PartingBlade = "PartingBlade";

  /// <summary>The live centre's elements, which a faceplate or chock mount leaves out.</summary>
  public static readonly string[] LiveCentre = ["LiveCentre", "LiveCentreTip"];

  /// <summary>The faceplate's dogs, which a mount with a carrier leaves out.</summary>
  public static readonly string[] Dogs = ["Clamp1", "Clamp2"];

  // The elements each tool owns, children of the box; a tool's own children go with it.
  private static readonly Dictionary<string, string[]> Elements = new() {
    [CutterRod] = [CutterRod],
    [BoringBar] = ["BarPacking", BoringBar],
    [BoringBarLong] = ["BarPacking", BoringBarLong],
    [PartingBlade] = ["BladePacking", "BladeShim", PartingBlade],
  };

  /// <summary>The tool shown at <paramref name="frame"/> of a job's clip.</summary>
  /// <param name="tooling">The job's tooling along its clip, or null.</param>
  /// <param name="frame">The clip's frame, 0 or more.</param>
  /// <returns>The tool's code, one of the constants; <see cref="CutterRod"/> with no tooling.</returns>
  public static string Shown(JobTooling[]? tooling, float frame) =>
    tooling?.Last(s => s.From <= frame).Tool ?? CutterRod;

  /// <summary>The elements of every tool but <paramref name="shown"/>.</summary>
  /// <param name="shown">The tool to keep; null or a name no tool has leaves out all of them.</param>
  public static IEnumerable<string> Except(string? shown) =>
    Elements
      .SelectMany(e => e.Value)
      .Except(shown is null ? [] : Elements.GetValueOrDefault(shown, []));
}

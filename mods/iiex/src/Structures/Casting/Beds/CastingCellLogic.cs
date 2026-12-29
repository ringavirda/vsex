using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Casting.Beds;

/// <summary>How much sand the long flask's cope holds.</summary>
public enum SandLevel {
  /// <summary>The bare brick shell - no sand.</summary>
  Empty,

  /// <summary>Half-rammed; one ram clears it to <see cref="Full"/>.</summary>
  Half,

  /// <summary>Fully rammed - ready to take a pattern impression.</summary>
  Full,
}

/// <summary>
/// The long flask's cope shapes, poses and fillings as pure functions, callable without a world.
/// </summary>
public static class CastingCellLogic {
  /// <summary>The long flask shape's group for the hinged cope frame.</summary>
  public const string CopeGroup = "Cope";

  /// <summary>The long flask shape's group for the cope's hinges, anchors and cramps.</summary>
  public const string CopeGearGroup = "CopeGear";

  /// <summary>The cramp's two poses in the long flask shape: the wedge driven home, or knocked out and loose.</summary>
  public const string CrampDrivenPose = "Driven",
    CrampLoosePose = "Loose";

  /// <summary>
  /// Narrows the cope gear's wildcard in a construction element set to the hinges, the anchors and one pose
  /// per cramp; a set without the gear is returned unchanged.
  /// </summary>
  /// <param name="elements">The element set the construction stages built; null stays null.</param>
  /// <param name="cramp1Driven">The north cramp's wedge is driven.</param>
  /// <param name="cramp2Driven">The south cramp's wedge is driven.</param>
  public static string[]? ComposeCopeGear(
    string[]? elements,
    bool cramp1Driven,
    bool cramp2Driven
  ) {
    string gear = CopeGearGroup + "/*";
    if (elements == null || !elements.Contains(gear))
      return elements;
    string Pose(bool driven) => driven ? CrampDrivenPose : CrampLoosePose;
    return
    [
      .. elements.Where(e => e != gear),
      $"{CopeGearGroup}/HingeN/*",
      $"{CopeGearGroup}/HingeS/*",
      $"{CopeGearGroup}/AnchorW1/*",
      $"{CopeGearGroup}/AnchorW2/*",
      $"{CopeGearGroup}/Cramp1/{Pose(cramp1Driven)}/*",
      $"{CopeGearGroup}/Cramp2/{Pose(cramp2Driven)}/*",
    ];
  }

  /// <summary>The clip that throws the cope back, and the clip that closes it.</summary>
  public const string CopeOpenClip = "open",
    CopeClosedClip = "closed";

  /// <summary>The cope filling that goes with a closed drag filling: the same casting's upper half.</summary>
  /// <param name="dragShape">The closed pattern's <c>longflask-filling-</c> shape asset.</param>
  public static string CopeFillingShape(string dragShape) =>
    dragShape.Replace("/longflask-filling-", "/longflask-cope-filling-");
}

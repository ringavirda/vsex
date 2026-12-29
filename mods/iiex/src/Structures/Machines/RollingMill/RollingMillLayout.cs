using System.Linq;

namespace IronIndustryExpanded.Structures.Machines.RollingMill;

/// <summary>One groove of a narrow roll set: where it lies on the barrel and the gap a piece in it is rolled to.</summary>
/// <param name="X0">West edge of the groove, in voxels of the mill's authored frame (barrel x -8..16).</param>
/// <param name="X1">East edge of the groove, in voxels of the mill's authored frame.</param>
/// <param name="Gap">The gauge the groove rolls to, in voxels.</param>
/// <param name="BottomRadius">The bottom roll's radius at the groove's middle, from its axis to the groove bottom, in voxels.</param>
public readonly record struct RollPass(
  float X0,
  float X1,
  float Gap,
  float BottomRadius
);

/// <summary>
/// Which shape groups the rolling mill's stand always draws, and which one group the fitted roll set
/// adds. Every string names a shape element; selective-element matching drops an unknown name silently.
/// </summary>
public static class RollingMillLayout {
  /// <summary>The element path of the bottom roll shaft's east port.</summary>
  public const string EastStub = "MainShafts/ShaftDown/CouplingEStub";

  /// <summary>The element path of the bottom roll shaft's west port.</summary>
  public const string WestStub = "MainShafts/ShaftDown/CouplingWStub";

  /// <summary>The bottom roll's shaft with both lip halves of each port; the mill draws one half per port.</summary>
  public static readonly string[] ShaftDownElements =
  [
    "MainShafts/ShaftDown/Shaft03",
    "MainShafts/ShaftDown/Shaft03Seat",
    "MainShafts/ShaftDown/Shaft14",
    "MainShafts/ShaftDown/Shaft14Seat",
    "MainShafts/ShaftDown/Shaft25",
    "MainShafts/ShaftDown/Shaft25Seat",
    "MainShafts/ShaftDown/Shaft36",
    "MainShafts/ShaftDown/Shaft36Seat",
    "MainShafts/ShaftDown/Shaft47",
    "MainShafts/ShaftDown/Shaft47Seat",
    "MainShafts/ShaftDown/Hub1",
    "MainShafts/ShaftDown/Shaft13",
    "MainShafts/ShaftDown/CoreDownW",
    "MainShafts/ShaftDown/Shaft9",
    "MainShafts/ShaftDown/Shaft9Bare",
    "MainShafts/ShaftDown/Shaft9Out",
    "MainShafts/ShaftDown/NeckDown",
    "MainShafts/ShaftDown/NeckDownBare",
    "MainShafts/ShaftDown/NeckDownW",
    "MainShafts/ShaftDown/BoxADown",
    "MainShafts/ShaftDown/SpindleDown",
    "MainShafts/ShaftDown/BoxBDown",
    $"{EastStub}/Shaft2",
    $"{EastStub}/Chamfer1",
    $"{EastStub}/Chamfer2",
    $"{EastStub}/Chamfer3",
    $"{EastStub}/Chamfer4",
    $"{EastStub}/CouplingELipN",
    $"{EastStub}/CouplingELipS",
    $"{EastStub}/CouplingEJoint",
    $"{WestStub}/Shaft2",
    $"{WestStub}/Chamfer1",
    $"{WestStub}/Chamfer2",
    $"{WestStub}/Chamfer3",
    $"{WestStub}/Chamfer4",
    $"{WestStub}/CouplingWLipN",
    $"{WestStub}/CouplingWLipS",
    $"{WestStub}/CouplingWJoint",
  ];

  /// <summary>The stand's own structure, always drawn.</summary>
  public static readonly string[] StandElements =
  [
    "Supports/*",
    "ShaftHousings/*",
    "MainShafts/LiftUp/*",
    .. ShaftDownElements.Select(p => p + "/*"),
    "MainShafts/PinionUp/*",
    "MainShafts/SpindleUp/*",
    "InputTables/*",
  ];

  /// <summary>The gaps the wide set's top roller is screwed to, widest first, in voxels: the drawn clips of the screw.</summary>
  public static readonly float[] Rungs =
  [
    2.0f,
    1.5f,
    1.0f,
    0.75f,
    0.5f,
    0.25f,
    0.16f,
  ];

  /// <summary>The flat set's four grooves, west to east, as drawn.</summary>
  public static readonly RollPass[] FlatPasses =
  [
    new(-4.6f, -2.6f, 1.5f, 2.75f),
    new(0.8f, 2.8f, 1.0f, 2.4f),
    new(6.2f, 8.2f, 0.5f, 2.9f),
    new(11.6f, 12.6f, 0.25f, 3.15f),
  ];

  /// <summary>The grooved set's seven grooves, west to east, as drawn: the five box grooves, the oval and the round.</summary>
  public static readonly RollPass[] GroovedPasses =
  [
    new(-6.375f, -4.375f, 2.0f, 2.5f),
    new(-2.625f, -1.125f, 1.5f, 2.75f),
    new(0.625f, 1.625f, 1.0f, 2.4f),
    new(3.375f, 3.875f, 0.5f, 2.9f),
    new(5.625f, 5.875f, 0.25f, 3.15f),
    new(7.625f, 10.625f, 1.5f, 2.75f),
    new(12.375f, 14.375f, 2.0f, 2.5f),
  ];

  /// <summary>The drawn grooves of <paramref name="family"/>, west to east; empty for the wide set, which has none, and for an unknown family.</summary>
  public static RollPass[] PassesFor(string? family) =>
    family switch {
      "flat" => FlatPasses,
      "grooved" => GroovedPasses,
      _ => [],
    };

  /// <summary>Where the bottom roll's axis lies in y, in voxels of the mill's authored frame.</summary>
  public const float BottomRollAxisY = 8f;

  /// <summary>The wide set's bottom roll radius across the whole barrel, in voxels.</summary>
  public const float WideRollRadius = 3.0f;

  /// <summary>The height the piece's underside lies at in the rolls: the bottom roll's groove bottom, in voxels of the mill's authored frame.</summary>
  /// <param name="family">The roll set's family; the wide set and an unknown family have no grooves.</param>
  /// <param name="grooveX">The fed groove's middle in x, in voxels.</param>
  /// <returns>The bottom roll's axis plus the radius of the pass of <paramref name="family"/> whose edges hold
  /// <paramref name="grooveX"/>, or of the pass nearest by middle when none does; the axis plus <see cref="WideRollRadius"/> without passes.</returns>
  public static float PieceBedY(string? family, float grooveX) {
    RollPass[] passes = PassesFor(family);
    if (passes.Length == 0)
      return BottomRollAxisY + WideRollRadius;
    RollPass pass = passes.FirstOrDefault(p =>
      p.X0 <= grooveX && grooveX <= p.X1
    );
    if (pass.X1 <= pass.X0)
      pass = passes.MinBy(p => System.MathF.Abs((p.X0 + p.X1) / 2f - grooveX));
    return BottomRollAxisY + pass.BottomRadius;
  }

  /// <summary>Thinnest gap the wide set's top roller is screwed down to, in voxels.</summary>
  public const float MinGap = 0.16f;

  /// <summary>Widest gap the top roller is raised to, in voxels.</summary>
  public const float MaxGap = 2.0f;

  /// <summary>The gap the wide set's shape draws its rollers at, in voxels.</summary>
  public const float DrawnGap = 2.0f;

  /// <summary>The gap the flat and grooved sets are worked at, in voxels; their shapes are drawn at <see cref="DrawnGap"/>.</summary>
  public const float WorkGap = 1.0f;

  /// <summary>The element path of the wide set's top roller, the one the lift moves.</summary>
  public const string TopRollPath = "RollersFlatWide20/LiftWide/FlatUp2";

  /// <summary>The element path of the stand's top chocks, necks, screws and hangers, which ride with the top roller.</summary>
  public const string LiftPath = "MainShafts/LiftUp";

  /// <summary>The element path of the top spindle, which tilts from its pinion end as the top roller drops.</summary>
  public const string SpindlePath = "MainShafts/SpindleUp";

  /// <summary>The element path of <paramref name="family"/>'s top roller, or null for a bare stand or an unknown family.</summary>
  public static string? TopRollPathFor(string? family) =>
    family switch {
      "flat" => "RollersFlat/LiftFlat/FlatUp",
      "grooved" => "RollersGrooved/LiftGrooved/GroovedUp",
      "flatwide" => TopRollPath,
      _ => null,
    };

  /// <summary>The gap the stand draws <paramref name="family"/> at, in voxels: the wide set at
  /// <paramref name="wideGap"/>, the flat and grooved sets at <see cref="WorkGap"/> or, when
  /// <paramref name="raised"/>, at <see cref="DrawnGap"/>, anything else at <see cref="DrawnGap"/>.</summary>
  public static float DrawGap(string? family, float wideGap, bool raised) =>
    family switch {
      "flatwide" => wideGap,
      "flat" or "grooved" => raised ? DrawnGap : WorkGap,
      _ => DrawnGap,
    };

  /// <summary>
  /// The shape group <paramref name="family"/> draws, or null for a bare stand or an unknown family.
  /// Every set draws its group at the shape's rest pose; the gap clips move its top roller by <see cref="TopRollLift"/>.
  /// </summary>
  public static string? RollElement(string? family) =>
    family switch {
      "flat" => "RollersFlat",
      "grooved" => "RollersGrooved",
      "flatwide" => "RollersFlatWide20",
      _ => null,
    };

  /// <summary>How far a top roller rides above its <see cref="DrawnGap"/> drawing at <paramref name="gap"/>, in voxels; negative when screwed below it.</summary>
  public static float TopRollLift(float gap) => gap - DrawnGap;

  /// <summary>The suffix of a one-sided fitting's mirror over the roll line: the same part drawn for a feed from the far
  /// deck (local +z).</summary>
  public const string FarSuffix = "FeedSouth";

  /// <summary>The names, under <see cref="RollElement"/>, of the parts <paramref name="family"/>'s set draws on both
  /// feed sides alike: its rollers and their lifts.</summary>
  public static string[] SharedParts(string? family) =>
    family switch {
      "flat" => ["FlatDown", "LiftFlat"],
      "grooved" => ["GroovedDown", "LiftGrooved"],
      "flatwide" => ["FlatDown2", "LiftWide"],
      _ => [],
    };

  /// <summary>The names, under <see cref="RollElement"/>, of the one-sided parts <paramref name="family"/>'s set
  /// draws for a feed from the near deck (local -z); each has a mirror named with <see cref="FarSuffix"/> for the far
  /// deck. Empty for an unknown family.</summary>
  public static string[] FeedParts(string? family) =>
    family switch {
      "flat" => ["Scraper15", "Scraper10", "Scraper05", "Scraper025"],
      "grooved" =>
      [
        "Guard20",
        "Guard15",
        "Guard10",
        "Guard05",
        "Guard025",
        "GuardOval",
        "GuardRound",
        "GuardBar1",
        "GuardBar2",
        "GuardBar3",
        "GuardBar4",
        "GuardBar5",
        "GuardBar6",
        "GuardBar7",
        "GuardBar8",
        "GuideFrame",
      ],
      "flatwide" =>
      [
        "Scraper20",
        "Scraper20E",
        "ApronWide",
        "FrictionRoller1",
        "FrictionRoller2",
      ],
      _ => [],
    };

  /// <summary>The element patterns <paramref name="family"/>'s set draws, with the one-sided parts of one feed side.</summary>
  /// <param name="family">The roll set's family; an unknown one or none draws nothing.</param>
  /// <param name="feedFromFar">Whether the line feeds from the far deck (local +z), which draws the mirrored parts and
  /// none of the near ones; false draws the near parts and none of the mirrored.</param>
  public static string[] SetElementsFor(string? family, bool feedFromFar) =>
    RollElement(family) is not { } root
      ? []
      :
      [
        .. SharedParts(family).Select(n => $"{root}/{n}/*"),
        .. FeedParts(family)
          .Select(n => $"{root}/{n}{(feedFromFar ? FarSuffix : "")}/*"),
      ];

  /// <summary>Every element to draw for a stand carrying <paramref name="family"/> (or none).</summary>
  /// <param name="family">The roll set's family, or null for a bare stand.</param>
  /// <param name="feedFromFar">Whether the line feeds from the far deck; see <see cref="SetElementsFor"/>.</param>
  public static string[] ElementsFor(
    string? family,
    bool feedFromFar = false
  ) =>
    RollElement(family) is null
      ? StandElements
      : [.. StandElements, .. SetElementsFor(family, feedFromFar)];

  /// <summary>The index in <see cref="Rungs"/> of the rung nearest <paramref name="gap"/>.</summary>
  public static int NearestRung(float gap) {
    int best = 0;
    for (int i = 1; i < Rungs.Length; i++)
      if (
        System.MathF.Abs(Rungs[i] - gap) < System.MathF.Abs(Rungs[best] - gap)
      )
        best = i;
    return best;
  }

  /// <summary>The rung <paramref name="steps"/> from the one nearest <paramref name="gap"/>, positive towards
  /// <see cref="MaxGap"/>, held to the first and last rung.</summary>
  public static float StepGap(float gap, int steps) =>
    Rungs[System.Math.Clamp(NearestRung(gap) - steps, 0, Rungs.Length - 1)];
}

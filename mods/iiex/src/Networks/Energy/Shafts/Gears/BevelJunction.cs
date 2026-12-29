using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Energy.Shafts.Gears;

/// <summary>How a bevel junction's hanger is carried; names the nest group of <c>bevelgear.json</c> that is drawn.</summary>
public enum BevelNest {
  /// <summary>No solid neighbour: the housing rides on its shafts and draws no arm.</summary>
  Open,

  /// <summary>Hung from a solid block above.</summary>
  Beam,

  /// <summary>Standing on a solid block below.</summary>
  Pedestal,

  /// <summary>Flat against a solid side neighbour, with the geared branch beside the plate's face.</summary>
  WallCross,

  /// <summary>Against the solid neighbour opposite the one geared branch, the plate raised on a knee.</summary>
  WallTurn,
}

/// <summary>One mesh of a junction: the shape elements kept, and where they stand.</summary>
/// <param name="Keep">Element path patterns kept from the shape.</param>
/// <param name="Drop">Element path patterns removed from what <paramref name="Keep"/> kept.</param>
/// <param name="Face">The face the south-authored elements are turned onto; null when <paramref name="Frame"/> places them.</param>
/// <param name="Frame">Column-major 4x4 rotation about the cell centre; null when <paramref name="Face"/> places them.</param>
public sealed record BevelPart(
  string[] Keep,
  string[] Drop,
  BlockFacing? Face,
  float[]? Frame
);

/// <summary>What a bevel junction draws, from its stored gears and its neighbours.</summary>
/// <param name="Driver">The main-axis face the crown stands on.</param>
/// <param name="Pinions">The cross faces holding a branch gear.</param>
/// <param name="Arm">The face of the solid neighbour the hanger's arm reaches; null for <see cref="BevelNest.Open"/>.</param>
/// <param name="Nest">The hanger drawn.</param>
public sealed record BevelPlan(
  BlockFacing Driver,
  BlockFacing[] Pinions,
  BlockFacing? Arm,
  BevelNest Nest
) {
  /// <summary>A string equal for equal plans, for a mesh cache.</summary>
  public string Key =>
    $"{Driver.Code}|{string.Join(",", Pinions.Select(p => p.Code))}|{Arm?.Code}|{Nest}";
}

/// <summary>
/// The layout of a bevel junction: one crown on the main shaft, one pinion per geared branch, and a hanger
/// carrying them. The gears are stored on the entity and passed in; the hanger is read from the world each time.
/// </summary>
public static class BevelJunction {
  /// <summary>The axis a bevel orientation (<c>ns</c>, <c>we</c>, <c>ud</c>) runs along; <see cref="EnumAxis.Z"/> for null or unknown.</summary>
  public static EnumAxis AxisOf(string? orientation) =>
    orientation switch {
      "we" => EnumAxis.X,
      "ud" => EnumAxis.Y,
      _ => EnumAxis.Z,
    };

  /// <summary>The face of a cell a hit points at: the one whose normal has the largest dot product with the hit's
  /// offset from the cell centre.</summary>
  /// <param name="hit">The hit inside the cell, each axis 0 to 1.</param>
  /// <param name="mainAxis">The junction's main axis; its two faces always compete.</param>
  /// <param name="crossFaces">True for the four faces off <paramref name="mainAxis"/> to compete as well.</param>
  /// <returns>The face; the first in <see cref="BlockFacing.ALLFACES"/> order on a tie, which a centred hit is.</returns>
  public static BlockFacing AimedFace(
    Vec3d hit,
    EnumAxis mainAxis,
    bool crossFaces
  ) {
    BlockFacing best = BlockFacing.NORTH;
    double bestDot = double.NegativeInfinity;
    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      if (!crossFaces && face.Axis != mainAxis)
        continue;
      double dot =
        (hit.X - 0.5) * face.Normali.X
        + (hit.Y - 0.5) * face.Normali.Y
        + (hit.Z - 0.5) * face.Normali.Z;
      if (dot > bestDot) {
        best = face;
        bestDot = dot;
      }
    }
    return best;
  }

  /// <summary>The face among <paramref name="faces"/> a hit points nearest to, by the same measure as
  /// <see cref="AimedFace"/>.</summary>
  /// <param name="hit">The hit inside the cell, each axis 0 to 1.</param>
  /// <param name="faces">The candidate faces.</param>
  /// <returns>The nearest face; null when <paramref name="faces"/> is empty.</returns>
  public static BlockFacing? NearestOf(
    Vec3d hit,
    IEnumerable<BlockFacing> faces
  ) {
    BlockFacing? best = null;
    double bestDot = double.NegativeInfinity;
    foreach (BlockFacing face in faces) {
      double dot =
        (hit.X - 0.5) * face.Normali.X
        + (hit.Y - 0.5) * face.Normali.Y
        + (hit.Z - 0.5) * face.Normali.Z;
      if (dot > bestDot) {
        best = face;
        bestDot = dot;
      }
    }
    return best;
  }

  /// <summary>The positive face along <paramref name="axis"/>: east, up or south.</summary>
  public static BlockFacing Positive(EnumAxis axis) =>
    axis switch {
      EnumAxis.X => BlockFacing.EAST,
      EnumAxis.Y => BlockFacing.UP,
      _ => BlockFacing.SOUTH,
    };

  /// <summary>Whether a shaft across <paramref name="face"/> reciprocates the junction's connector.</summary>
  /// <param name="world">The block accessor read for the neighbour.</param>
  /// <param name="pos">The junction's position.</param>
  /// <param name="face">The face of the junction facing the neighbour.</param>
  public static bool Connected(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) =>
    Networks.Energy.Shafts.Gears.BlockCastIronBevel.HasConnectedNeighbor(
      world,
      pos,
      face
    );

  /// <summary>Works out the crown, the pinions and the hanger of the junction at <paramref name="pos"/>.</summary>
  /// <param name="world">The block accessor read for neighbours.</param>
  /// <param name="pos">The junction's position.</param>
  /// <param name="orientation">The junction's orientation: <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  /// <param name="throughEnd">The main-axis end holding the through gear; null for none, which draws the crown on the positive end.</param>
  /// <param name="branchGears">The cross faces holding a branch gear.</param>
  public static BevelPlan Plan(
    IBlockAccessor world,
    BlockPos pos,
    string? orientation,
    BlockFacing? throughEnd,
    IReadOnlyList<BlockFacing> branchGears
  ) {
    EnumAxis axis = AxisOf(orientation);
    BlockFacing[] pinions = [.. branchGears];
    BlockFacing? arm = ArmFace(world, pos, axis, pinions);
    return new BevelPlan(
      throughEnd ?? Positive(axis),
      pinions,
      arm,
      NestOf(arm, pinions)
    );
  }

  // The first solid neighbour of a beam above, a wall, or a floor below, on a face crossways to the axis.
  private static BlockFacing? ArmFace(
    IBlockAccessor world,
    BlockPos pos,
    EnumAxis axis,
    BlockFacing[] pinions
  ) {
    IEnumerable<BlockFacing> order =
    [
      BlockFacing.UP,
      .. BlockFacing.HORIZONTALS,
      BlockFacing.DOWN,
    ];
    foreach (BlockFacing face in order)
      if (
        face.Axis != axis
        && !pinions.Contains(face)
        && !Connected(world, pos, face)
        && ShaftSupports.Wall(world, pos, face)
      )
        return face;
    return null;
  }

  private static BevelNest NestOf(BlockFacing? arm, BlockFacing[] pinions) {
    if (arm == null)
      return BevelNest.Open;
    if (pinions.Length == 1 && pinions[0].Axis == arm.Axis)
      return BevelNest.WallTurn;
    if (arm == BlockFacing.UP)
      return BevelNest.Beam;
    if (arm == BlockFacing.DOWN)
      return BevelNest.Pedestal;
    return BevelNest.WallCross;
  }

  /// <summary>The world direction the shape's +Z axis takes under the rotation of a shaft along <paramref name="axis"/>
  /// (<c>rotateY</c> 90 for X, <c>rotateX</c> 90 for Y), which is the way a part turning about Z with a positive sign
  /// is drawn turning.</summary>
  /// <param name="axis">The axis a shaft or the junction's main runs along.</param>
  public static BlockFacing DrawnAxis(EnumAxis axis) =>
    axis switch {
      EnumAxis.X => BlockFacing.EAST,
      EnumAxis.Y => BlockFacing.DOWN,
      _ => BlockFacing.SOUTH,
    };

  /// <summary>The sign of the through gear's end along the main's drawn axis: +1 when the gear's face looks the way the
  /// main is drawn turning, -1 against it.</summary>
  /// <param name="orientation">The junction's orientation: <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  /// <param name="throughEnd">The main-axis end holding the through gear.</param>
  public static int ThroughSign(string? orientation, BlockFacing throughEnd) =>
    Dot(throughEnd, DrawnAxis(AxisOf(orientation)));

  private static int Dot(BlockFacing a, BlockFacing b) =>
    a.Normali.X * b.Normali.X
    + a.Normali.Y * b.Normali.Y
    + a.Normali.Z * b.Normali.Z;

  /// <summary>The drawn sense of a plain shaft joined across <paramref name="face"/>, relative to the junction's own
  /// parts: a branch is drawn turning the opposite way about its face's normal to the main about the through gear's
  /// normal, so on a cross face it is minus the through sign times the face's agreement with the drawn axis of a shaft
  /// along it.</summary>
  /// <param name="orientation">The junction's orientation: <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  /// <param name="throughEnd">The main-axis end holding the through gear; null for none.</param>
  /// <param name="face">The face of the junction the shaft is joined across.</param>
  /// <returns>+1 or -1; +1 on a main-axis face and with no through gear.</returns>
  public static int Sense(
    string? orientation,
    BlockFacing? throughEnd,
    BlockFacing face
  ) =>
    throughEnd == null || face.Axis == AxisOf(orientation)
      ? 1
      : -ThroughSign(orientation, throughEnd) * Dot(face, DrawnAxis(face.Axis));

  /// <summary>The parts of a junction that turn, for <see cref="BEBehaviorTurningParts"/>: the shaft body on the main's
  /// angle, and with a through gear the crown with the main and each pinion against it as the mitre pair turns.</summary>
  /// <param name="plan">The layout from <see cref="Plan"/>.</param>
  /// <param name="orientation">The junction's orientation: <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  /// <param name="throughGear">False when no through gear is fitted: only the shaft body turns and the pinions stand still.</param>
  public static List<TurningPart> TurningParts(
    BevelPlan plan,
    string? orientation,
    bool throughGear
  ) {
    BlockFacing south = DrawnAxis(AxisOf(orientation));
    var parts = new List<TurningPart>
    {
      new([
        .. Bar.Select(name => $"ShaftNS/{name}/*"),
        $"ShaftNS/PortS{PortLip(south, south)}/*",
        $"ShaftNS/PortN{PortLip(south.Opposite, south)}/*",
      ]),
    };
    if (!throughGear)
      return parts;
    int sign = ThroughSign(orientation, plan.Driver);
    parts.Add(
      new(
        ["HubS/*"],
        Sign: sign,
        Frame: ExCellFrames.Turn(BlockFacing.SOUTH, plan.Driver)
      )
    );
    foreach (BlockFacing pinion in plan.Pinions)
      parts.Add(
        new(
          [
            "HubS/*",
            .. plan.Nest == BevelNest.Open
              ? Stub("BranchS/Stub", pinion).Append("BranchS/Step/*")
              : Stub("StubS/JunctionStub", pinion),
          ],
          Sign: -sign,
          Frame: ExCellFrames.Turn(BlockFacing.SOUTH, pinion)
        )
      );
    return parts;
  }

  /// <summary>
  /// The meshes of a junction: the shaft body, the crown, one pinion per geared branch and the hanger. Each port
  /// keeps the one lip half that meets a main shaft cell's end on its face.
  /// </summary>
  /// <param name="plan">The layout from <see cref="Plan"/>.</param>
  /// <param name="orientation">The junction's orientation: <c>ns</c>, <c>we</c> or <c>ud</c>.</param>
  /// <param name="drawNest">False to leave the nest part out; the other parts are unchanged.</param>
  /// <param name="throughGear">False to leave the through gear's crown out.</param>
  /// <param name="stillOnly">True to leave out what <see cref="TurningParts"/> turns: the shaft body, the crown, and the pinions while a through gear is fitted.</param>
  /// <returns>The parts in draw order; the nest part, when there is one and <paramref name="drawNest"/> is set, is last.</returns>
  public static List<BevelPart> Parts(
    BevelPlan plan,
    string? orientation,
    bool drawNest = true,
    bool throughGear = true,
    bool stillOnly = false
  ) {
    BlockFacing south = DrawnAxis(AxisOf(orientation));
    var parts = new List<BevelPart>();
    if (!stillOnly)
      parts.Add(
        new(
          ["ShaftNS/*"],
          [
            $"ShaftNS/PortS{ShaftEnds.Other(PortLip(south, south))}",
            $"ShaftNS/PortN{ShaftEnds.Other(PortLip(south.Opposite, south))}",
          ],
          south,
          null
        )
      );
    if (throughGear && !stillOnly)
      parts.Add(new(["HubS/*"], [], plan.Driver, null));
    if (plan.Nest == BevelNest.Open)
      parts.Add(new(["Hanger/*"], [], plan.Driver, null));
    if (!(stillOnly && throughGear))
      foreach (BlockFacing pinion in plan.Pinions)
        parts.Add(Pinion(plan.Nest, pinion));
    if (drawNest && plan.Nest != BevelNest.Open && plan.Arm is { } arm)
      parts.Add(NestPart(plan, arm));
    return parts;
  }

  /// <summary>The gear and the stub of one branch, less the lip half its port does not draw.</summary>
  /// <param name="nest">The hanger of the junction once the gear is on it.</param>
  /// <param name="pinion">The cross face holding the gear.</param>
  internal static BevelPart Pinion(BevelNest nest, BlockFacing pinion) {
    (string group, string stub) =
      nest == BevelNest.Open ? ("BranchS", "Stub") : ("StubS", "JunctionStub");
    return new(
      ["HubS/*", $"{group}/*"],
      [$"{group}/{stub}/PortS{ShaftEnds.Other(PortLip(pinion, pinion))}"],
      pinion,
      null
    );
  }

  // The children of the main's bar without the lip halves, of which each port draws one.
  private static readonly string[] Bar =
  [
    "Shaft03",
    "Shaft14",
    "Shaft25",
    "Shaft36",
    "Shaft47",
    "PortNJoint",
    "PortSJoint",
  ];

  private static IEnumerable<string> Stub(string path, BlockFacing pinion) =>
    new[]
    {
      "Cross",
      "ChamferNW",
      "ChamferSW",
      "ChamferNE",
      "ChamferSE",
      "PortSJoint",
      "PortS" + PortLip(pinion, pinion),
    }.Select(name => $"{path}/{name}/*");

  // The half a port looking onto outward keeps on a part turned onto face: the shaft cell's half by ShaftEnds.Lip,
  // swapped where the part's turn carries the shape's +y opposite to the cell's on that axis.
  private static string PortLip(BlockFacing outward, BlockFacing face) {
    Vec3f turn = EnergyMeshes.GearRotation(face);
    float[] m = new float[16];
    Mat4f.RotateXYZ(m, turn.X, turn.Y, turn.Z);
    Vec3f up = ShaftEnds.Up(outward.Axis);
    string lip = ShaftEnds.Lip(outward);
    return m[4] * up.X + m[5] * up.Y + m[6] * up.Z < 0f
      ? ShaftEnds.Other(lip)
      : lip;
  }

  private static BevelPart NestPart(BevelPlan plan, BlockFacing arm) {
    (string group, string plus, string minus) = plan.Nest switch {
      BevelNest.Beam => ("JunctionHanger", "CrossE", "CrossW"),
      BevelNest.Pedestal => ("JunctionPedestal", "CrossE", "CrossW"),
      BevelNest.WallCross => ("JunctionWall", "CrossU", "CrossD"),
      _ => ("JunctionBracket", "CrossE", ""),
    };

    Vec3i z = plan.Driver.Normali;
    Vec3i x;
    Vec3i y;
    if (plan.Nest == BevelNest.WallTurn) {
      x = plan.Pinions[0].Normali;
      y = Cross(z, x);
    } else {
      y = plan.Nest == BevelNest.Pedestal ? Negate(arm.Normali) : arm.Normali;
      x = Cross(y, z);
    }

    var drop = new List<string>();
    if (minus.Length > 0 && !plan.Pinions.Any(p => Same(p.Normali, Negate(x))))
      drop.Add($"{group}/{minus}");
    if (!plan.Pinions.Any(p => Same(p.Normali, x)))
      drop.Add($"{group}/{plus}");
    return new([$"{group}/*"], [.. drop], null, FrameMatrix(x, y, z));
  }

  private static bool Same(Vec3i a, Vec3i b) =>
    a.X == b.X && a.Y == b.Y && a.Z == b.Z;

  private static Vec3i Negate(Vec3i v) => new(-v.X, -v.Y, -v.Z);

  private static Vec3i Cross(Vec3i a, Vec3i b) =>
    new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

  /// <summary>The column-major 4x4 matrix carrying the shape's X, Y and Z axes onto the given world directions, about the cell centre.</summary>
  /// <param name="x">Unit vector the shape's X axis maps to.</param>
  /// <param name="y">Unit vector the shape's Y axis maps to.</param>
  /// <param name="z">Unit vector the shape's Z axis maps to.</param>
  public static float[] FrameMatrix(Vec3i x, Vec3i y, Vec3i z) =>
    [x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f];
}

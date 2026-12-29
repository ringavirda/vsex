using System.Linq;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The frame a puddling furnace part stands in: its hand, then its turn. What is given to it is drawn, in the
/// north frame of the hand with the firebox to the west; the mirrored hand reflects x before the turn.</summary>
/// <param name="Angle">The part's turn in degrees.</param>
/// <param name="Mirrored">Whether the part is of the mirrored hand.</param>
internal readonly record struct PuddlingFrame(int Angle, bool Mirrored) {
  private const string MirrorSuffix = "mirror";

  /// <summary>The frame of a part's block: mirrored for a <c>type</c> ending in <c>mirror</c>, turned by its
  /// <c>side</c>.</summary>
  public static PuddlingFrame Of(Block part) =>
    new(
      ExOrientation.AngleFromSide(part.Variant?["side"]),
      part.Variant?["type"]?.EndsWith(MirrorSuffix) == true
    );

  /// <summary>The <c>type</c> state of a part in one hand.</summary>
  /// <param name="drawn">The state of the drawn hand.</param>
  /// <param name="mirrored">Whether the mirrored hand's is asked for.</param>
  public static string TypeOf(string drawn, bool mirrored) =>
    mirrored ? drawn + MirrorSuffix : drawn;

  /// <summary>A drawn cell offset as it stands.</summary>
  public Vec3i Offset(Vec3i drawn) =>
    ExOrientation.RotateOffset(Reflect(drawn), Angle);

  /// <summary>The world cell of a drawn offset from <paramref name="principal"/>.</summary>
  public BlockPos At(BlockPos principal, Vec3i drawn) {
    Vec3i off = Offset(drawn);
    return principal.AddCopy(off.X, off.Y, off.Z);
  }

  /// <summary>The drawn offset of a world cell from <paramref name="principal"/>; the inverse of
  /// <see cref="At"/>.</summary>
  public Vec3i Local(BlockPos principal, BlockPos world) =>
    Reflect(
      ExOrientation.RotateOffset(
        world.X - principal.X,
        world.Y - principal.Y,
        world.Z - principal.Z,
        -Angle
      )
    );

  /// <summary>A drawn side word as it stands; any other word comes back unchanged.</summary>
  public string Side(string drawn) =>
    ExOrientation.RotateSideWord(
      !Mirrored
        ? drawn
        : drawn switch {
          "e" => "w",
          "w" => "e",
          "east" => "west",
          "west" => "east",
          _ => drawn,
        },
      Angle
    );

  /// <summary>The kind a cell of a drawn kind is drawn and placed as: on the mirrored hand a kind of an east and west
  /// pair takes the other one, a casing kind without a reflection ends in <c>mirror</c>, any other stays.</summary>
  /// <param name="kind">A code of <see cref="FurnaceCasing.Kinds"/> or <see cref="StackFoot.Kinds"/>, without
  /// <see cref="StackFoot.LinedSuffix"/>.</param>
  public string KindDrawn(string kind) {
    if (!Mirrored)
      return kind;
    if (
      kind
      is "casingoff"
        or "casingventoff"
        or "casingtopoff"
        or "casingendtop"
        or "casingrodonly"
    )
      return kind + MirrorSuffix;
    if (kind[^1] is not ('e' or 'w'))
      return kind;
    string other = kind[..^1] + (kind[^1] == 'e' ? 'w' : 'e');
    return FurnaceCasing.Kinds.Concat(StackFoot.Kinds).Any(k => k.Code == other)
      ? other
      : kind;
  }

  /// <summary>A drawn plan (m, from the principal cell's corner) in the part's hand, not turned.</summary>
  public (double X0, double Z0, double X1, double Z1) Plan(
    (double X0, double Z0, double X1, double Z1) drawn
  ) => Mirrored ? (1 - drawn.X1, drawn.Z0, 1 - drawn.X0, drawn.Z1) : drawn;

  /// <summary>A drawn flame lick, its box and speeds, in the part's hand, not turned.</summary>
  public FlameLick Lick(FlameLick drawn) =>
    Mirrored
      ? drawn with {
        Min = new Vec3d(1 - drawn.Max.X, drawn.Min.Y, drawn.Min.Z),
        Max = new Vec3d(1 - drawn.Min.X, drawn.Max.Y, drawn.Max.Z),
        MinVelocity = new Vec3f(
          -drawn.MaxVelocity.X,
          drawn.MinVelocity.Y,
          drawn.MinVelocity.Z
        ),
        MaxVelocity = new Vec3f(
          -drawn.MinVelocity.X,
          drawn.MaxVelocity.Y,
          drawn.MaxVelocity.Z
        ),
      }
      : drawn;

  private Vec3i Reflect(Vec3i off) =>
    Mirrored ? new Vec3i(-off.X, off.Y, off.Z) : off;
}

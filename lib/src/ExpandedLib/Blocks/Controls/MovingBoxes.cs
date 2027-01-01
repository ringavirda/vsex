using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Blocks;

/// <summary>The boxes of a layout's moving parts at the pose of the principal's <see cref="IMotionSource"/>.</summary>
internal static class MovingBoxes {
  private const float VoxelsPerBlock = 16f;

  private static readonly Vector3 Centre = new(8f);

  internal static IReadOnlyList<LayoutMovingPart> Of(Block principal) =>
    BlockLayouts.Of(principal)?.Moving ?? [];

  internal static bool Carries(Block principal, string controlId) {
    foreach (LayoutMovingPart part in Of(principal))
      if (part.Control == controlId)
        return true;
    return false;
  }

  /// <summary>The boxes of every part that stands, in blocks of the north frame from the principal cell's min corner,
  /// each with its control. A part whose control is Hidden, or whose stage (<see cref="LayoutAsset.StageOf"/>) is
  /// not yet built, is left out.</summary>
  /// <param name="principal">The principal block.</param>
  /// <param name="entity">Its entity, or null for the rest pose.</param>
  /// <param name="angle">The structure angle in degrees.</param>
  /// <param name="collision">The collision boxes instead of the selection boxes.</param>
  /// <param name="swept">For a part that sweeps, the hull of each box from the previous pose to the present one.</param>
  /// <param name="stage">The built stage to answer for, or null for the entity's
  /// <see cref="ControlBoxes.BuiltStage"/>.</param>
  internal static List<(string? Control, Cuboidf Box)> At(
    Block principal,
    BlockEntity? entity,
    int angle,
    bool collision,
    bool swept = false,
    int? stage = null
  ) {
    var found = new List<(string?, Cuboidf)>();
    IReadOnlyList<LayoutMovingPart> parts = Of(principal);
    if (parts.Count == 0)
      return found;
    ShapeMotion? motion = BlockLayouts.MotionOf(principal);
    MotionState now = State(parts, entity, false);
    List<MotionState> passed = swept ? Passed(parts, entity, now) : [];
    Matrix4x4 toNorth = ToNorth(principal, angle);
    Matrix4x4.Invert(toNorth, out Matrix4x4 toShape);
    int built = stage ?? ControlBoxes.BuiltStage(entity);
    LayoutAsset layout = BlockLayouts.Of(principal)!;

    foreach (LayoutMovingPart part in parts) {
      if (!StagePoint.Reached(layout.StageOf(part), built))
        continue;
      if (
        part.Control is { } id
        && ControlBoxes.StateOf(entity, id) == ControlState.Hidden
      )
        continue;
      IReadOnlyList<Cuboidf> rest =
        (collision ? part.Collision : part.Selection) ?? [];
      if (rest.Count == 0)
        continue;
      List<Matrix4x4> poses = [];
      if (motion == null)
        poses.Add(Matrix4x4.Identity);
      else
        foreach (
          MotionState state in part.Sweeps ? [now, .. passed] : new[] { now }
        )
          poses.Add(
            toShape * motion.Pose(state, part.Element ?? part.Parent!) * toNorth
          );
      foreach (Cuboidf box in rest)
        found.Add((part.Control, Hull(box, poses)));
    }
    return found;
  }

  // The box, in voxels of the north frame, around a box moved by a pose of the shape's frame.
  internal static Cuboidf Posed(
    Block principal,
    int angle,
    Matrix4x4 pose,
    Cuboidf voxels
  ) {
    Matrix4x4 toNorth = ToNorth(principal, angle);
    Matrix4x4.Invert(toNorth, out Matrix4x4 toShape);
    Cuboidf hull = Hull(voxels, [toShape * pose * toNorth]);
    return new Cuboidf(
      hull.X1 * VoxelsPerBlock,
      hull.Y1 * VoxelsPerBlock,
      hull.Z1 * VoxelsPerBlock,
      hull.X2 * VoxelsPerBlock,
      hull.Y2 * VoxelsPerBlock,
      hull.Z2 * VoxelsPerBlock
    );
  }

  // The shape is drawn turned by the composite's rotateY and shifted by its offset; the structure angle turns the
  // north frame into the placed one.
  private static Matrix4x4 ToNorth(Block principal, int angle) {
    CompositeShape? shape = principal.Shape;
    Vector3 shift =
      new Vector3(
        shape?.offsetX ?? 0f,
        shape?.offsetY ?? 0f,
        shape?.offsetZ ?? 0f
      ) * VoxelsPerBlock;
    return Matrix4x4.CreateTranslation(-Centre)
      * Matrix4x4.CreateRotationY((shape?.rotateY ?? 0f) * GameMath.DEG2RAD)
      * Matrix4x4.CreateTranslation(shift)
      * Matrix4x4.CreateRotationY(-angle * GameMath.DEG2RAD)
      * Matrix4x4.CreateTranslation(Centre);
  }

  private static MotionState State(
    IReadOnlyList<LayoutMovingPart> parts,
    BlockEntity? entity,
    bool previous
  ) {
    MotionState? source = Source(
      entity,
      s => previous ? s.PreviousMotion : s.Motion
    );
    return Compose(
      parts,
      source,
      part =>
        Number(
          entity,
          s =>
            previous
              ? s.PreviousMotionValue(part.Value!)
              : s.MotionValue(part.Value!)
        )
    );
  }

  /// <summary>A source's state with the offsets of the layout's value and spin parts on it.</summary>
  /// <param name="parts">The layout's moving parts.</param>
  /// <param name="source">The clips and offsets the machine states, or null at rest.</param>
  /// <param name="number">The number behind a value or spin part; null leaves the part at rest.</param>
  internal static MotionState Compose(
    IReadOnlyList<LayoutMovingPart> parts,
    MotionState? source,
    System.Func<LayoutMovingPart, float?> number
  ) {
    List<MotionOffset> offsets = [.. source?.Offsets ?? []];
    foreach (LayoutMovingPart part in parts) {
      if (
        part.Source is not (LayoutMotionSource.Value or LayoutMotionSource.Spin)
        || number(part) is not { } value
      )
        continue;
      offsets.Add(Offset(part, value));
    }
    return new MotionState(source?.Clips ?? [], offsets);
  }

  // The move a value or spin part makes at `value`.
  internal static MotionOffset Offset(LayoutMovingPart part, float value) {
    float amount =
      part.Source == LayoutMotionSource.Spin
        ? value * part.Ratio
        : Mapped(part, value);
    Vector3 along = part.Axis switch {
      EnumAxis.X => Vector3.UnitX,
      EnumAxis.Y => Vector3.UnitY,
      _ => Vector3.UnitZ,
    };
    return new MotionOffset(
      part.Element!,
      part.Slides ? Vector3.Zero : along * amount,
      part.Slides ? along * amount : Vector3.Zero
    );
  }

  private static float Mapped(LayoutMovingPart part, float value) {
    (float Value, float At) from = part.From!.Value;
    (float Value, float At) to = part.To!.Value;
    float t = Math.Clamp(
      (value - from.Value) / (to.Value - from.Value),
      0f,
      1f
    );
    return from.At + (to.At - from.At) * t;
  }

  // The previous pose, and within one clip each whole frame passed since.
  private static List<MotionState> Passed(
    IReadOnlyList<LayoutMovingPart> parts,
    BlockEntity? entity,
    MotionState now
  ) {
    MotionState before = State(parts, entity, true);
    List<MotionState> passed = [before];
    if (
      before.Clips is [var from]
      && now.Clips is [var to]
      && from.Clip == to.Clip
    )
      for (
        int frame = (int)Math.Floor(Math.Min(from.Frame, to.Frame)) + 1;
        frame < Math.Max(from.Frame, to.Frame);
        frame++
      )
        passed.Add(new MotionState([to with { Frame = frame }], now.Offsets));
    return passed;
  }

  private static MotionState? Source(
    BlockEntity? principal,
    System.Func<IMotionSource, MotionState?> read
  ) {
    if (principal is IMotionSource self && read(self) is { } own)
      return own;
    foreach (BlockEntityBehavior behavior in principal?.Behaviors ?? [])
      if (behavior is IMotionSource answers && read(answers) is { } state)
        return state;
    return null;
  }

  private static float? Number(
    BlockEntity? principal,
    System.Func<IMotionSource, float?> read
  ) {
    if (principal is IMotionSource self && read(self) is { } own)
      return own;
    foreach (BlockEntityBehavior behavior in principal?.Behaviors ?? [])
      if (behavior is IMotionSource answers && read(answers) is { } value)
        return value;
    return null;
  }

  // Rounded to a thousandth of a voxel, so a turned box does not spill into the next cell.
  private static Cuboidf Hull(Cuboidf voxels, List<Matrix4x4> poses) {
    Vector3 min = new(float.MaxValue);
    Vector3 max = new(float.MinValue);
    foreach (Matrix4x4 pose in poses)
      for (int corner = 0; corner < 8; corner++) {
        Vector3 at = Vector3.Transform(
          new Vector3(
            (corner & 1) == 0 ? voxels.X1 : voxels.X2,
            (corner & 2) == 0 ? voxels.Y1 : voxels.Y2,
            (corner & 4) == 0 ? voxels.Z1 : voxels.Z2
          ),
          pose
        );
        min = Vector3.Min(min, at);
        max = Vector3.Max(max, at);
      }
    return new Cuboidf(
      Blocks(min.X),
      Blocks(min.Y),
      Blocks(min.Z),
      Blocks(max.X),
      Blocks(max.Y),
      Blocks(max.Z)
    );
  }

  private static float Blocks(float voxels) =>
    MathF.Round(voxels * 1000f) / 1000f / VoxelsPerBlock;
}

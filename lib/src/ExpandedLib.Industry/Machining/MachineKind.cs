using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Catalogues;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Machining;

/// <summary>Where a mounted piece is drawn on a machine.</summary>
/// <param name="Name">The name a step refers to.</param>
/// <param name="Origin">Offset from the block origin, voxels (16 to the metre).</param>
/// <param name="Rotation">Rotation about X, Y and Z, degrees.</param>
/// <param name="Scale">Uniform scale of the mounted piece. Above 0.</param>
public sealed record MachineAnchor(
  string Name,
  Vector3 Origin,
  Vector3 Rotation,
  float Scale
) {
  /// <summary>Name of the machine shape's element whose animated pose the mounted piece follows, as the job's clip
  /// poses it. The piece rides only when the machine tool draws it through its <c>BEBehaviorMotion</c>
  /// (<c>BlockEntityMachineTool.PieceByMotion</c>), and otherwise stands at rest in the chunk mesh. Null follows no
  /// element.</summary>
  public string? Parent { get; init; }

  /// <summary>The axis of the mounted piece's own shape along which it is even about the middle of its cell. The
  /// mirrored hand of a two-handed machine turns the piece by it, so that it lies as the drawn hand's mirror image. Z
  /// when not set.</summary>
  public EnumAxis EvenAlong { get; init; } = EnumAxis.Z;
}

/// <summary>Where one item is drawn when it is mounted, whichever step it is mounted for.</summary>
/// <param name="Item">Domain-qualified item code of the mounted piece.</param>
/// <param name="Anchor">Name of the <see cref="MachineAnchor"/> the piece is drawn at.</param>
/// <param name="Carrier">Shape asset location of a part drawn with the piece, at the same anchor and turning with it,
/// such as the carrier a lathe holds the piece in. Null draws the piece alone.</param>
public sealed record MachineMount(
  string Item,
  string Anchor,
  string? Carrier = null
) {
  /// <summary>The selection box of the mounted piece, voxels (16 to the metre) in the block's north frame, relative
  /// to the anchor's <see cref="MachineAnchor.Origin"/>; used instead of the hull of the piece's shape. Null takes the
  /// hull. Read only for the kind's <see cref="MachineKind.PieceControl"/>.</summary>
  public Cuboidf? Box { get; init; }

  /// <summary>Rotation about X, Y and Z, degrees, applied to this item after its anchor's own rotation, so that items
  /// whose shapes stand in different frames are drawn upright at one anchor. Zero adds none.</summary>
  public Vector3 Rotation { get; init; }

  /// <summary>Whether <paramref name="other"/> is the same mount, its box and rotation compared by value.</summary>
  public bool Equals(MachineMount? other) =>
    other is not null
    && Item == other.Item
    && Anchor == other.Anchor
    && Carrier == other.Carrier
    && Rotation == other.Rotation
    && (
      Box is null
        ? other.Box is null
        : other.Box is not null && Box.Equals(other.Box)
    );

  /// <summary>A hash of the item, anchor and carrier.</summary>
  public override int GetHashCode() => HashCode.Combine(Item, Anchor, Carrier);
}

/// <summary>The line a machine's mounted piece turns about while it cuts.</summary>
/// <param name="Axis">The axis the line runs along, in the block's own frame.</param>
/// <param name="Through">A point on the line, voxels (16 to the metre) from the block origin.</param>
/// <param name="DegreesPerSecond">The turn rate while the machine cuts, degrees a second. Above 0. Used when the
/// machine tool supplies no <see cref="BlockEntityMachineTool.SpindleAngleRad"/>.</param>
public sealed record MachineSpindle(
  EnumAxis Axis,
  Vector3 Through,
  float DegreesPerSecond
);

/// <summary>The working stroke of a machine whose jobs are counted in strokes, as its stroke clips draw it.</summary>
/// <param name="Turns">Turns of the drive one stroke takes. Above 0.</param>
/// <param name="Index">The part of the stroke clip at which a stroke is counted and an indexed piece moves on a tooth,
/// 0 inclusive to 1 exclusive: a moment of the way back, the tool clear of the piece.</param>
public sealed record MachineStroke(float Turns = 1f, float Index = 0f);

/// <summary>The envelope a piece must fit to be mounted for a step.</summary>
/// <param name="Across">Widest the piece may be across the cut axis, voxels. Above 0.</param>
/// <param name="Length">Longest it may be along the cut axis, voxels. Above 0.</param>
public sealed record MachineEnvelope(float Across, float Length);

/// <summary>One step a machine kind does.</summary>
/// <param name="Step">The cutting step, matching a <see cref="MachiningJob.Step"/>.</param>
/// <param name="Motion">The motion of the cut, which picks the material's specific energy.</param>
/// <param name="Power">Cut power at the kind's rated speed, W. Above 0.</param>
/// <param name="Tooling">The tool kind (<c>machinetool</c> kind) the step needs fitted.</param>
/// <param name="Anchor">Name of the <see cref="MachineAnchor"/> the piece is drawn at, or null.</param>
/// <param name="Envelope">The largest piece the step takes, or null when unchecked.</param>
public sealed record MachineKindStep(
  string Step,
  CutMotion Motion,
  float Power,
  string Tooling,
  string? Anchor,
  MachineEnvelope? Envelope
);

/// <summary>How a machine's cut is fed.</summary>
public enum MachineFeed {
  /// <summary>A player holds the machine's feed control while it cuts; <c>"held"</c>.</summary>
  Held,

  /// <summary>The machine cuts on its own once started; <c>"self"</c>.</summary>
  Self,
}

/// <summary>
/// One kind of machine tool: the steps it does, in the order a host picks between them, and how fast
/// its port turns. Built from a <c>config/jobmachines</c> file of the <c>machining</c> schema.
/// </summary>
/// <param name="Code">Domain-qualified code, e.g. <c>iiex:lathe</c>; one namespace across mods.</param>
/// <param name="RatedSpeed">Port speed at which each step's power is delivered, rad/s. Above 0.</param>
/// <param name="StandingNm">Torque the machine costs on its line while built, engaged or not, N*m. 0 or more.</param>
/// <param name="Anchors">The mount points, by name.</param>
/// <param name="Steps">The steps it does, in declaration order.</param>
/// <param name="Feed">Whether a player must hold the feed control for the cut to run. Defaults to <see cref="MachineFeed.Held"/>.</param>
/// <param name="Mounts">The anchor each named item is drawn at, read before its step's anchor. Null reads as none.</param>
/// <param name="Spindle">The line the mounted piece turns about while the machine cuts, or null when it stands still. The piece turns about it, and rides an anchor's <see cref="MachineAnchor.Parent"/>, only when the machine tool draws it through its <c>BEBehaviorMotion</c> (<c>BlockEntityMachineTool.PieceByMotion</c>), and otherwise stands at rest in the chunk mesh; with a parent the line is in the parent's posed frame.</param>
public sealed record MachineKind(
  string Code,
  float RatedSpeed,
  float StandingNm,
  IReadOnlyList<MachineAnchor> Anchors,
  IReadOnlyList<MachineKindStep> Steps,
  MachineFeed Feed = MachineFeed.Held,
  IReadOnlyList<MachineMount>? Mounts = null,
  MachineSpindle? Spindle = null
) {
  /// <summary>The anchor each named item is drawn at, read before its step's anchor; empty when the kind declares none.</summary>
  public IReadOnlyList<MachineMount> Mounts { get; init; } = Mounts ?? [];

  /// <summary>The id of the control whose selection boxes the mounted piece's box joins, or null for none. Json
  /// <c>pieceControl</c>.</summary>
  public string? PieceControl { get; init; }

  /// <summary>The stroke a job's <see cref="MachiningJob.Strokes"/> count; one turn of the drive, counted at the
  /// clip's start, when the kind declares none. Json <c>stroke</c>.</summary>
  public MachineStroke Stroke { get; init; } = new();

  /// <summary>The kind of the machine tool <paramref name="block"/> is one of: a <c>config/jobmachines</c> file of
  /// the <c>machining</c> schema whose <c>blocks</c> match it. Null for any other block.</summary>
  public static MachineKind? Of(Block? block) =>
    MachiningProgress.KindOf(
      JobRegistry.Shared,
      MachiningProgress.MachineOf(JobRegistry.Shared, block)?.Key
    );

  /// <summary>The step <paramref name="step"/> as this kind does it, or null when it does not.</summary>
  public MachineKindStep? StepOf(string? step) =>
    Steps.FirstOrDefault(s =>
      string.Equals(s.Step, step, StringComparison.OrdinalIgnoreCase)
    );
}

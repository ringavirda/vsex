using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.MechanicalPower;

/// <summary>
/// Turns parts of a block's shape on the angle of the "mpshaft" run that holds its nodes, one angle for every cell
/// of a run. The parts cast no shadow, are not drawn out of view and stand still past the player's
/// <c>motionpause</c> distance; the rest of the shape goes to the chunk mesh, and clips read <see cref="AngleRad"/>.
/// </summary>
/// <remarks>
/// Declared as <c>parts</c> in the behavior's properties, each an object of <c>elements</c> (shape element paths),
/// <c>slot</c> (default 0), <c>ratio</c> (default 1), <c>sign</c> (+1 or -1, default +1), <c>axis</c> (<c>x</c>,
/// <c>y</c> or <c>z</c>, default <c>z</c>) and <c>pivot</c> (voxels in shape space, default [8, 8, 8]). With no
/// <c>parts</c> the whole shape turns about z through the cell centre; <c>"parts": []</c> turns nothing, for a
/// block whose clips only read <see cref="AngleRad"/>. A part whose paths match no element is logged once and
/// stays in the chunk mesh. The run of each slot is written to the synced tree by the network when the layout of
/// the run changes.
/// </remarks>
[BlockEntityBehaviorRegister]
public class BEBehaviorTurningParts(BlockEntity blockentity)
  : BlockEntityBehavior(blockentity) {
  private const string RunKey = "turnRun";

  private IReadOnlyList<TurningPart> _parts = [new TurningPart(["*"])];
  private readonly Dictionary<byte, (NodeKey Anchor, float Ratio)> _runs = [];
  private readonly List<TurningInstance> _instances = [];

  /// <summary>The parts this block turns.</summary>
  public IReadOnlyList<TurningPart> Parts => _parts;

  internal IReadOnlyList<TurningInstance> Instances => _instances;

  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    if (properties?["parts"] is { Exists: true } declared)
      _parts = [.. declared.AsArray().Select(Parse)];
    Register();
  }

  /// <summary>Replaces the parts with <paramref name="parts"/>: on a client the instances are made again and the cell is drawn again.</summary>
  /// <param name="parts">The parts to turn; empty for none.</param>
  public void UseParts(IReadOnlyList<TurningPart> parts) {
    _parts = parts;
    if (Api is ICoreClientAPI) {
      Register();
      Blockentity.MarkDirty(true);
    }
  }

  /// <summary>The angle of the run holding the node at <paramref name="slot"/> as this node turns, in rad, folded to [0, 2 pi).</summary>
  /// <param name="slot">The node's slot in this cell.</param>
  /// <returns>0 on the server, before the first packet that names the run, and for a slot with no run.</returns>
  public float AngleRad(byte slot) => (float)Wrap(NodeAngle(slot));

  /// <summary>The angle of the run holding the node at <paramref name="slot"/> as this node turns, in rad, signed and unwrapped: the angle the cell is drawn at, before it is folded for <see cref="AngleRad"/>.</summary>
  /// <param name="slot">The node's slot in this cell.</param>
  /// <returns>0 on the server, before the first packet that names the run, and for a slot with no run.</returns>
  public double NodeAngleRad(byte slot) => NodeAngle(slot);

  internal double NodeAngle(byte slot) =>
    TryRun(slot, out _, out float ratio, out MpRunAngles.Run state)
      ? state.Angle * ratio
      : 0d;

  /// <summary>The speed of the node at <paramref name="slot"/> as the cell is drawn turning, in rad/s, signed.</summary>
  /// <param name="slot">The node's slot in this cell.</param>
  /// <returns>0 at rest, on the server, before the first packet that names the run, and for a slot with no run.</returns>
  public float SpeedRadS(byte slot) =>
    TryRun(slot, out _, out float ratio, out MpRunAngles.Run state)
      ? state.Speed * ratio
      : 0f;

  internal bool TryRun(
    byte slot,
    out NodeKey anchor,
    out float ratio,
    out MpRunAngles.Run state
  ) {
    state = null!;
    bool named = _runs.TryGetValue(slot, out var run);
    (anchor, ratio) = run;
    if (!named || Api is not ICoreClientAPI capi)
      return false;
    _angles ??= MpRunAngles.For(capi);
    return _angles.TryGet(anchor, out state);
  }

  private MpRunAngles? _angles;

  private MpLineCell? _lineCell;

  /// <summary>Gives the cell a part in the voice of its line: one loop for all the cells of a rigid run, at the point
  /// of the line nearest the player and at the speed of the cell there. Call it once the behavior is initialised; a
  /// second call replaces the first, and the cell leaves the line when its block is removed or unloaded. Does nothing
  /// on the server.</summary>
  /// <param name="sound">The line's sound; cells of one run with equal sounds share one voice.</param>
  /// <param name="axis">World axis the cell's shaft lies along.</param>
  /// <param name="slot">The node's slot in this cell.</param>
  public void SoundAsLine(MpLineSound sound, EnumAxis axis, byte slot = 0) {
    if (Api is not ICoreClientAPI capi)
      return;
    LeaveLine();
    _lineCell = new MpLineCell(this, sound, axis, slot);
    MpLineVoices.For(capi).Add(_lineCell);
  }

  private void LeaveLine() {
    if (_lineCell != null && Api is ICoreClientAPI capi)
      MpLineVoices.For(capi).Remove(_lineCell);
    _lineCell = null;
  }

  /// <summary>The anchor of each run named to this cell, one per slot, in no order; empty before the network names one.</summary>
  internal IEnumerable<NodeKey> RunAnchors =>
    _runs.Values.Select(r => r.Anchor);

  internal static double Wrap(double rad) =>
    rad - Math.Floor(rad / (2 * Math.PI)) * 2 * Math.PI;

  /// <summary>Names the run of the node at <paramref name="slot"/>; marks the cell dirty only when the run or the ratio changed.</summary>
  internal void SetRun(byte slot, NodeKey anchor, float ratio) {
    if (
      _runs.TryGetValue(slot, out var known)
      && known.Anchor.Equals(anchor)
      && known.Ratio == ratio
    )
      return;
    _runs[slot] = (anchor, ratio);
    Blockentity.MarkDirty();
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    var runs = new TreeAttribute();
    foreach (var (slot, (anchor, ratio)) in _runs) {
      var run = new TreeAttribute();
      SavedOffset.Write(run, "off", Blockentity.Pos, anchor.Pos);
      run.SetInt("sl", anchor.Slot);
      run.SetFloat("r", ratio);
      runs["s" + slot] = run;
    }
    tree[RunKey] = runs;
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldAccessForResolve
  ) {
    base.FromTreeAttributes(tree, worldAccessForResolve);
    _runs.Clear();
    if (tree[RunKey] is not ITreeAttribute runs)
      return;
    foreach (var (name, value) in runs) {
      if (value is not ITreeAttribute run || !name.StartsWith('s'))
        continue;
      // An older save holds the anchor's cell as the ints x, y and z, with no dimension.
      BlockPos cell =
        SavedOffset.Read(run, "off", Blockentity.Pos)
        ?? new BlockPos(
          run.GetInt("x"),
          run.GetInt("y"),
          run.GetInt("z"),
          Blockentity.Pos.dimension
        );
      _runs[byte.Parse(name[1..])] = (
        new NodeKey(cell, (byte)run.GetInt("sl")),
        run.GetFloat("r")
      );
    }
  }

  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    Unregister();
    LeaveLine();
  }

  public override void OnBlockUnloaded() {
    base.OnBlockUnloaded();
    Unregister();
    LeaveLine();
  }

  /// <summary>Adds the shape without the turning elements to the chunk and skips the block's own mesh; a block with no parts keeps its own mesh.</summary>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tesselator
  ) {
    if (Api is not ICoreClientAPI capi || _parts.Count == 0)
      return false;
    string[] turning = [.. _parts.SelectMany(p => p.Elements).Distinct()];
    if (
      ExMeshCache.GetOrCreate(
        capi,
        Block,
        "turningstill|" + string.Join(",", turning),
        () => BuildStill(tesselator, turning)
      ) is { } mesh
    )
      mesher.AddMeshData(mesh);
    return true;
  }

  private MeshData? BuildStill(ITesselatorAPI tesselator, string[] turning) {
    if (
      ExMeshCache.LoadShape(Api, ExMeshCache.ShapePathOf(Block))
      is not { } shape
    )
      return null;
    Shape still = ExShapeElements.Without(shape, turning);
    if (still.Elements.Length == 0)
      return null;
    tesselator.TesselateShape(
      Block,
      still,
      out MeshData mesh,
      new Vec3f(Block.Shape.rotateX, Block.Shape.rotateY, Block.Shape.rotateZ)
    );
    return mesh;
  }

  // The new meshes are held before the old are released, so a mesh both use is not tesselated again.
  private void Register() {
    if (Api is not ICoreClientAPI capi) {
      _instances.Clear();
      return;
    }
    TurningInstance[] old = [.. _instances];
    _instances.Clear();
    foreach (TurningPart part in _parts) {
      var instance = new TurningInstance(this, part);
      _instances.Add(instance);
      Draw(capi, instance);
    }
    Release(capi, old);
  }

  private void Unregister() {
    if (Api is ICoreClientAPI capi)
      Release(capi, _instances);
    _instances.Clear();
  }

  private void Draw(ICoreClientAPI capi, TurningInstance instance) {
    instance.MeshKey = MeshKey(instance.Part);
    MeshData? mesh = TurningMeshes.Take(
      capi,
      instance.MeshKey,
      Block,
      instance.Part.Elements
    );
    if (mesh == null || mesh.VerticesCount == 0)
      return;
    TurningPart part = instance.Part;
    BlockPos pos = Blockentity.Pos.Copy();
    instance.Drawn = new MotionPart(
      mesh,
      null,
      pos,
      TurnOf(
        new Vec3f(
          Block.Shape.rotateX,
          Block.Shape.rotateY,
          Block.Shape.rotateZ
        ),
        part
      ),
      MotionPart.PathOf(
        mesh,
        Enumerable.Range(0, 24).Select(i => Pose(part, i * Math.PI / 12))
      ),
      instance.Pose,
      new MotionLight(MotionView.For(capi), [pos])
    );
    MotionRenderer.For(capi).Add(instance.Drawn);
  }

  private static void Release(
    ICoreClientAPI capi,
    IEnumerable<TurningInstance> instances
  ) {
    foreach (TurningInstance instance in instances) {
      if (instance.Drawn != null)
        MotionRenderer.For(capi).Remove(instance.Drawn);
      TurningMeshes.Release(capi, instance.MeshKey);
    }
  }

  // What the instances that share a mesh share: the block's shape, the part's element paths and its textures.
  private string MeshKey(TurningPart part) {
    string textures =
      Block.Textures == null
        ? ""
        : string.Join(
          ",",
          Block
            .Textures.OrderBy(t => t.Key, StringComparer.Ordinal)
            .Select(t => t.Key + "=" + t.Value.Base)
        );
    return $"{Block.Shape.Base}|{string.Join(",", part.Elements.OrderBy(e => e, StringComparer.Ordinal))}|{textures}";
  }

  // A part's turn and frame in shape space, in voxels, as a row-vector matrix.
  internal static Matrix4x4 Pose(TurningPart part, double theta) {
    Vector3 pivot = part.Pivot is { } p
      ? new Vector3(p.X, p.Y, p.Z)
      : new Vector3(8f);
    float turn = (float)theta;
    Matrix4x4 pose = part.Axis switch {
      EnumAxis.X => Matrix4x4.CreateRotationX(turn, pivot),
      EnumAxis.Y => Matrix4x4.CreateRotationY(turn, pivot),
      _ => Matrix4x4.CreateRotationZ(turn, pivot),
    };
    if (part.Frame is not { } f)
      return pose;
    var frame = new Matrix4x4(
      f[0],
      f[1],
      f[2],
      f[3],
      f[4],
      f[5],
      f[6],
      f[7],
      f[8],
      f[9],
      f[10],
      f[11],
      f[12],
      f[13],
      f[14],
      f[15]
    );
    frame.Translation *= 16f;
    return pose
      * Matrix4x4.CreateTranslation(new Vector3(-8f))
      * frame
      * Matrix4x4.CreateTranslation(new Vector3(8f));
  }

  // A part's frame stands in place of the block's rotation.
  private static Vec3f TurnOf(Vec3f blockRotationDeg, TurningPart part) =>
    part.Frame == null ? blockRotationDeg : new Vec3f();

  /// <summary>
  /// The matrix a part is drawn with: the block's rotation about the cell centre (or the part's frame in its
  /// place), after <paramref name="theta"/> about the part's axis through its pivot.
  /// </summary>
  /// <param name="offset">Where the cell corner stands, in blocks.</param>
  /// <param name="blockRotationDeg">The block shape's rotateX, rotateY and rotateZ in degrees.</param>
  /// <param name="part">The part, for its axis, pivot and frame.</param>
  /// <param name="theta">Turn in rad.</param>
  /// <returns>16 floats, column-major, in blocks.</returns>
  internal static float[] Compose(
    Vec3f offset,
    Vec3f blockRotationDeg,
    TurningPart part,
    double theta
  ) {
    Matrix4x4 moved = Pose(part, theta);
    moved.Translation /= 16f;
    Matrix4x4 m = moved * MotionPart.Turned(TurnOf(blockRotationDeg, part));
    return
    [
      m.M11,
      m.M12,
      m.M13,
      m.M14,
      m.M21,
      m.M22,
      m.M23,
      m.M24,
      m.M31,
      m.M32,
      m.M33,
      m.M34,
      m.M41 + offset.X,
      m.M42 + offset.Y,
      m.M43 + offset.Z,
      m.M44,
    ];
  }

  private static TurningPart Parse(JsonObject part) =>
    new(
      part["elements"].AsArray<string>() ?? ["*"],
      (byte)part["slot"].AsInt(0),
      part["ratio"].AsFloat(1f),
      part["sign"].AsInt(1) < 0 ? -1 : 1,
      part["axis"].AsString("z").ToLowerInvariant() switch {
        "x" => EnumAxis.X,
        "y" => EnumAxis.Y,
        _ => EnumAxis.Z,
      },
      part["pivot"].AsArray<float>() is { Length: 3 } p
        ? new Vec3f(p[0], p[1], p[2])
        : null
    );
}

/// <summary>One part of one block as it is drawn.</summary>
internal sealed class TurningInstance(
  BEBehaviorTurningParts owner,
  TurningPart part
) {
  public TurningPart Part => part;

  /// <summary>The key of the mesh the instance holds.</summary>
  public string MeshKey { get; set; } = "";

  /// <summary>The part the motion renderer draws; null when the elements give no mesh.</summary>
  public MotionPart? Drawn { get; set; }

  /// <summary>The part's angle in rad in [0, 2 pi): the run's angle times the node's ratio, the part's ratio and its sign.</summary>
  public double Theta =>
    BEBehaviorTurningParts.Wrap(
      owner.NodeAngle(part.Slot) * part.Ratio * part.Sign
    );

  private Matrix4x4 _pose;
  private double _posedAt = double.NaN;

  /// <summary>The part's pose at <see cref="Theta"/>, built again only when the angle has changed.</summary>
  public Matrix4x4 Pose() {
    double theta = Theta;
    if (theta != _posedAt) {
      _posedAt = theta;
      _pose = BEBehaviorTurningParts.Pose(part, theta);
    }
    return _pose;
  }
}

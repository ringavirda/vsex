using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Motion;

// The elements the drawn meshes hold (null for the whole shape) and leave out, and each moving part with the
// transform its pose gives now, as ShapeMotion.Pose.
internal sealed record MotionDrawn(
  string[]? Elements,
  IReadOnlyList<string> Hidden,
  IReadOnlyList<(string Element, string Path, Matrix4x4 Pose)> Parts
);

/// <summary>Draws a machine's moving parts and what it carries, at the pose its own state gives, and answers as its
/// <see cref="IMotionSource"/>. The entity calls <see cref="Drive"/> from its <c>Initialize</c> and
/// <see cref="Refresh"/> when what is drawn changes; a change of pose alone needs no call. Nothing is
/// saved.</summary>
/// <remarks>Registered as <c>Motion</c>. A built stage is followed by itself. On a client the behaviour adds the still
/// body to the chunk mesh and keeps the block's own mesh out of it, so the block's <c>drawtype</c> has to be one
/// whose chunk asks its entity to tesselate, as <c>json</c> does. A change of the still body asks for a redraw of the
/// chunk, and the parts that go with it replace the drawn ones once the chunk has been given that body. Body and parts
/// stand turned and offset as the block's shape says. With <see cref="MotionSetup.OwnBody"/> the entity draws the
/// still body and the parts alone are drawn here. On leaving the world everything drawn is given up. The boxes of
/// a layout's moving parts ask the entity first and then its behaviours, so an entity that is itself an
/// <see cref="IMotionSource"/> answers in this behaviour's place.</remarks>
[BlockEntityBehaviorRegister("Motion", PrefixModId = false)]
public class BEBehaviorMotion(BlockEntity blockentity)
  : BlockEntityBehavior(blockentity),
    IMotionSource {
  private const int SpinSteps = 12;

  // An eased weight this near its end is taken as there.
  private const float EasedOut = 0.0001f;

  // Elapsed, Weight and Stopped are changed in place; the other members never change.
  private sealed class Playing(
    string clip,
    int frames,
    float seconds,
    float from,
    bool hold,
    float easeIn,
    float easeOut,
    float weight,
    float to = 1f
  ) {
    internal volatile float Elapsed;
    internal volatile float Weight = weight;
    internal volatile bool Stopped;

    internal string Clip => clip;

    internal bool Hold => hold;

    internal float EaseIn => easeIn;

    internal float EaseOut => easeOut;

    internal float Fraction =>
      seconds <= 0f ? to
      : from <= to ? Math.Min(to, from + Elapsed / seconds)
      : Math.Max(to, from - Elapsed / seconds);

    internal MotionClip Now =>
      new(clip, Fraction * Math.Max(frames - 1, 0), Weight);
  }

  // The set the chunk is to show and its body turned as the block; made on the main thread, read by the tesselation
  // thread.
  private sealed record Still(PartMeshSet? Set, MeshData? Body);

  private sealed record Drawing(
    PartMeshLease? Lease,
    PartMeshSpec? Spec,
    List<MotionPart> Parts,
    List<MultiTextureMeshRef> Uploads,
    IReadOnlyList<LayoutMovingPart> Moving
  ) : IDisposable {
    // The block is no longer the one built from: the parts keep their last pose.
    internal bool Held { get; set; }

    // The parts are out of the renderer by now.
    public void Dispose() {
      foreach (MultiTextureMeshRef upload in Uploads)
        upload.Dispose();
      Lease?.Dispose();
    }
  }

  private MotionSetup _setup = new();

  // Replaced whole, so a physics thread reads one set of plays.
  private volatile Playing[] _plays = [];

  // What the drawn poses are computed from, and what was read for the next; _version counts its changes.
  private readonly List<MotionClip> _clips = [];
  private readonly List<MotionClip> _readClips = [];
  private readonly List<MotionOffset> _offsets = [];
  private readonly List<MotionOffset> _readOffsets = [];
  private int _version;
  private bool _read;

  private MotionRenderer? _renderer;
  private ExRightClickConstructable? _construction;
  private Drawing _drawing = new(null, null, [], [], []);
  private Drawing? _next;
  private volatile Still _still = new(null, null);
  private volatile Still? _given;
  private IDisposable? _warm;

  // The cut being waited for, while the block's own mesh stands for the machine.
  private IDisposable? _bake;
  private string? _bakeKey;
  private bool _bakeFailed;
  private volatile bool _standsIn;
  private Block? _builtFor;
  private IReadOnlyList<MotionAttachment> _carried = [];

  /// <summary>The parts and carried meshes given to the renderer.</summary>
  internal IReadOnlyList<MotionPart> Parts => _drawing.Parts;

  // What the renderer holds; null until the chunk has taken the body of a shape.
  internal MotionDrawn? Shown {
    get {
      Drawing drawing = _drawing;
      if (drawing is not { Lease.Set: { } set, Spec: { } spec })
        return null;
      return new(
        spec.Drawn,
        spec.Hidden,
        [
          .. set.Parts.SelectMany(part =>
            drawing
              .Parts.Where(p => ReferenceEquals(p.Mesh, part.Mesh))
              .Select(p => (part.Element, part.Path, p.Moved()))
          ),
        ]
      );
    }
  }

  /// <summary>True on a client from <see cref="Drive"/> until the block goes: the block's shape is this behaviour's
  /// to draw.</summary>
  internal bool Draws => _renderer != null;

  /// <summary>Takes what the machine states and, on a client, draws it once the chunk has taken the still body. Call
  /// once, from the block entity's <c>Initialize</c>, on either side.</summary>
  /// <param name="setup">What the machine states.</param>
  /// <exception cref="ArgumentException">On a client: an attachment names an element the shape does not
  /// have.</exception>
  public void Drive(MotionSetup setup) {
    _setup = setup;
    if (Api is not ICoreClientAPI capi || Blockentity.IsOverAir())
      return;
    if (_renderer == null) {
      _renderer = MotionRenderer.For(capi);
      _renderer.Stepped += Step;
      capi.Event.LeaveWorld += Release;
      _construction = Blockentity.GetBehavior<ExRightClickConstructable>();
      if (_construction != null)
        _construction.OnShapeChanged += OnShapeChanged;
    }
    Refresh();
  }

  /// <summary>Asks the machine again for its hidden elements and attachments and takes the block's built stage.
  /// What is unchanged is kept, and a pose and a clip in play go on where they stand. A changed still body asks for a
  /// redraw of the chunk, and what was drawn stays until the chunk has been given the new body; attachments that
  /// change alone are drawn at once. Call on the main thread; does nothing on a server or before
  /// <see cref="Drive"/>.</summary>
  /// <exception cref="ArgumentException">An attachment names an element the shape does not have; what was drawn
  /// stays.</exception>
  public void Refresh() {
    if (Api is not ICoreClientAPI capi || _renderer == null)
      return;
    PartMeshSpec spec = Spec(_construction?.shape?.SelectiveElements);
    PartMeshes meshes = PartMeshes.Of(capi);
    IReadOnlyList<MotionAttachment> carried =
      _setup.Attachments?.Invoke() ?? [];
    if (BlockMeshStandsIn(meshes, spec, carried)) {
      Await(capi, meshes, spec);
      return;
    }
    PartMeshLease? lease = meshes.Acquire(spec);
    if (
      lease?.Set == (_next ?? _drawing).Lease?.Set
      && _builtFor == Blockentity.Block
      && carried.SequenceEqual(_carried)
    ) {
      lease?.Dispose();
      return;
    }
    bool exchanged = _builtFor != Blockentity.Block;
    // A pose asked of the old parts with the new block's state may name elements their shape lacks.
    if (exchanged)
      _drawing.Held = true;

    var next = new Drawing(lease, spec, [], [], Moving);
    try {
      if (Poses() is { } motion)
        Make(capi, motion, lease?.Set, carried, next);
    } catch {
      next.Dispose();
      throw;
    }
    _builtFor = Blockentity.Block;
    _carried = [.. carried];
    _read = false;
    _next?.Dispose();
    _next = next;
    bool redraw = false;
    if (exchanged || _still.Set != lease?.Set) {
      if (_setup.OwnBody)
        _given = _still = new Still(lease?.Set, null);
      else {
        _still = new Still(lease?.Set, Turned(lease?.Set));
        redraw = true;
      }
    }
    // After _still, which the tesselation thread reads second, and before the redraw it asks for.
    EndStandIn();
    if (redraw)
      capi.World.BlockAccessor.MarkBlockDirty(Blockentity.Pos);
    Show();
  }

  // True when nothing is drawn yet and the block's own mesh, built at world load, is what this would draw with its
  // parts at rest.
  private bool BlockMeshStandsIn(
    PartMeshes meshes,
    PartMeshSpec spec,
    IReadOnlyList<MotionAttachment> carried
  ) =>
    !_bakeFailed
    && !_setup.OwnBody
    && _next == null
    && _drawing.Lease == null
    && carried.Count == 0
    && spec.Textures == null
    && spec.Hidden.Count == 0
    && SameElements(spec.Drawn, Blockentity.Block.Shape.SelectiveElements)
    && !meshes.Holds(spec)
    && PoseAtRest();

  // The shape is read only while a clip or a turn or shift of an offset is stated.
  private bool PoseAtRest() {
    MotionState state = Present();
    if (
      state.Clips.Count == 0
      && state.Offsets.All(o => o.Offset == default && o.Degrees == default)
    )
      return true;
    return Poses()?.AtRest(state) ?? true;
  }

  // A block's shape may list one element twice.
  private static bool SameElements(string[]? drawn, string[]? own) =>
    drawn == null || own == null
      ? drawn == own
      : drawn.ToHashSet().SetEquals(own);

  private void Await(ICoreClientAPI capi, PartMeshes meshes, PartMeshSpec spec) {
    string key = spec.Key;
    if (_bakeKey == key)
      return;
    _bake?.Dispose();
    _bakeKey = key;
    _standsIn = true;
    capi.World.BlockAccessor.MarkBlockDirty(Blockentity.Pos);
    _bake = meshes.Bake(
      spec,
      made => {
        _bakeKey = null;
        _bakeFailed = !made;
        Refresh();
      }
    );
  }

  private void EndStandIn() {
    _bake?.Dispose();
    _bake = null;
    _bakeKey = null;
    _standsIn = false;
  }

  /// <summary>Adds the still body to the chunk mesh and keeps the block's own mesh out of it. Runs on the tesselation
  /// thread.</summary>
  /// <returns>False, with nothing added, on a server, before <see cref="Drive"/>, once the block is gone or with
  /// <see cref="MotionSetup.OwnBody"/>.</returns>
  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tessThreadTesselator
  ) {
    if (!Draws || _setup.OwnBody)
      return false;
    if (_standsIn) {
      if (
        Api is ICoreClientAPI capi
        && capi.TesselatorManager.GetDefaultBlockMesh(Blockentity.Block)
          is { } own
      )
        mesher.AddMeshData(own);
      return true;
    }
    Still still = _still;
    if (still.Body is { } body)
      mesher.AddMeshData(body);
    if (!BodySections.AsksForCell(mesher))
      _given = still;
    return true;
  }

  /// <summary>Makes the meshes of every construction and refit stage ahead of the click that shows it, and holds them until
  /// the block goes. A second call starts over. Does nothing on a server, before <see cref="Drive"/> or on a block
  /// without a construction.</summary>
  /// <param name="perTick">Stages built at each tick, 40 ms apart; less than 1 is read as 1.</param>
  public void WarmStages(int perTick = 1) {
    if (
      Api is not ICoreClientAPI capi
      || _renderer == null
      || _construction == null
    )
      return;
    _warm?.Dispose();
    _warm = PartMeshes
      .Of(capi)
      .Warm(
        // Its elements are each stage's own, composed by the warm.
        Spec(null, composed: false),
        _construction.Construction.Stages,
        _setup.Compose,
        perTick,
        _setup.Textures,
        _construction.RefittedStages()
      );
  }

  /// <summary>Runs a clip by itself from a place in it to its end, on top of what the machine states. It stands
  /// still while the game is paused. A clip already in play starts over from <paramref name="from"/>; with
  /// <paramref name="easeIn"/> above 0 it keeps the weight it shows at. Does nothing on a server.</summary>
  /// <param name="clip">Animation code, in any case; one the shape lacks shows nothing.</param>
  /// <param name="seconds">What the whole clip takes, first frame to last; 0 or less shows the end at once.</param>
  /// <param name="from">Where it starts, 0 for the first frame to 1 for the last; clamped.</param>
  /// <param name="hold">True to stay on the last frame until <see cref="Stop"/>, false to drop the clip on
  /// reaching it.</param>
  /// <param name="easeIn">Share of the weight still missing that is gained each second, so the clip comes in from
  /// the rest place; 0 or less shows it whole at once.</param>
  /// <param name="easeOut">Share of the weight lost each second once the clip is stopped, where it then stands, or
  /// has reached its end without <paramref name="hold"/>; 0 or less takes it off at once.</param>
  public void Play(
    string clip,
    float seconds,
    float from = 0f,
    bool hold = true,
    float easeIn = 0f,
    float easeOut = 0f
  ) {
    if (Api is not ICoreClientAPI)
      return;
    var play = new Playing(
      clip,
      Poses()?.Frames(clip) ?? 0,
      seconds,
      Math.Clamp(from, 0f, 1f),
      hold,
      easeIn,
      easeOut,
      easeIn > 0f ? Find(clip)?.Weight ?? 0f : 1f
    );
    _plays = [.. _plays.Where(p => !Same(p.Clip, clip)), play];
    _read = false;
  }

  /// <summary>Moves a clip from where it stands to a place in it and holds it there, forward or back, as a lever
  /// thrown and taken back on one clip; one not in play, or stopped, starts from its first frame. It stands still
  /// while the game is paused. Does nothing on a server.</summary>
  /// <param name="clip">Animation code, in any case; one the shape lacks shows nothing.</param>
  /// <param name="to">Where it goes, 0 for the first frame to 1 for the last; clamped.</param>
  /// <param name="seconds">What the whole clip takes, first frame to last; 0 or less shows the place at once.</param>
  public void MoveTo(string clip, float to, float seconds) {
    if (Api is not ICoreClientAPI)
      return;
    var play = new Playing(
      clip,
      Poses()?.Frames(clip) ?? 0,
      seconds,
      Played(clip) ?? 0f,
      hold: true,
      easeIn: 0f,
      easeOut: 0f,
      weight: 1f,
      Math.Clamp(to, 0f, 1f)
    );
    _plays = [.. _plays.Where(p => !Same(p.Clip, clip)), play];
    _read = false;
  }

  /// <summary>Takes a clip off at once and plays the one that keys the same swing in the opposite order from the same
  /// place, as a cover clicked shut half way open. With the first clip not in play or arrived the second runs
  /// whole.</summary>
  /// <param name="playing">The clip to take off, whatever its <c>easeOut</c>.</param>
  /// <param name="back">The clip to play.</param>
  /// <param name="seconds">As in <see cref="Play"/>.</param>
  /// <param name="hold">As in <see cref="Play"/>.</param>
  public void TurnBack(
    string playing,
    string back,
    float seconds,
    bool hold = true
  ) {
    float from = 1f - (Played(playing) ?? 1f);
    _plays = [.. _plays.Where(p => !Same(p.Clip, playing))];
    Play(back, seconds, from, hold);
  }

  /// <summary>Plays a clip and holds it, as a door thrown the other way: <see cref="TurnBack"/> from
  /// <paramref name="opposite"/>, so a throw caught mid way goes back from where it stands. Does nothing while
  /// <paramref name="clip"/> is in play.</summary>
  /// <param name="clip">The clip to play, as in <see cref="Play"/>.</param>
  /// <param name="opposite">The clip that holds the other end, keying the same swing in the opposite order.</param>
  /// <param name="seconds">What the whole swing takes, as in <see cref="Play"/>.</param>
  public void Throw(string clip, string opposite, float seconds) {
    if (Played(clip) == null)
      TurnBack(opposite, clip, seconds);
  }

  /// <summary>Plays a clip and holds it for a swing whose two ways are not timed alike: an
  /// <paramref name="opposite"/> in play is taken off and <paramref name="clip"/> starts where the element stands
  /// nearest to where it was; with none in play, or a <paramref name="clip"/> the shape lacks,
  /// <paramref name="clip"/> runs whole. Does nothing while <paramref name="clip"/> is in play.</summary>
  /// <param name="clip">The clip to play, as in <see cref="Play"/>.</param>
  /// <param name="opposite">The clip that holds the other end.</param>
  /// <param name="seconds">What the whole of <paramref name="clip"/> takes, as in <see cref="Play"/>.</param>
  /// <param name="element">The element both clips swing, by name or path from the shape's root.</param>
  /// <exception cref="ArgumentException">An opposite is in play and the shape has no such element.</exception>
  public void Throw(string clip, string opposite, float seconds, string element) {
    if (Played(clip) != null)
      return;
    float from = Find(opposite) is { } caught
      ? Nearest(clip, caught.Now, element)
      : 0f;
    _plays = [.. _plays.Where(p => !Same(p.Clip, opposite))];
    Play(clip, seconds, from);
  }

  // The place in the clip, in steps of a tenth of a frame, that puts the element nearest to where `now` has it.
  private float Nearest(string clip, MotionClip now, string element) {
    if (Poses() is not { } poses)
      return 0f;
    int last = Math.Max(poses.Frames(clip) - 1, 1);
    Matrix4x4 at = poses.Pose(new MotionState([now]), element);
    float best = 0f;
    float gap = float.MaxValue;
    for (int step = 0; step <= last * 10; step++) {
      float frame = step / 10f;
      float apart = Apart(
        at,
        poses.Pose(new MotionState([new MotionClip(clip, frame)]), element)
      );
      if (apart < gap) {
        gap = apart;
        best = frame;
      }
    }
    return best / last;
  }

  // Squared distance summed over four points a block apart, so a turn and a shift both count.
  private static float Apart(Matrix4x4 a, Matrix4x4 b) {
    float sum = 0f;
    foreach (
      Vector3 point in (Vector3[])
        [
          Vector3.Zero,
          16f * Vector3.UnitX,
          16f * Vector3.UnitY,
          16f * Vector3.UnitZ,
        ]
    )
      sum += Vector3.DistanceSquared(
        Vector3.Transform(point, a),
        Vector3.Transform(point, b)
      );
    return sum;
  }

  /// <summary>Takes a clip started by <see cref="Play"/> off, at once or as its <c>easeOut</c> says; one not in
  /// play is ignored.</summary>
  /// <param name="clip">Animation code, in any case.</param>
  public void Stop(string clip) {
    Playing[] plays = _plays;
    foreach (Playing play in plays)
      if (Same(play.Clip, clip) && play.EaseOut > 0f)
        play.Stopped = true;
    _plays = [.. plays.Where(p => !Same(p.Clip, clip) || p.Stopped)];
    _read = false;
  }

  /// <summary>Where a clip in play stands, 0 for its first frame to 1 for its last, or null when it is not in play or
  /// is stopped. A clip easing out past its end answers 1.</summary>
  /// <param name="clip">Animation code, in any case.</param>
  public float? Played(string clip) =>
    Find(clip) is { Stopped: false } play ? play.Fraction : null;

  /// <summary>Where an element stands now, its clips, offsets, layout values and ancestors included, whether or
  /// not it is drawn. On a server the clips in play are not in it.</summary>
  /// <param name="element">The element's name, or its path from the shape's root.</param>
  /// <returns>The transform from the element's rest place, in voxels of the shape's frame facing north, as
  /// <see cref="ShapeMotion.Pose"/>; identity when the block's shape is absent.</returns>
  /// <exception cref="ArgumentException">The shape has no such element.</exception>
  public Matrix4x4 PoseOf(string element) =>
    Poses()?.Pose(Present(), element) ?? Matrix4x4.Identity;

  /// <inheritdoc />
  public MotionState? Motion => WithPlays(_setup.State?.Invoke());

  /// <inheritdoc />
  public MotionState? PreviousMotion =>
    _setup.PreviousState is { } before ? WithPlays(before()) : Motion;

  /// <inheritdoc />
  public float? MotionValue(string name) => _setup.Values?.Invoke(name);

  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    Release();
  }

  public override void OnBlockUnloaded() {
    base.OnBlockUnloaded();
    Release();
  }

  private static bool Same(string a, string b) =>
    string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  // A loop: a machine may ask each drawn frame, and a closure would be allocated each time.
  private Playing? Find(string clip) {
    foreach (Playing play in _plays)
      if (Same(play.Clip, clip))
        return play;
    return null;
  }

  private IReadOnlyList<LayoutMovingPart> Moving =>
    MovingBoxes.Of(Blockentity.Block);

  private ShapeMotion? Poses() =>
    ShapeMotion.Of(
      ExMeshCache.ShapePathOf(Blockentity.Block),
      path => ExMeshCache.SharedShape(Api, path)
    );

  private MotionState? WithPlays(MotionState? state) {
    Playing[] plays = _plays;
    return plays.Length == 0
      ? state
      : new MotionState(
        [.. state?.Clips ?? [], .. plays.Select(p => p.Now)],
        state?.Offsets
      );
  }

  private MotionState Present() =>
    MovingBoxes.Compose(Moving, Motion, part => MotionValue(part.Value!));

  private PartMeshSpec Spec(string[]? stage, bool composed = true) =>
    new(Blockentity.Block) {
      Elements =
        composed && _setup.Compose is { } compose ? compose(stage) : stage,
      Hidden =
      [
        .. _setup.Hidden?.Invoke() ?? [],
        .. (Blockentity.Block as IUndrawnElements)?.Undrawn(Api.World) ?? [],
      ],
      Sourced =
      [
        .. _setup.Sourced,
        .. Moving
          .Where(p =>
            p.Source is LayoutMotionSource.Value or LayoutMotionSource.Spin
          )
          .Select(p => p.Element!),
      ],
      Textures = _setup.Textures?.Invoke(),
    };

  private void Make(
    ICoreClientAPI capi,
    ShapeMotion motion,
    PartMeshSet? set,
    IReadOnlyList<MotionAttachment> carriedNow,
    Drawing drawing
  ) {
    Block block = Blockentity.Block;
    BlockPos pos = Blockentity.Pos.Copy();
    var turn = new Vec3f(
      block.Shape.rotateX,
      block.Shape.rotateY,
      block.Shape.rotateZ
    );
    BlockPos[] footprint = MegablockFootprint.Of(block) is { } mega
      ? [pos, .. mega.ReservedCellsAt(Api.World, pos).Select(c => c.Pos)]
      : [pos];
    var view = MotionView.For(capi);
    List<List<MotionState>>? sources = null;
    object? layout = BlockLayouts.Of(block);

    void Part(
      MeshData mesh,
      MultiTextureMeshRef upload,
      Cuboidf reach,
      System.Func<Matrix4x4> pose,
      System.Func<MotionGlow?>? glow,
      bool workItem = false
    ) =>
      drawing.Parts.Add(
        new MotionPart(
          mesh,
          upload,
          pos,
          turn,
          reach,
          Until(drawing, pose),
          new MotionLight(view, footprint),
          Offset(),
          glow,
          workItem
        )
      );

    // A sourced element goes wherever the machine says: what is on it is widened by the largest side of all of it.
    Cuboidf Loose(string element, Cuboidf reach) {
      foreach (string sourced in _setup.Sourced) {
        if (!motion.Under(element, sourced))
          continue;
        Cuboidf whole = reach;
        foreach (MeshPart on in set?.Parts ?? [])
          if (motion.Under(on.Path, sourced))
            whole = Joined(whole, MotionPart.PathOf(on.Mesh, []));
        reach = Widened(reach, whole);
      }
      return reach;
    }

    foreach (MeshPart part in set?.Parts ?? []) {
      if (!set!.Reaches.TryGetValue((layout, part.Path), out Cuboidf? reach))
        set.Reaches[(layout, part.Path)] = reach = Loose(
          part.Path,
          motion.Swept(
            MotionPart.PathOf(part.Mesh, []),
            part.Path,
            sources ??= Sources(motion)
          )
        );
      Part(
        part.Mesh,
        part.Ref,
        reach,
        Posed(motion, part.Path),
        _setup.Glow is { } glow ? () => glow(part.Path) : null
      );
    }

    foreach (MotionAttachment carried in carriedNow) {
      Matrix4x4 Placed() => carried.Place?.Invoke() ?? Matrix4x4.Identity;
      MultiTextureMeshRef upload = capi.Render.UploadMultiTextureMesh(
        carried.Mesh
      );
      drawing.Uploads.Add(upload);
      Cuboidf? reach = carried.Reach;
      if (reach == null) {
        reach = MotionPart.PathOf(carried.Mesh, [Placed()]);
        if (carried.Element is { } rides)
          reach = Loose(
            rides,
            motion.Swept(reach, rides, sources ??= Sources(motion))
          );
      }
      System.Func<Matrix4x4> pose = Placed;
      if (carried.Element is { } element) {
        System.Func<Matrix4x4> ridden = Posed(motion, element);
        pose = () => Placed() * ridden();
      }
      Part(carried.Mesh, upload, reach, pose, carried.Glow, carried.WorkItem);
    }
  }

  private static System.Func<Matrix4x4> Until(
    Drawing drawing,
    System.Func<Matrix4x4> pose
  ) {
    Matrix4x4 last = Matrix4x4.Identity;
    return () => drawing.Held ? last : last = pose();
  }

  // The element's pose, computed only when what it is computed from has changed.
  private System.Func<Matrix4x4> Posed(ShapeMotion motion, string element) {
    int at = -1;
    Matrix4x4 pose = Matrix4x4.Identity;
    return () => {
      int version = Version();
      if (version != at) {
        pose = motion.Pose(_clips, _offsets, element);
        at = version;
      }
      return pose;
    };
  }

  // Reads the machine once a frame. Allocates nothing once its lists have grown.
  private int Version() {
    if (_read)
      return _version;
    _read = true;
    _readClips.Clear();
    _readOffsets.Clear();
    if (_setup.State?.Invoke() is { } state) {
      for (int i = 0; i < state.Clips.Count; i++)
        _readClips.Add(state.Clips[i]);
      for (int i = 0; i < state.Offsets.Count; i++)
        _readOffsets.Add(state.Offsets[i]);
    }
    Playing[] plays = _plays;
    foreach (Playing play in plays)
      _readClips.Add(play.Now);
    IReadOnlyList<LayoutMovingPart> moving = (_next ?? _drawing).Moving;
    for (int i = 0; i < moving.Count; i++) {
      LayoutMovingPart part = moving[i];
      if (
        part.Source is LayoutMotionSource.Value or LayoutMotionSource.Spin
        && MotionValue(part.Value!) is { } value
      )
        _readOffsets.Add(MovingBoxes.Offset(part, value));
    }
    bool changed = Differs(_readClips, _clips);
    changed |= Differs(_readOffsets, _offsets);
    if (changed)
      _version++;
    return _version;
  }

  // Takes `from` into `to`; true when that changed it.
  private static bool Differs<T>(List<T> from, List<T> to)
    where T : IEquatable<T> {
    bool same = from.Count == to.Count;
    for (int i = 0; same && i < from.Count; i++)
      same = from[i].Equals(to[i]);
    if (same)
      return false;
    to.Clear();
    for (int i = 0; i < from.Count; i++)
      to.Add(from[i]);
    return true;
  }

  // What a part is culled over, one list a thing that moves alone: each clip's frames, each value part's way between
  // its ends and each spin part's turn, angles in steps.
  private List<List<MotionState>> Sources(ShapeMotion motion) {
    List<List<MotionState>> sources =
    [
      .. motion.Clips.Select(clip =>
        Enumerable
          .Range(0, motion.Frames(clip))
          .Select(frame => MotionState.At(clip, frame))
          .ToList()
      ),
    ];
    const float Step = 360f / SpinSteps;
    IReadOnlyList<LayoutMovingPart> moving = Moving;
    foreach (LayoutMovingPart part in moving) {
      IEnumerable<float> values = [];
      if (part.Source == LayoutMotionSource.Spin)
        values = Enumerable
          .Range(0, SpinSteps)
          .Select(i => i * Step / part.Ratio);
      else if (part.Source == LayoutMotionSource.Value) {
        (float from, float to) = (part.From!.Value.Value, part.To!.Value.Value);
        float turned = Math.Abs(part.To.Value.At - part.From.Value.At);
        int steps = part.Slides
          ? 1
          : Math.Max(1, (int)Math.Ceiling(turned / Step));
        values = Enumerable
          .Range(0, steps + 1)
          .Select(i => from + (to - from) * i / steps);
      }
      List<MotionState> states =
      [
        .. values.Select(value =>
          MovingBoxes.Compose(
            moving,
            null,
            p => p.Value == part.Value ? value : null
          )
        ),
      ];
      if (states.Count > 0)
        sources.Add(states);
    }
    return sources;
  }

  private Vec3f Offset() {
    CompositeShape shape = Blockentity.Block.Shape;
    return new Vec3f(shape.offsetX, shape.offsetY, shape.offsetZ);
  }

  private static Cuboidf Joined(Cuboidf a, Cuboidf b) =>
    new(
      Math.Min(a.X1, b.X1),
      Math.Min(a.Y1, b.Y1),
      Math.Min(a.Z1, b.Z1),
      Math.Max(a.X2, b.X2),
      Math.Max(a.Y2, b.Y2),
      Math.Max(a.Z2, b.Z2)
    );

  private static Cuboidf Widened(Cuboidf box, Cuboidf whole) {
    float by = Math.Max(whole.XSize, Math.Max(whole.YSize, whole.ZSize));
    return new Cuboidf(
      box.X1 - by,
      box.Y1 - by,
      box.Z1 - by,
      box.X2 + by,
      box.Y2 + by,
      box.Z2 + by
    );
  }

  private MeshData? Turned(PartMeshSet? set) {
    if (set == null || set.Body.VerticesCount == 0)
      return null;
    CompositeShape shape = Blockentity.Block.Shape;
    Vec3f offset = Offset();
    return set
      .Body.Clone()
      .Rotate(
        new Vec3f(0.5f, 0.5f, 0.5f),
        shape.rotateX * GameMath.DEG2RAD,
        shape.rotateY * GameMath.DEG2RAD,
        shape.rotateZ * GameMath.DEG2RAD
      )
      .Translate(offset.X, offset.Y, offset.Z);
  }

  // Puts the waiting parts in place of the drawn ones, once the chunk has the body that goes with them.
  private void Show() {
    if (_next is not { } next || _given != _still)
      return;
    // The new ones first: a mesh both hold keeps its place in the renderer.
    foreach (MotionPart part in next.Parts)
      _renderer?.Add(part);
    Drop();
    _drawing = next;
    _next = null;
  }

  private void Step(float dt) {
    _read = false;
    // A clip played or a state moved since the stand-in was taken.
    if (_standsIn && !PoseAtRest())
      Refresh();
    Show();
    Playing[] plays = _plays;
    bool ended = false;
    foreach (Playing play in plays) {
      bool leaving = Leaving(play);
      if (!play.Stopped)
        play.Elapsed += dt;
      if (!leaving) {
        float weight =
          play.Weight + (1f - play.Weight) * Math.Min(1f, play.EaseIn * dt);
        play.Weight = 1f - weight < EasedOut ? 1f : weight;
      } else
        play.Weight -= play.Weight * Math.Min(1f, play.EaseOut * dt);
      ended |= Gone(play);
    }
    if (ended)
      _plays = [.. plays.Where(p => !Gone(p))];
  }

  private static bool Leaving(Playing play) =>
    play.Stopped || (!play.Hold && play.Fraction >= 1f);

  private static bool Gone(Playing play) =>
    Leaving(play) && (play.EaseOut <= 0f || play.Weight < EasedOut);

  private void OnShapeChanged(CompositeShape shape) => Refresh();

  // Out of the renderer before the meshes are given up.
  private void Drop() {
    foreach (MotionPart part in _drawing.Parts)
      _renderer?.Remove(part);
    _drawing.Dispose();
    _drawing = new Drawing(null, null, [], [], []);
  }

  private void Release() {
    EndStandIn();
    _bakeFailed = false;
    _warm?.Dispose();
    _warm = null;
    _next?.Dispose();
    _next = null;
    Drop();
    if (_renderer != null) {
      _renderer.Stepped -= Step;
      ((ICoreClientAPI)Api).Event.LeaveWorld -= Release;
    }
    _renderer = null;
    if (_construction != null)
      _construction.OnShapeChanged -= OnShapeChanged;
    _construction = null;
  }
}

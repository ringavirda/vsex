using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Blocks;

/// <summary>Animates a block from the clip actions it declares: on the client it draws the block's
/// shape through a <see cref="BEBehaviorMotion"/> of its own, moves each <see cref="ClipPose.Frame"/> clip toward the target its synced state sets,
/// plays the <see cref="ClipPose.Play"/> clip of the state the block is in and runs the
/// <see cref="ClipPose.Run"/> clip at the rate its state gives.</summary>
/// <remarks>A <see cref="BEBehaviorAnimatable"/>, so code that looks that behaviour up finds it; its
/// <c>animUtil</c> holds an animator only on a build that was <see cref="Claim"/>ed.
/// Registered as <c>ClipActions</c>. The shape is read on the first client frame and
/// again whenever the entity's block changes, a built construction stage being followed by itself; with a
/// <see cref="ConstructedAnimator"/> that has <see cref="Claim"/>ed the build, its animator is posed instead. The
/// block's <c>drawtype</c> has to be one whose chunk asks its entity to tesselate, as <c>json</c> does. The synced tree is read on every client
/// <c>FromTreeAttributes</c>, so a state key written on the server shows on the client with no entity
/// code. A block with the behaviour and no declaration is drawn at rest and plays nothing until its
/// entity calls <see cref="SetTarget"/>, <see cref="Play"/> or <see cref="Run"/>.
/// A play clip starts at its first frame and moves to its last in the action's seconds while the
/// group's other clips stop, so a pair of play clips must meet: the end pose of one is the start pose
/// of the other. A block loaded in a state shows that state's clip at its last frame.</remarks>
[BlockEntityBehaviorRegister("ClipActions", PrefixModId = false)]
public class BEBehaviorClipActions(BlockEntity blockentity)
  : BEBehaviorAnimatable(blockentity) {
  // The animation speed and ease speeds of a clip whose frames the mover sets.
  private const float HoldSpeed = 0.001f;
  private const float HoldEase = 6000f;

  private readonly Dictionary<string, float> _targets = new(
    StringComparer.OrdinalIgnoreCase
  );
  private readonly Dictionary<string, float> _frames = new(
    StringComparer.OrdinalIgnoreCase
  );
  private readonly Dictionary<string, float> _pending = new(
    StringComparer.OrdinalIgnoreCase
  );
  private readonly Dictionary<string, float> _rates = new(
    StringComparer.OrdinalIgnoreCase
  );
  private readonly Dictionary<string, (string Clip, ClipPose Pose)> _active =
  [];
  private readonly Dictionary<string, string> _shown = [];
  private Dictionary<string, ClipAction> _resolved = new(
    StringComparer.OrdinalIgnoreCase
  );
  private ClipActions _declared = ClipActions.None;
  private Block? _declaredFor;
  private string? _declaredError;
  private Block? _builtFor;
  private bool _claimed;
  private AnimatorBase? _posed;
  private MoverRenderer? _mover;

  // What draws an unclaimed build, the clips it shows and the clips of its shape.
  private BEBehaviorMotion? _motion;
  private readonly List<MotionClip> _clips = [];
  private readonly List<Animation> _animations = [];
  private JsonObject? _properties;

  /// <summary>What draws an unclaimed build; null before its first client frame, on a claimed build and once
  /// released.</summary>
  internal BEBehaviorMotion? Motion => _motion;

  /// <summary>The clips an unclaimed build shows, each at its frame; a clip at rest is not among them.</summary>
  internal IReadOnlyList<MotionClip> Drawn => _clips;

  /// <summary>The action each clip group is in: the group, the clip it plays, the pose it plays it in (<c>Frame</c> for a
  /// targeted clip), the
  /// target fraction last set for that clip (null when none) and the rate last set for it, 0 when none.</summary>
  /// <returns>One row per group with an active clip, then one per clip with a target and no active group;
  /// empty before any clip is chosen or targeted.</returns>
  internal IReadOnlyList<(
    string Group,
    string Clip,
    string Pose,
    float? Target,
    float Rate
  )> Poses() =>
    [
      .. _active.Select(a =>
        (
          a.Key,
          a.Value.Clip,
          a.Value.Pose.ToString(),
          _targets.TryGetValue(a.Value.Clip, out float target)
            ? (float?)target
            : null,
          _rates.GetValueOrDefault(a.Value.Clip)
        )
      ),
      .. _targets
        .Where(t =>
          !_active.Values.Any(a =>
            string.Equals(a.Clip, t.Key, StringComparison.OrdinalIgnoreCase)
          )
        )
        .Select(t =>
          (
            GroupOf(_resolved.GetValueOrDefault(t.Key), t.Key),
            t.Key,
            "Frame",
            (float?)t.Value,
            _rates.GetValueOrDefault(t.Key)
          )
        ),
    ];

  /// <summary>Sets how far a clip is shown, which the clip then moves to at its action's
  /// <see cref="ClipAction.Seconds"/>, or at the clip's frames over 30 a second when no action
  /// declares it.</summary>
  /// <remarks>Meaningful on the client; on the server the target is kept and never drawn. A clip the
  /// shape lacks is ignored, as is one whose declared pose is not <see cref="ClipPose.Frame"/>.</remarks>
  /// <param name="clip">The animation's code.</param>
  /// <param name="fraction">0 for the clip's first frame to 1 for its last; clamped.</param>
  public void SetTarget(string clip, float fraction) =>
    _targets[clip] = GameMath.Clamp(fraction, 0f, 1f);

  /// <summary>Starts the clip of a play group, which stops the group's other clips: those whose
  /// actions share its <see cref="ClipAction.State"/>, or the clip alone when it declares none.</summary>
  /// <remarks>Meaningful on the client; on the server the choice is kept and never drawn. A clip the
  /// shape lacks is ignored, as is one whose declared pose is not <see cref="ClipPose.Play"/>. A synced
  /// state that sets the clip's group replaces the choice.</remarks>
  /// <param name="clip">The animation's code.</param>
  public void Play(string clip) => Choose(clip, ClipPose.Play);

  /// <summary>Starts the clip repeating at <paramref name="rate"/> times its action's pace, which stops
  /// the other clips of its group.</summary>
  /// <remarks>Meaningful on the client; on the server the choice is kept and never drawn. A clip the
  /// shape lacks is ignored, as is one whose declared pose is not <see cref="ClipPose.Run"/>. A rate
  /// of 0 holds the clip where it is, without a jump. The pace is one cycle in the action's
  /// <see cref="ClipAction.Seconds"/>, or the clip's frames over 30 a second when no action declares
  /// it.</remarks>
  /// <param name="clip">The animation's code.</param>
  /// <param name="rate">Multiple of the pace, 0 or more; below 0 is 0.</param>
  public void Run(string clip, float rate) {
    _rates[clip] = Math.Max(rate, 0f);
    Choose(clip, ClipPose.Run);
  }

  /// <summary>The entity's refinement of the elements an unclaimed build draws, as
  /// <see cref="MotionSetup.Compose"/>; null draws the built stage's own. Set it in the block entity's
  /// <c>Initialize</c>, and call <see cref="Refresh"/> when what it answers changes.</summary>
  public System.Func<string[]?, string[]?>? Compose { get; set; }

  /// <summary>Asks <see cref="Compose"/> again and redraws an unclaimed build, its clips going on where they
  /// stand. Does nothing on a server, before the first client frame or on a claimed build.</summary>
  public void Refresh() => _motion?.Refresh();

  /// <summary>Leaves the animator build to the caller, which builds and rebuilds it on this block
  /// entity's animation utility; the behaviour poses what the utility holds and never builds.</summary>
  /// <remarks>Call from the block entity's <c>Initialize</c>, before the first client frame.</remarks>
  public void Claim() => _claimed = true;

  public override void Initialize(ICoreAPI api, JsonObject properties) {
    base.Initialize(api, properties);
    _properties = properties;
    if (api is not ICoreClientAPI capi || Blockentity.IsOverAir())
      return;
    _mover = new MoverRenderer(this);
    capi.Event.RegisterRenderer(_mover, EnumRenderStage.Before, "clipactions");
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldAccessForResolve
  ) {
    base.FromTreeAttributes(tree, worldAccessForResolve);
    foreach (ClipAction action in Declared().Declared) {
      if (action.State is not { } key || !tree.HasAttribute(key))
        continue;
      float value =
        tree[key] is BoolAttribute
          ? (tree.GetAsBool(key) ? 1f : 0f)
          : (float)tree.GetDecimal(key);
      (float low, float high) = action.Range ?? (0f, 1f);
      SetTarget(action.Clip, (value - low) / (high - low));
      _pending[action.Clip] = value;
    }
  }

  public override bool OnTesselation(
    ITerrainMeshPool mesher,
    ITesselatorAPI tessThreadTesselator
  ) {
    bool drawn = _motion?.OnTesselation(mesher, tessThreadTesselator) == true;
    return base.OnTesselation(mesher, tessThreadTesselator) || drawn;
  }

  public override void OnBlockUnloaded() {
    base.OnBlockUnloaded();
    Release();
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    base.OnBlockBroken(byPlayer);
    Release();
  }

  public override void OnBlockRemoved() {
    base.OnBlockRemoved();
    Release();
  }

  private void Release() {
    if (_mover != null && Api is ICoreClientAPI capi)
      capi.Event.UnregisterRenderer(_mover, EnumRenderStage.Before);
    _mover = null;
    _motion?.OnBlockRemoved();
    _motion = null;
    _clips.Clear();
  }

  private ClipActions Declared() {
    Block block = Blockentity.Block;
    if (_declaredFor == block)
      return _declared;
    _declaredFor = block;
    try {
      _declared = ClipActions.Of(block);
      _declaredError = null;
    } catch (InvalidOperationException e) {
      _declared = ClipActions.None;
      _declaredError = e.Message;
    }
    return _declared;
  }

  private void Choose(string clip, ClipPose pose) {
    ClipAction? action = Declared()
      .Declared.FirstOrDefault(a =>
        string.Equals(a.Clip, clip, StringComparison.OrdinalIgnoreCase)
      );
    _active[GroupOf(action, clip)] = (clip, pose);
  }

  private static string GroupOf(ClipAction? action, string clip) =>
    action?.State is { } state ? "state:" + state : "clip:" + clip;

  /// <summary>Poses the animator the utility holds now, as a frame of no time would: on a first
  /// animator, or one for a new block, a framed clip reads its target and a play clip its last frame;
  /// on a rebuild for the same block every clip goes on from the frame it had.</summary>
  internal void PoseNow(ICoreClientAPI capi) => Pose(capi, 0f);

  private void Step(ICoreClientAPI capi, float dt) {
    if (!capi.IsGamePaused)
      Pose(capi, dt);
  }

  private void Pose(ICoreClientAPI capi, float dt) {
    Block block = Blockentity.Block;
    bool moved = _builtFor != block;
    if (!_claimed) {
      if (moved)
        Build(capi, block);
      // Release has run: nothing is drawn or posed any more.
      if (_motion == null)
        return;
      bool first = moved;
      if (first) {
        _frames.Clear();
        _shown.Clear();
        _clips.Clear();
      }
      Step(animator: null, dt, first);
      return;
    }
    if (animUtil.animator is not { } animator)
      return;

    bool fresh = !ReferenceEquals(animator, _posed);
    // A rebuild for the same block goes on from the frames it had; a first build or a new block shows its targets.
    bool snap = fresh && (_posed == null || moved);
    _posed = animator;
    if (snap) {
      _frames.Clear();
      _shown.Clear();
    }
    if (fresh || moved) {
      _builtFor = block;
      Resolve(
        capi,
        new Shape {
          Animations = [.. animator.Animations.Select(a => a.Animation)],
        }
      );
    }
    Step(animator, dt, snap);
  }

  // A null animator is an unclaimed build, whose clips _motion draws.
  private void Step(AnimatorBase? animator, float dt, bool snap) {
    foreach ((string clip, float value) in _pending) {
      if (_resolved.TryGetValue(clip, out ClipAction? action))
        Select(action, value);
    }
    _pending.Clear();
    foreach ((string group, (string clip, ClipPose pose)) in _active)
      Drive(animator, group, clip, pose, dt, snap);
    foreach ((string clip, float fraction) in _targets) {
      _resolved.TryGetValue(clip, out ClipAction? action);
      if (action == null || action.Pose == ClipPose.Frame)
        Move(animator, clip, action, fraction, dt, snap);
    }
  }

  private void Select(ClipAction action, float value) {
    if (action.Pose is not (ClipPose.Play or ClipPose.Run))
      return;
    string group = GroupOf(action, action.Clip);
    bool run = action.Pose == ClipPose.Run;
    if (run && action.When == null) {
      _rates[action.Clip] = Math.Max(value, 0f);
      _active[group] = (action.Clip, ClipPose.Run);
    } else if (Math.Abs(value - (action.When ?? 1f)) < 0.001f) {
      if (run)
        _rates[action.Clip] = 1f;
      _active[group] = (action.Clip, action.Pose.Value);
    } else if (run && _active.GetValueOrDefault(group).Clip == action.Clip) {
      _rates[action.Clip] = 0f;
    }
  }

  private void Drive(
    AnimatorBase? animator,
    string group,
    string clip,
    ClipPose pose,
    float dt,
    bool snap
  ) {
    _resolved.TryGetValue(clip, out ClipAction? action);
    if (action != null && action.Pose != pose)
      return;
    if (_shown.GetValueOrDefault(group) != clip)
      Switch(group, clip, pose);
    if (pose == ClipPose.Play)
      Move(animator, clip, action, 1f, dt, snap);
    else
      Spin(animator, clip, action, dt);
  }

  // Halts every other play or run clip of the group, and rewinds a play clip.
  private void Switch(string group, string clip, ClipPose pose) {
    foreach (
      string other in _resolved
        .Values.Where(a =>
          a.Pose is ClipPose.Play or ClipPose.Run && GroupOf(a, a.Clip) == group
        )
        .Select(a => a.Clip)
        .Append(_shown.GetValueOrDefault(group) ?? clip)
        .Where(c => !string.Equals(c, clip, StringComparison.OrdinalIgnoreCase))
    ) {
      Halt(other);
      _frames.Remove(other);
    }
    _shown[group] = clip;
    if (pose == ClipPose.Play) {
      Halt(clip);
      _frames[clip] = 0f;
    }
  }

  private void Spin(
    AnimatorBase? animator,
    string clip,
    ClipAction? action,
    float dt
  ) {
    RunningAnimation? state = animator?.GetAnimationState(clip);
    if (
      (animator == null ? Animated(clip) : state?.Animation)
      is not { } animation
    )
      return;
    float rate = _rates.GetValueOrDefault(clip);
    float seconds = action?.Seconds ?? (animation.QuantityFrames - 1) / 30f;
    float speed =
      rate > 0f ? rate * animation.QuantityFrames / (30f * seconds) : 0f;
    if (state == null) {
      int shown = Shown(clip);
      if (shown < 0 && rate <= 0f)
        return;
      float frame = (shown < 0 ? 0f : _clips[shown].Frame) + 30f * speed * dt;
      Show(
        clip,
        animation.OnAnimationEnd == EnumEntityAnimationEndHandling.Repeat
          ? frame % animation.QuantityFrames
          : Math.Min(frame, animation.QuantityFrames - 1)
      );
      return;
    }
    if (animUtil.activeAnimationsByAnimCode.TryGetValue(clip, out var meta))
      meta.AnimationSpeed = speed;
    else if (rate > 0f)
      animUtil.StartAnimation(
        new AnimationMetaData {
          Code = clip,
          Animation = clip,
          AnimationSpeed = speed,
          EaseInSpeed = HoldEase,
          EaseOutSpeed = HoldEase,
        }.Init()
      );
    else
      return;
    state.EasingFactor = 1f;
  }

  private Animation? Animated(string clip) {
    foreach (Animation animation in _animations)
      if (
        string.Equals(animation.Code, clip, StringComparison.OrdinalIgnoreCase)
      )
        return animation;
    return null;
  }

  private int Shown(string clip) {
    for (int i = 0; i < _clips.Count; i++)
      if (
        string.Equals(_clips[i].Clip, clip, StringComparison.OrdinalIgnoreCase)
      )
        return i;
    return -1;
  }

  private void Show(string clip, float frame) {
    if (Shown(clip) is int i and >= 0)
      _clips[i] = new MotionClip(clip, frame);
    else
      _clips.Add(new MotionClip(clip, frame));
  }

  // Takes a clip off the unclaimed drawing or the animator, whichever shows it.
  private void Halt(string clip) {
    if (_claimed)
      animUtil.StopAnimation(clip);
    else if (Shown(clip) is int i and >= 0)
      _clips.RemoveAt(i);
  }

  private void Build(ICoreClientAPI capi, Block block) {
    _builtFor = block;
    AssetLocation path = ExMeshCache.ShapePathOf(block);
    if (ExMeshCache.LoadShape(capi, path) is not { } shape) {
      Declared();
      if (_declaredError != null)
        capi.Logger.Error("{0}", _declaredError);
      capi.Logger.Error(
        "{0}: shape {1} not found, so no animator is built.",
        block.Code,
        path
      );
      return;
    }

    _animations.Clear();
    _animations.AddRange(shape.Animations ?? []);
    Resolve(capi, shape);
    if (_motion != null) {
      _motion.Refresh();
      return;
    }
    _motion = new BEBehaviorMotion(Blockentity);
    _motion.Initialize(capi, _properties!);
    var state = new MotionState(_clips);
    _motion.Drive(new MotionSetup { State = () => state, Compose = Compose });
    _motion.WarmStages();
  }

  private void Resolve(ICoreClientAPI capi, Shape shape) {
    Declared();
    if (_declaredError != null)
      capi.Logger.Error("{0}", _declaredError);
    try {
      _resolved = Declared()
        .Resolve(shape)
        .ToDictionary(a => a.Clip, StringComparer.OrdinalIgnoreCase);
    } catch (InvalidOperationException e) {
      capi.Logger.Error("{0}", e.Message);
      _resolved = new(StringComparer.OrdinalIgnoreCase);
    }
  }

  private void Move(
    AnimatorBase? animator,
    string clip,
    ClipAction? action,
    float fraction,
    float dt,
    bool snap
  ) {
    RunningAnimation? state = animator?.GetAnimationState(clip);
    if (
      (animator == null ? Animated(clip) : state?.Animation)
      is not { } animation
    )
      return;

    float last = animation.QuantityFrames - 1;
    float target = fraction * last;
    float seconds = action?.Seconds ?? last / 30f;
    float frame = snap
      ? target
      : MoveToward(
        _frames.GetValueOrDefault(clip),
        target,
        last / seconds * dt
      );
    _frames[clip] = frame;

    if (state == null) {
      if (frame == 0f && target == 0f)
        Halt(clip);
      else
        Show(clip, frame);
      return;
    }
    if (frame == 0f && target == 0f) {
      if (animUtil.activeAnimationsByAnimCode.ContainsKey(clip)) {
        state.CurrentFrame = 0f;
        animUtil.StopAnimation(clip);
      }
      return;
    }
    if (!animUtil.activeAnimationsByAnimCode.ContainsKey(clip))
      animUtil.StartAnimation(
        new AnimationMetaData {
          Code = clip,
          Animation = clip,
          AnimationSpeed = HoldSpeed,
          EaseInSpeed = HoldEase,
          EaseOutSpeed = HoldEase,
          StartFrameOnce = frame,
        }.Init()
      );
    state.CurrentFrame = frame;
    state.EasingFactor = 1f;
  }

  private static float MoveToward(float from, float to, float step) =>
    from < to ? Math.Min(from + step, to) : Math.Max(from - step, to);

  private sealed class MoverRenderer(BEBehaviorClipActions owner) : IRenderer {
    public double RenderOrder => 0;
    public int RenderRange => 99;

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage) =>
      owner.Step((ICoreClientAPI)owner.Api, deltaTime);

    public void Dispose() { }
  }
}

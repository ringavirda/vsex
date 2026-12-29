using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Motion;

/// <summary>Where a shape's clips put its elements, computed without an animator so a server answers as the client
/// draws. It repeats the game's <c>ClientAnimator</c> for animations blended by <c>Add</c>, the default.</summary>
/// <remarks>Immutable once read, so it is safe to share between threads.</remarks>
public sealed class ShapeMotion {
  /// <summary>An element at rest; lengths in voxels. Told apart by reference: two may share a name.</summary>
  private sealed class Element(
    Element? parent,
    Vector3 pivot,
    Vector3 from,
    Vector3 degrees,
    Vector3 scale
  ) {
    internal Element? Parent => parent;
    internal Vector3 Pivot => pivot;
    internal Vector3 From => from;
    internal Vector3 Degrees => degrees;
    internal Vector3 Scale => scale;
  }

  /// <summary>What a clip adds to an element: voxels, degrees and factors, and the axes whose turn to the next
  /// keyframe takes the shorter way.</summary>
  private readonly record struct KeyPose(
    Vector3 Offset,
    Vector3 Degrees,
    Vector3 Stretch,
    (bool X, bool Y, bool Z) Shortest
  ) {
    internal static readonly KeyPose Rest = new(
      Vector3.Zero,
      Vector3.Zero,
      Vector3.One,
      default
    );
  }

  /// <summary>A clip with the pose of every element it names at every one of its keyframes, whether that keyframe
  /// names the element or not.</summary>
  private sealed record Clip(
    int Frames,
    int Version,
    bool Holds,
    int[] Keys,
    Dictionary<Element, KeyPose[]> Poses
  );

  // Voxels, degrees or factor under which an element counts as at rest.
  private const float Still = 1e-4f;

  private static readonly ConcurrentDictionary<string, ShapeMotion> Cache =
    new();

  private readonly Dictionary<string, Element> _elements = [];
  private readonly Dictionary<string, Element> _paths = [];
  private readonly Dictionary<string, Clip> _clips = new(
    StringComparer.OrdinalIgnoreCase
  );

  private ShapeMotion() { }

  #region Reading

  /// <summary>Reads the elements and clips of <paramref name="shape"/>, which is not changed and may be
  /// unresolved.</summary>
  /// <param name="shape">The shape as its file gives it. Of two elements with one name the later in file order
  /// answers to it, as in the game; of two clips with one code the later plays.</param>
  public static ShapeMotion From(Shape shape) {
    var motion = new ShapeMotion();
    motion.Add(shape.Elements, null, "");
    foreach (Animation animation in shape.Animations ?? [])
      motion._clips[animation.Code] = motion.Read(animation);
    return motion;
  }

  /// <summary><see cref="From"/> of a shape file, read once per path until the next world loads.</summary>
  /// <param name="path">Domain-qualified path of the shape file.</param>
  /// <param name="read">Reads the shape; not asked again for a path once it has given one.</param>
  /// <returns>Null when <paramref name="read"/> gave no shape.</returns>
  // The cache is shared by both sides, and a side without the shape's asset must not answer for the other.
  internal static ShapeMotion? Of(
    AssetLocation path,
    System.Func<AssetLocation, Shape?> read
  ) {
    string key = path.ToString();
    if (Cache.TryGetValue(key, out ShapeMotion? known))
      return known;
    return read(path) is { } shape ? Cache.GetOrAdd(key, From(shape)) : null;
  }

  /// <summary>Forgets the shapes of the previous world.</summary>
  internal static void ResetForWorld() => Cache.Clear();

  private void Add(ShapeElement[]? elements, Element? parent, string prefix) {
    foreach (ShapeElement element in elements ?? []) {
      var read = new Element(
        parent,
        Vector(element.RotationOrigin),
        Vector(element.From),
        new Vector3(
          (float)element.RotationX,
          (float)element.RotationY,
          (float)element.RotationZ
        ),
        new Vector3(
          (float)element.ScaleX,
          (float)element.ScaleY,
          (float)element.ScaleZ
        )
      );
      _elements[element.Name ?? ""] = read;
      if (parent != null)
        _paths[prefix + element.Name] = read;
      Add(element.Children, read, $"{prefix}{element.Name}/");
    }
  }

  private static Vector3 Vector(double[]? at) =>
    at == null
      ? Vector3.Zero
      : new Vector3((float)at[0], (float)at[1], (float)at[2]);

  private Clip Read(Animation animation) {
    AnimationKeyFrame[] keys = animation.KeyFrames;
    var poses = new Dictionary<Element, KeyPose[]>();
    foreach (string name in keys.SelectMany(k => k.Elements.Keys).Distinct())
      if (_elements.TryGetValue(name, out Element? element)) {
        (int Frame, AnimationKeyFrameElement Key)[] named =
        [
          .. keys.Where(k => k.Elements.ContainsKey(name))
            .Select(k => (k.Frame, k.Elements[name])),
        ];
        poses[element] =
        [
          .. keys.Select(k => At(k.Frame, animation.QuantityFrames, named)),
        ];
      }
    return new Clip(
      animation.QuantityFrames,
      animation.Version,
      animation.OnAnimationEnd == EnumEntityAnimationEndHandling.Hold,
      [.. keys.Select(k => k.Frame)],
      poses
    );
  }

  // Offset, rotation and stretch each run between the keyframes that set them. The shorter way is taken from the
  // last of the three that is set, in the game's order.
  private static KeyPose At(
    int frame,
    int frames,
    (int Frame, AnimationKeyFrameElement Key)[] named
  ) {
    KeyPose pose = KeyPose.Rest;
    if (
      Between(
        frame,
        frames,
        named,
        k => Channel(k.OffsetX, k.OffsetY, k.OffsetZ, 0f)
      ) is { } offset
    )
      pose = pose with { Offset = offset.Value, Shortest = offset.Shortest };
    if (
      Between(
        frame,
        frames,
        named,
        k => Channel(k.RotationX, k.RotationY, k.RotationZ, 0f)
      ) is { } turn
    )
      pose = pose with { Degrees = turn.Value, Shortest = turn.Shortest };
    if (
      Between(
        frame,
        frames,
        named,
        k => Channel(k.StretchX, k.StretchY, k.StretchZ, 1f)
      ) is { } stretch
    )
      pose = pose with { Stretch = stretch.Value, Shortest = stretch.Shortest };
    return pose;
  }

  private static Vector3? Channel(
    double? x,
    double? y,
    double? z,
    float rest
  ) =>
    x == null && y == null && z == null
      ? null
      : new Vector3((float)(x ?? rest), (float)(y ?? rest), (float)(z ?? rest));

  /// <summary>One channel at a frame, between the last keyframe at or before it and the first after it that set the
  /// channel, round the end of the clip.</summary>
  /// <returns>Null when no keyframe sets the channel.</returns>
  private static (Vector3 Value, (bool X, bool Y, bool Z) Shortest)? Between(
    int frame,
    int frames,
    (int Frame, AnimationKeyFrameElement Key)[] named,
    System.Func<AnimationKeyFrameElement, Vector3?> channel
  ) {
    (int Frame, AnimationKeyFrameElement Key, Vector3 Value)[] set =
    [
      .. named
        .Where(k => channel(k.Key) != null)
        .Select(k => (k.Frame, k.Key, channel(k.Key)!.Value)),
    ];
    if (set.Length == 0)
      return null;
    int right = Math.Max(Array.FindIndex(set, k => k.Frame > frame), 0);
    var next = set[right];
    var last = set[GameMath.Mod(right - 1, set.Length)];
    float t =
      set.Length == 1 ? 0f
      : next.Frame < last.Frame
        ? (float)GameMath.Mod(frame - last.Frame, frames)
          / (next.Frame + frames - last.Frame)
      : (float)(frame - last.Frame) / (next.Frame - last.Frame);
    return (
      last.Value + (next.Value - last.Value) * t,
      (
        last.Key.RotShortestDistanceX,
        last.Key.RotShortestDistanceY,
        last.Key.RotShortestDistanceZ
      )
    );
  }

  #endregion

  #region Posing

  internal IEnumerable<string> Clips => _clips.Keys;

  // 0 for a clip the shape does not have.
  internal int Frames(string clip) =>
    _clips.TryGetValue(clip, out Clip? known) ? known.Frames : 0;

  /// <summary>How far <paramref name="state"/> moves an element from its rest place, its ancestors' motion
  /// included.</summary>
  /// <param name="state">The clips and offsets; a clip the shape has not counts as rest.</param>
  /// <param name="element">Shape element name, case-sensitive, or its path from the root
  /// (<c>Root/Base</c>).</param>
  /// <returns>The transform that takes a point of the element at rest to where it stands, by
  /// <see cref="Vector3.Transform(Vector3, Matrix4x4)"/>: voxels (16 to the metre) of the shape's own frame, the block
  /// facing north. Identity when no clip and no offset touches the element or an ancestor.</returns>
  /// <exception cref="ArgumentException">The shape has no element <paramref name="element"/>, or none that an offset
  /// names.</exception>
  public Matrix4x4 Pose(MotionState state, string element) =>
    Pose(state.Clips, state.Offsets, element);

  // Allocates nothing.
  internal Matrix4x4 Pose(
    IReadOnlyList<MotionClip> clips,
    IReadOnlyList<MotionOffset> offsets,
    string element
  ) {
    Element at = Find(element);
    for (int i = 0; i < offsets.Count; i++)
      Find(offsets[i].Element);

    // Below the last element that is touched everything rides along, so the chain starts there.
    Element? moved = at;
    while (moved != null && !Touches(clips, offsets, moved))
      moved = moved.Parent;

    int version = 0;
    for (int i = 0; i < clips.Count; i++)
      if (_clips.TryGetValue(clips[i].Clip, out Clip? known))
        version = Math.Max(version, known.Version);
    Matrix4x4 rest = Matrix4x4.Identity;
    Matrix4x4 posed = Matrix4x4.Identity;
    for (Element? link = moved; link != null; link = link.Parent) {
      rest *= Local(link, KeyPose.Rest, 0);
      posed *= Local(link, Given(clips, offsets, link), version);
    }
    Matrix4x4.Invert(rest, out Matrix4x4 back);
    return back * posed;
  }

  // What the clips and offsets add to one element, its ancestors left out.
  private KeyPose Given(
    IReadOnlyList<MotionClip> clips,
    IReadOnlyList<MotionOffset> offsets,
    Element element
  ) {
    KeyPose pose = KeyPose.Rest;
    for (int i = 0; i < clips.Count; i++)
      if (
        _clips.TryGetValue(clips[i].Clip, out Clip? clip)
        && clip.Poses.TryGetValue(element, out KeyPose[]? keys)
      )
        pose = Blend(
          pose,
          clip,
          keys,
          clips[i].Frame,
          Math.Clamp(clips[i].Weight, 0f, 1f)
        );
    for (int i = 0; i < offsets.Count; i++)
      if (Find(offsets[i].Element) == element)
        pose = pose with {
          Offset = pose.Offset + offsets[i].Offset,
          Degrees = pose.Degrees + offsets[i].Degrees,
        };
    return pose;
  }

  // True when the state leaves every element at its rest place.
  internal bool AtRest(MotionState state) {
    bool Rests(Element element) {
      KeyPose pose = Given(state.Clips, state.Offsets, element);
      return pose.Offset.Length() < Still
        && pose.Degrees.Length() < Still
        && (pose.Stretch - Vector3.One).Length() < Still;
    }

    foreach (MotionClip clip in state.Clips)
      if (
        _clips.TryGetValue(clip.Clip, out Clip? known)
        && !known.Poses.Keys.All(Rests)
      )
        return false;
    return state.Offsets.All(o => Rests(Find(o.Element)));
  }

  private bool Touches(
    IReadOnlyList<MotionClip> clips,
    IReadOnlyList<MotionOffset> offsets,
    Element element
  ) {
    for (int i = 0; i < clips.Count; i++)
      if (
        _clips.TryGetValue(clips[i].Clip, out Clip? clip)
        && clip.Poses.ContainsKey(element)
      )
        return true;
    for (int i = 0; i < offsets.Count; i++)
      if (Find(offsets[i].Element) == element)
        return true;
    return false;
  }

  // True when `element` is `above` or lies under it; false when the shape lacks either.
  internal bool Under(string element, string above) {
    if (!Has(above, out Element? top) || !Has(element, out Element? link))
      return false;
    while (link != null && link != top)
      link = link.Parent;
    return link == top;
  }

  // The box, in blocks, that what is at `rest` with the shape at rest stays in as `element` and each element above it
  // runs through every source; what the sources take it past one another adds up.
  internal Cuboidf Swept(
    Cuboidf rest,
    string element,
    IReadOnlyList<IReadOnlyList<MotionState>> sources
  ) {
    var from = new Vector3(rest.X1, rest.Y1, rest.Z1);
    var to = new Vector3(rest.X2, rest.Y2, rest.Z2);
    for (Element? link = Find(element); link != null; link = link.Parent) {
      Vector3 least = from;
      Vector3 most = to;
      foreach (IReadOnlyList<MotionState> source in sources) {
        Vector3 low = from;
        Vector3 high = to;
        foreach (MotionState state in source) {
          if (Own(state, link) is not { } moved)
            continue;
          moved.Translation /= 16f;
          for (int corner = 0; corner < 8; corner++) {
            Vector3 at = Vector3.Transform(
              new Vector3(
                (corner & 1) == 0 ? from.X : to.X,
                (corner & 2) == 0 ? from.Y : to.Y,
                (corner & 4) == 0 ? from.Z : to.Z
              ),
              moved
            );
            low = Vector3.Min(low, at);
            high = Vector3.Max(high, at);
          }
        }
        least += low - from;
        most += high - to;
      }
      from = least;
      to = most;
    }
    return new Cuboidf(from.X, from.Y, from.Z, to.X, to.Y, to.Z);
  }

  // The element's own move, the elements above it at rest: in voxels, from its rest place; null when the state does
  // not touch it.
  private Matrix4x4? Own(MotionState state, Element element) {
    List<(Clip Clip, float Frame, float Weight)> playing = Playing(state);
    KeyPose pose = KeyPose.Rest;
    bool touched = false;
    foreach ((Clip clip, float frame, float weight) in playing)
      if (clip.Poses.TryGetValue(element, out KeyPose[]? keys)) {
        pose = Blend(pose, clip, keys, frame, weight);
        touched = true;
      }
    foreach (MotionOffset by in state.Offsets)
      if (Find(by.Element) == element) {
        pose = pose with {
          Offset = pose.Offset + by.Offset,
          Degrees = pose.Degrees + by.Degrees,
        };
        touched = true;
      }
    if (!touched)
      return null;
    Matrix4x4 above = Matrix4x4.Identity;
    for (Element? link = element.Parent; link != null; link = link.Parent)
      above *= Local(link, KeyPose.Rest, 0);
    int version = playing.Select(p => p.Clip.Version).DefaultIfEmpty().Max();
    Matrix4x4.Invert(
      Local(element, KeyPose.Rest, 0) * above,
      out Matrix4x4 back
    );
    return back * Local(element, pose, version) * above;
  }

  private List<(Clip Clip, float Frame, float Weight)> Playing(
    MotionState state
  ) {
    List<(Clip Clip, float Frame, float Weight)> playing = [];
    foreach (MotionClip clip in state.Clips)
      if (_clips.TryGetValue(clip.Clip, out Clip? known))
        playing.Add((known, clip.Frame, Math.Clamp(clip.Weight, 0f, 1f)));
    return playing;
  }

  private bool Has(string name, out Element? element) =>
    (name.Contains('/') ? _paths : _elements).TryGetValue(name, out element);

  private Element Find(string name) =>
    Has(name, out Element? element)
      ? element!
      : throw new ArgumentException($"The shape has no element '{name}'.");

  // The two keyframes are neighbours in the clip's whole list, whichever elements they name; a clip that holds its end
  // stays on the last keyframe for its last frame.
  private static KeyPose Blend(
    KeyPose onto,
    Clip clip,
    KeyPose[] poses,
    float frame,
    float weight
  ) {
    float at = GameMath.Mod(frame, clip.Frames);
    int found = clip.Keys.Length - 1;
    while (found >= 0 && clip.Keys[found] > (int)at)
      found--;
    int left = found < 0 ? clip.Keys.Length - 1 : found;
    int right =
      clip.Holds && (int)at + 1 == clip.Frames
        ? left
        : (found + 1) % clip.Keys.Length;
    int from = clip.Keys[left];
    int to = clip.Keys[right];
    float span = to > from ? to - from : clip.Frames - from + to;
    float t = (at >= from ? at - from : clip.Frames - from + at) / span;

    KeyPose a = poses[left];
    KeyPose b = poses[right];
    Vector3 degrees = (a.Degrees * (1 - t) + b.Degrees * t) * weight;
    if (a.Shortest.X)
      degrees.X = Shorter(a.Degrees.X, b.Degrees.X, t);
    if (a.Shortest.Y)
      degrees.Y = Shorter(a.Degrees.Y, b.Degrees.Y, t);
    if (a.Shortest.Z)
      degrees.Z = Shorter(a.Degrees.Z, b.Degrees.Z, t);
    return onto with {
      Offset = onto.Offset + (a.Offset * (1 - t) + b.Offset * t) * weight,
      Degrees = onto.Degrees + degrees,
      Stretch =
        onto.Stretch
        + ((a.Stretch - Vector3.One) * (1 - t) + (b.Stretch - Vector3.One) * t)
          * weight,
    };
  }

  private static float Shorter(float from, float to, float t) =>
    from + GameMath.AngleDegDistance(from, to) * t;

  /// <summary>An element's place in its parent. Row vectors, so the first factor acts first: the reverse of the order
  /// in the game's <c>ShapeElement.GetLocalTransformMatrix</c>.</summary>
  /// <param name="version">The animation version; 1 poses the element inside its own rotation, any other adds the
  /// pose to it.</param>
  private static Matrix4x4 Local(Element element, KeyPose pose, int version) {
    Matrix4x4 place = Matrix4x4.CreateTranslation(
      element.From + pose.Offset - element.Pivot
    );
    Matrix4x4 pivot = Matrix4x4.CreateTranslation(element.Pivot);
    return version == 1
      ? Turn(pose.Degrees)
        * Matrix4x4.CreateScale(pose.Stretch)
        * place
        * Turn(element.Degrees)
        * Matrix4x4.CreateScale(element.Scale)
        * pivot
      : place
        * Matrix4x4.CreateScale(element.Scale * pose.Stretch)
        * Turn(element.Degrees + pose.Degrees)
        * pivot;
  }

  private static Matrix4x4 Turn(Vector3 degrees) =>
    Matrix4x4.CreateRotationZ(degrees.Z * GameMath.DEG2RAD)
    * Matrix4x4.CreateRotationY(degrees.Y * GameMath.DEG2RAD)
    * Matrix4x4.CreateRotationX(degrees.X * GameMath.DEG2RAD);

  #endregion
}

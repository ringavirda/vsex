using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using static ExpandedLib.Helpers.CollectibleViews;

namespace ExpandedLib.Helpers;

/// <summary>Where a piece drawn from its own mesh sits in the tongs; made by <see cref="TongViews.PoseOf"/>.</summary>
public sealed class TongPose {
  internal TongPose(JObject attributes) => Attributes = attributes;

  internal JObject Attributes { get; }
}

/// <summary>Lays a piece between the jaws of the game's tongs. A collectible whose drawn mesh is not its static shape
/// calls <see cref="Hold"/> from its <c>OnBeforeRender</c> with the pose of the mesh it draws.</summary>
// Both tongs and piece hang on the left hand's attachment point, so every point here is in that hand's frame, in voxels:
// -x runs out along the tongs, y lies across the jaws' opening and -z is up.
public static class TongViews {
  /// <summary>The attribute the game reads for tongs whose <c>transformCode</c> it names, wooden ones; the fallback of
  /// every other.</summary>
  internal const string WoodKey = "onTongTransform";

  /// <summary>The attribute the game reads for metal tongs.</summary>
  internal const string MetalKey = "onMetalTongTransform";

  /// <summary>The attribute that picks the metal tongs' shape: <c>narrow</c>, <c>medium</c> or <c>wide</c>.</summary>
  internal const string OpeningKey = "tongOpening";

  // Names the attributes Add wrote; the server's reach the client with the collectible.
  private const string AddedKey = "tongViewsAdded";

  // The attributes each collectible's own shape was given, kept while a pose replaces them.
  private static readonly ConditionalWeakTable<
    CollectibleObject,
    JObject
  > Shaped = new();

  // The yaw of the left hand's attachment point, which the game adds to the transform's.
  private const double AttachmentYaw = -180;

  /// <summary>Where the wooden tongs' jaws close.</summary>
  internal static readonly Vec3d WoodJaws = new(-7.8, -3.5, 0.3);

  /// <summary>Where the metal tongs' jaws close.</summary>
  internal static readonly Vec3d MetalJaws = new(-8.1, -2.0, -0.8);

  // How far past the jaws a piece reaches back toward the hand, at most.
  private const double Bite = 1.5;

  // The longest piece held upright across the jaws; a longer one lies along them.
  private const double LongestAcross = 10;

  // A piece this many times as long as its middle side is a rod and lies along the jaws at any length.
  private const double Slender = 4;

  // A piece this close to as thick as it is long has no way to lie, and stands as its shape does.
  private const double Chunky = 1.5;

  private const double BlockSide = 16.5;

  // The most a held piece's middle and longest side are drawn, in voxels; a larger one shrinks to it.
  private const double WidestHeld = 7;
  private const double LongestHeld = 32;

  // The thickness across the jaws up to which each opening serves.
  private const double NarrowUpTo = 1.25;
  private const double MediumUpTo = 3;

  /// <summary>The tongs views of a piece drawn as <paramref name="box"/>. The jaws close across its thinnest side; a
  /// piece up to ten voxels long stands across them; a longer one, or a rod four times as long as it is wide, lies along
  /// them, gripped at the near end; a block or a chunky piece keeps the way up its shape has.</summary>
  /// <param name="box">The drawn box.</param>
  /// <param name="block">Whether the piece is a block.</param>
  /// <returns>The transforms for wooden and metal tongs and the metal tongs' opening.</returns>
  internal static (
    ModelTransform Wood,
    ModelTransform Metal,
    string Opening
  ) Compute(ViewBox box, bool block) {
    Lay lay = Lay.Of(box, false, null);
    double longest = lay.Extent(0),
      middle = lay.Extent(1);
    bool upright =
      block && longest <= BlockSide || longest < Chunky * lay.Extent(2);
    Vec3d[] to;
    int free;
    int reach;
    int shut;
    if (upright) {
      int up = UpAxis(lay);
      int a = up == 0 ? 1 : 0;
      int b = 3 - up - a;
      (reach, shut) = lay.Extent(a) >= lay.Extent(b) ? (a, b) : (b, a);
      to = new Vec3d[3];
      to[up] = new Vec3d(0, 0, lay.Axes[up].Y < 0 ? 1 : -1);
      to[reach] = new Vec3d(-1, 0, 0);
      to[shut] = new Vec3d(0, 1, 0);
      free = shut;
    } else {
      bool along = longest > LongestAcross || longest >= Slender * middle;
      (reach, shut) = (along ? 0 : 1, 2);
      to =
      [
        along ? new Vec3d(-1, 0, 0) : new Vec3d(0, 0, -1),
        along ? new Vec3d(0, 0, -1) : new Vec3d(-1, 0, 0),
        new Vec3d(0, 1, 0),
      ];
      free = 2;
    }
    double[,] turn = Turn(lay, to);
    if (ItemViews.Det(turn) < 0) {
      to[free] = new Vec3d(-to[free].X, -to[free].Y, -to[free].Z);
      turn = Turn(lay, to);
    }

    double scale = Math.Min(
      1,
      Math.Min(WidestHeld / middle, LongestHeld / longest)
    );
    double back = Math.Max(0, scale * lay.Extent(reach) / 2 - Bite);
    Vec3d centre = lay.Point([
      (lay.Lo[0] + lay.Hi[0]) / 2,
      (lay.Lo[1] + lay.Hi[1]) / 2,
      (lay.Lo[2] + lay.Hi[2]) / 2,
    ]);
    Vec3d euler = ItemViews.Euler(turn);
    ModelTransform At(Vec3d jaws) =>
      new() {
        Translation = new FastVec3f(
          (float)((jaws.X - back - centre.X) / 16 / scale),
          (float)((jaws.Y - centre.Y) / 16 / scale),
          (float)((jaws.Z - centre.Z) / 16 / scale)
        ),
        Rotation = new FastVec3f(
          (float)ItemViews.Wrap(euler.X),
          (float)ItemViews.Wrap(euler.Y - AttachmentYaw),
          (float)ItemViews.Wrap(euler.Z)
        ),
        Origin = new FastVec3f(
          (float)(centre.X / 16),
          (float)(centre.Y / 16),
          (float)(centre.Z / 16)
        ),
        Scale = (float)scale,
        Rotate = true,
      };

    double thick = scale * lay.Extent(shut);
    return (
      At(WoodJaws),
      At(MetalJaws),
      thick <= NarrowUpTo ? "narrow"
      : thick <= MediumUpTo ? "medium"
      : "wide"
    );
  }

  /// <summary>The pose of a piece drawn as <paramref name="drawn"/>.</summary>
  /// <param name="drawn">The mesh in block units, in the frame of the collectible's shape.</param>
  /// <returns>The pose, or null for a mesh with no vertex.</returns>
  public static TongPose? PoseOf(MeshData drawn) {
    if (drawn.VerticesCount == 0)
      return null;
    double[] lo = [double.MaxValue, double.MaxValue, double.MaxValue];
    double[] hi = [double.MinValue, double.MinValue, double.MinValue];
    for (int i = 0; i < drawn.VerticesCount; i++)
      for (int a = 0; a < 3; a++) {
        lo[a] = Math.Min(lo[a], drawn.xyz[i * 3 + a] * 16.0);
        hi[a] = Math.Max(hi[a], drawn.xyz[i * 3 + a] * 16.0);
      }
    var corners = new Vec3d[8];
    for (int i = 0; i < 8; i++)
      corners[i] = new Vec3d(
        (i & 1) == 0 ? lo[0] : hi[0],
        (i & 2) == 0 ? lo[1] : hi[1],
        (i & 4) == 0 ? lo[2] : hi[2]
      );
    (ModelTransform wood, ModelTransform metal, string opening) = Compute(
      new ViewBox(
        corners[0],
        corners[7],
        [new Vec3d(1, 0, 0), new Vec3d(0, 1, 0), new Vec3d(0, 0, 1)],
        [corners],
        [
          [true, true, true, true, true, true],
        ]
      ),
      false
    );
    return new TongPose(Attributes(wood, metal, opening));
  }

  /// <summary>Sets the tongs attributes of <paramref name="collectible"/> to <paramref name="pose"/>, or back to its
  /// shape's. They are one per collectible and the game reads them right after <c>OnBeforeRender</c>, so call it there
  /// for every stack, on the client's main thread. Does nothing for a collectible that states a tongs transform of its
  /// own, has none from exlib, or is held as nothing.</summary>
  /// <param name="collectible">The collectible being drawn.</param>
  /// <param name="pose">The pose of the drawn mesh; null for a stack drawn as its shape.</param>
  public static void Hold(CollectibleObject collectible, TongPose? pose) {
    if (
      collectible.Attributes?.Token is not JObject attributes
      || attributes[AddedKey] == null
    )
      return;
    if (!Shaped.TryGetValue(collectible, out JObject? shaped)) {
      if (pose == null)
        return;
      shaped = Stated(collectible)!;
      Shaped.Add(collectible, shaped);
    }
    if (shaped[WoodKey]?["ScaleXYZ"]?.Value<float>("X") == 0)
      return;
    JObject worn = pose?.Attributes ?? shaped;
    var added = (JArray)attributes[AddedKey]!;
    foreach (string key in new[] { WoodKey, MetalKey, OpeningKey })
      if (worn[key] is { } value) {
        attributes[key] = value;
        if (added.All(n => (string?)n != key))
          added.Add(key);
      } else {
        attributes.Remove(key);
      }
  }

  // Adds those of `tongs` the collectible does not carry and notes their names.
  internal static void Add(CollectibleObject collectible, JObject tongs) {
    JObject attributes = collectible.Attributes?.Token is JObject own
      ? (JObject)own.DeepClone()
      : [];
    var added = new JArray();
    foreach (JProperty tong in tongs.Properties())
      if (attributes[tong.Name] == null) {
        attributes[tong.Name] = tong.Value;
        added.Add(tong.Name);
      }
    attributes[AddedKey] = added;
    collectible.Attributes = new JsonObject(attributes);
  }

  // Takes back what Add wrote, on this side or the other.
  internal static void Remove(CollectibleObject collectible) {
    Shaped.Remove(collectible);
    if (
      collectible.Attributes?.Token is not JObject attributes
      || attributes[AddedKey] is not JArray added
    )
      return;
    foreach (JToken name in added)
      attributes.Remove((string)name!);
    attributes.Remove(AddedKey);
  }

  /// <summary>The tongs attributes the load pass adds to <paramref name="collectible"/>. A work item and a piece
  /// drawing a game piece's shape take that piece's own, where it has them; a piece held as nothing gets ones that
  /// draw nothing; any other gets <see cref="Compute"/>'s. Null when it states a tongs transform of its own or has no
  /// drawn box.</summary>
  /// <param name="api">The api of the side whose world is loaded.</param>
  /// <param name="collectible">An item or block of a mod that depends on exlib.</param>
  /// <param name="hidden">Whether nothing of it shows in the hand.</param>
  /// <param name="index">The pass's index.</param>
  internal static JObject? AttributesFor(
    ICoreAPI api,
    CollectibleObject collectible,
    bool hidden,
    ViewIndex index
  ) {
    if (Stated(collectible) != null)
      return null;
    ViewBox? box = BoxOf(api, collectible, index);
    if (hidden) {
      ModelTransform nothing = ItemViews.HiddenHand;
      return Attributes(nothing, nothing, null);
    }
    CollectibleObject? twin = collectible switch {
      ItemWorkItem => ItemViews.WorkItemReference(api),
      Block block when box != null => ItemViews.VanillaShape(api, block, index),
      Item item when box != null => ItemViews.VanillaShape(api, item, index),
      _ => null,
    };
    if (twin != null && Stated(twin) is { } own)
      return own;
    if (box == null)
      return null;
    (ModelTransform wood, ModelTransform metal, string opening) = Compute(
      box,
      collectible is Block
    );
    return Attributes(wood, metal, opening);
  }

  // The tongs attributes a collectible carries; null when it carries no transform.
  private static JObject? Stated(CollectibleObject collectible) {
    if (collectible.Attributes?.Token is not JObject stated)
      return null;
    if (stated[WoodKey] == null && stated[MetalKey] == null)
      return null;
    var own = new JObject();
    foreach (string key in new[] { WoodKey, MetalKey, OpeningKey })
      if (stated[key] is { } value)
        own[key] = value.DeepClone();
    return own;
  }

  private static JObject Attributes(
    ModelTransform wood,
    ModelTransform metal,
    string? opening
  ) {
    var added = new JObject {
      [WoodKey] = JToken.FromObject(wood),
      [MetalKey] = JToken.FromObject(metal),
    };
    if (opening != null)
      added[OpeningKey] = opening;
    return added;
  }

  // The lay axis nearest the shape's y.
  private static int UpAxis(Lay lay) {
    int up = 0;
    for (int k = 1; k < 3; k++)
      if (Math.Abs(lay.Axes[k].Y) > Math.Abs(lay.Axes[up].Y))
        up = k;
    return up;
  }

  // The matrix that carries each axis of the lay onto its target.
  private static double[,] Turn(Lay lay, Vec3d[] to) {
    var turn = new double[3, 3];
    for (int k = 0; k < 3; k++)
      for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
          turn[i, j] += Lay.Component(to[k], i) * Lay.Component(lay.Axes[k], j);
    return turn;
  }
}

using System.Threading;
using ExpandedLib.Registries;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace ExpandedLib.Motion;

/// <summary>What a renderer in the world asks of the player's view: whether a box is worth drawing in a pass, and
/// whether it is far enough to stand still. One a client; main thread only.</summary>
public sealed class MotionView {
  private const string CacheKey = "exlib-motion-view";
  private const int Buckets = 4096;

  private readonly ICoreClientAPI _capi;
  private readonly int[] _dirtied = new int[Buckets];

  private MotionView(ICoreClientAPI capi) {
    _capi = capi;
    // A chunk may load off the main thread.
    capi.Event.ChunkDirty += (chunk, _, _) =>
      Interlocked.Increment(ref _dirtied[Bucket(chunk.X, chunk.Y, chunk.Z)]);
  }

  /// <summary>The view of <paramref name="capi"/>'s player.</summary>
  /// <param name="capi">The client.</param>
  public static MotionView For(ICoreClientAPI capi) =>
    ObjectCacheUtil.GetOrCreate(capi, CacheKey, () => new MotionView(capi));

  private IBlockAccessor? _blocks;

  internal IBlockAccessor Blocks => _blocks ??= _capi.World.BlockAccessor;

  // What one pass reads of the player once, for every box it judges.
  internal readonly record struct Eye(
    FrustumCulling Culler,
    Vec3d Camera,
    int PauseBlocks
  );

  internal Eye Look() {
    IClientPlayer player = _capi.World.Player;
    return new Eye(
      _capi.Render.DefaultFrustumCuller,
      player.Entity.CameraPos,
      MotionPausePreference.BlocksFor(player.PlayerUID)
    );
  }

  /// <summary>Whether any of <paramref name="box"/> can show in the pass being drawn: inside the pass's frustum
  /// and, by horizontal distance, inside the player's view distance or the range of the shadow map.</summary>
  /// <remarks>Ask during the pass: the game sets its frustum anew before each. A shadow pass looks from the sun, so
  /// it takes a box behind the player whose shadow falls into view.</remarks>
  /// <param name="box">World blocks, the height counted through the dimensions
  /// (<see cref="BlockPos.InternalY"/>).</param>
  /// <param name="stage">The pass being drawn.</param>
  public bool Sees(Cuboidd box, EnumRenderStage stage) =>
    Sees(_capi.Render.DefaultFrustumCuller, box, stage);

  internal static bool Sees(
    FrustumCulling culler,
    Cuboidd box,
    EnumRenderStage stage
  ) {
    var sphere = new Sphere(
      (float)((box.X1 + box.X2) / 2),
      (float)((box.Y1 + box.Y2) / 2),
      (float)((box.Z1 + box.Z2) / 2),
      (float)(box.X2 - box.X1),
      (float)(box.Y2 - box.Y1),
      (float)(box.Z2 - box.Z1)
    );
    return stage is EnumRenderStage.ShadowFar or EnumRenderStage.ShadowNear
      ? culler.InFrustumShadowPass(sphere)
      : culler.InFrustumAndRange(sphere, true, EnumLodPool.Everywhere);
  }

  /// <summary>Whether <paramref name="box"/> is past the distance at which moving parts stand still, the player's
  /// <c>motionpause</c> preference.</summary>
  /// <param name="box">As in <see cref="Sees"/>; its nearest point counts.</param>
  /// <returns>Always false while the preference is 0.</returns>
  public bool Paused(Cuboidd box) => Paused(Look(), box);

  internal static bool Paused(in Eye eye, Cuboidd box) {
    int blocks = eye.PauseBlocks;
    if (blocks <= 0)
      return false;
    Vec3d camera = eye.Camera;
    double x = GameMath.Clamp(camera.X, box.X1, box.X2) - camera.X;
    double y = GameMath.Clamp(camera.Y, box.Y1, box.Y2) - camera.Y;
    double z = GameMath.Clamp(camera.Z, box.Z1, box.Z2) - camera.Z;
    return x * x + y * y + z * z > (double)blocks * blocks;
  }

  // Counts up when the chunk of the cell is marked dirty; two chunks may share a count, which costs a new choice of
  // the lit cell and loses none.
  internal int LightStamp(BlockPos cell) =>
    Volatile.Read(
      ref _dirtied[Bucket(cell.X >> 5, cell.InternalY >> 5, cell.Z >> 5)]
    );

  private static int Bucket(int x, int y, int z) =>
    (x * 73856093 ^ y * 19349663 ^ z * 83492791) & (Buckets - 1);
}

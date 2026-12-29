using System;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Molten;

/// <summary>Implemented by block entities that pour from a spout their block declares as <c>moltenSpout</c>.</summary>
public interface IMoltenStreamSource {
  /// <summary>Whether the last drain tick moved more than 0 units out of the source.</summary>
  bool Pouring { get; }

  /// <summary>Height in voxels, in the frame of the block's <c>moltenSpout</c>, of the receiver's metal surface the
  /// stream lands on now, or of its floor while it holds none. Null when no receiver stands in reach, which leaves
  /// the spout's declared landing.</summary>
  float? StreamFoot { get; }
}

/// <summary>The pouring state of one spout and the client's column and sparks that show it. The owning entity
/// feeds it each drain tick on the server and forwards its lifecycle on the client.</summary>
/// <param name="owner">The entity that is marked dirty and whose side and ticks drive the stream. The column is
/// drawn in its cell, by the spout its block declares unless <see cref="Spout"/> answers another.</param>
public sealed class MoltenStream(BlockEntity owner) {
  private const int SparkIntervalMs = 250;

  // Least change in voxels of the foot that redraws the column, and the shortest column it leaves under the lip.
  private const float FootStep = 0.05f;
  private const float MinColumn = 0.5f;

  private readonly BlockPos? _origin;
  private readonly MoltenSpout? _fixedSpout;
  private readonly float _fixedTurn;
  private MoltenStreamRenderer? _renderer;
  private MoltenRenderer? _surface;
  private MoltenSpout? _spout;
  private MoltenSpout? _chosen;
  private bool _building;
  private float _rotationY;
  private float _landing;
  private string _stackMetal = "";
  private ItemStack? _stack;
  private bool _sparksRegistered;

  /// <summary>A stream whose spout stands in a cell the owner's block does not draw: a part cell of a
  /// multiblock, whose owner is the principal's entity.</summary>
  /// <param name="owner">The entity that is marked dirty and whose side and ticks drive the stream.</param>
  /// <param name="origin">The cell the column is drawn in and the sparks rise from.</param>
  /// <param name="spout">The spout in the cell's shape frame.</param>
  /// <param name="turnRad">The cell's turn about Y in radians.</param>
  public MoltenStream(
    BlockEntity owner,
    BlockPos origin,
    MoltenSpout spout,
    float turnRad
  )
    : this(owner) {
    _origin = origin;
    _fixedSpout = spout;
    _fixedTurn = turnRad;
  }

  /// <summary>Where the stream's foot stands now, in voxels of the spout's shape frame; null keeps the spout's
  /// declared landing. Read on the client each time the column is refreshed.</summary>
  public Func<float?>? Foot { get; set; }

  /// <summary>The spout the owner pours by now, read at each build and refresh; a change of instance rebuilds the
  /// column. Null, or a null result, leaves the block's <c>moltenSpout</c>. A stream made with a fixed spout ignores
  /// it.</summary>
  public Func<MoltenSpout?>? Spout { get; set; }

  /// <summary>Whether a null <see cref="Spout"/> result draws nothing instead of falling back to the block's
  /// <c>moltenSpout</c>; for the second stream of an owner whose block declares the first's.</summary>
  public bool SpoutOnly { get; set; }

  private MoltenSpout? Declared =>
    _fixedSpout
    ?? Spout?.Invoke()
    ?? (SpoutOnly ? null : MoltenSpout.Of(owner.Block));

  private BlockPos Origin => _origin ?? owner.Pos;

  /// <summary>Drain ticks in a row without metal over which a running stream keeps running, for a source whose metal
  /// passes in shares some ticks apart; 0 or more, 0 by default.</summary>
  public int HoldTicks { get; set; }

  private int _idleTicks;

  /// <summary>Whether the source moved more than 0 units on its last drain tick, or on one of the
  /// <see cref="HoldTicks"/> before it.</summary>
  public bool Pouring { get; private set; }

  /// <summary>Code of the metal being poured; empty before the first pour.</summary>
  public string Metal { get; private set; } = "";

  /// <summary>Temperature in C of the metal being poured.</summary>
  public float Temperature { get; private set; }

  /// <summary>The molten surface on the trough floor while the source pours, in voxels of the spout's shape frame
  /// before the block's rotation; its far edge in z is the stream's far face.</summary>
  /// <returns>Null while not pouring and for a spout that names no trough.</returns>
  public Cuboidf? Surface => Pouring ? Declared?.SurfaceBox : null;

  #region Server

  /// <summary>Records one drain tick. Marks the entity dirty, without retesselation, only when the pour starts,
  /// stops (<see cref="HoldTicks"/> ticks late) or changes metal.</summary>
  /// <param name="pouring">Whether the tick moved more than 0 units.</param>
  /// <param name="metal">Code of the metal drained; ignored when not pouring.</param>
  /// <param name="temperatureC">The source cell's temperature in C; ignored when not pouring.</param>
  public void Update(bool pouring, string metal, float temperatureC) {
    if (pouring)
      _idleTicks = 0;
    else if (Pouring && _idleTicks < HoldTicks) {
      _idleTicks++;
      return;
    }
    bool changed = pouring != Pouring || (pouring && metal != Metal);
    Pouring = pouring;
    if (pouring) {
      Metal = metal;
      Temperature = temperatureC;
    }
    if (changed)
      owner.MarkDirty();
  }

  #endregion

  #region Serialization

  /// <summary>Declares the state's tree keys.</summary>
  /// <param name="state">The owner's state.</param>
  /// <param name="keyPrefix">Put before each key (its first letter raised) so that an owner of several streams
  /// keeps them apart; empty keeps the plain keys.</param>
  public void Declare(ExBlockState state, string keyPrefix = "") =>
    state.Tree(
      Key(keyPrefix, "stream"),
      tree => {
        tree.SetBool(Key(keyPrefix, "streamPouring"), Pouring);
        tree.SetString(Key(keyPrefix, "streamMetal"), Metal);
        tree.SetFloat(Key(keyPrefix, "streamTemperature"), Temperature);
      },
      (tree, world) => {
        Pouring = tree.GetBool(Key(keyPrefix, "streamPouring"));
        Metal = tree.GetString(Key(keyPrefix, "streamMetal"), "");
        Temperature = tree.GetFloat(Key(keyPrefix, "streamTemperature"));
      }
    );

  /// <summary>The tree key <paramref name="name"/> under <paramref name="prefix"/>: the name alone for an empty
  /// prefix, else the prefix with the name's first letter raised.</summary>
  /// <param name="prefix">The owner's key prefix; may be empty.</param>
  /// <param name="name">The plain key, not empty when <paramref name="prefix"/> is not.</param>
  public static string Key(string prefix, string name) =>
    prefix.Length == 0
      ? name
      : prefix + char.ToUpperInvariant(name[0]) + name[1..];

  #endregion

  #region Client

  /// <summary>Builds the column for the owner's current block, replacing any earlier one. Does nothing off the
  /// client or when the block declares no spout.</summary>
  public void Build() {
    Dispose();
    if (owner.Api is not ICoreClientAPI capi)
      return;

    _chosen = Spout?.Invoke();
    _spout =
      _fixedSpout
      ?? _chosen
      ?? (SpoutOnly ? null : MoltenSpout.Of(owner.Block));
    if (_spout == null)
      return;

    _rotationY =
      _fixedSpout != null
        ? _fixedTurn
        : (owner.Block.Shape?.rotateY ?? 0f) * GameMath.DEG2RAD;
    _building = true;
    Mount(capi, LandingNow());
    if (_spout.SurfaceBox is { } box) {
      _surface = new MoltenRenderer(
        Origin,
        capi,
        [box],
        _rotationY,
        box.Y2 / 16f,
        0.01f
      );
      capi.Event.RegisterRenderer(_surface, EnumRenderStage.Opaque);
    }

    if (!_sparksRegistered) {
      owner.RegisterGameTickListener(_ => Sparks(), SparkIntervalMs);
      _sparksRegistered = true;
    }
    Refresh();
    _building = false;
  }

  private float LandingNow() {
    if (_spout == null)
      return 0f;
    float foot = Foot?.Invoke() ?? _spout.Landing;
    return Math.Min(foot, _spout.Lip.Y - MinColumn);
  }

  private void Mount(ICoreClientAPI capi, float landing) {
    _renderer?.Dispose();
    _landing = landing;
    _renderer = new MoltenStreamRenderer(
      Origin,
      capi,
      _spout! with {
        Landing = landing,
      },
      _rotationY
    );
    capi.Event.RegisterRenderer(_renderer, EnumRenderStage.Opaque);
  }

  /// <summary>Pushes the pouring state, metal and temperature into the column after the tree changed, and
  /// redraws the column when its foot has moved with the receiver's surface.</summary>
  public void Refresh() {
    if (
      !_building
      && _fixedSpout == null
      && Spout != null
      && owner.Api is ICoreClientAPI
      && !ReferenceEquals(Spout(), _chosen)
    ) {
      Build();
      return;
    }
    if (_renderer == null || owner.Api is not ICoreClientAPI capi)
      return;

    float landing = LandingNow();
    if (Math.Abs(landing - _landing) > FootStep)
      Mount(capi, landing);

    if (Metal != _stackMetal) {
      _stackMetal = Metal;
      _stack = ResolveMetal(owner.Api.World, Metal);
    }
    _renderer.MetalStack = _stack;
    _renderer.Temperature = Temperature;
    _renderer.Visible = Pouring && _stack != null;
    if (_surface != null) {
      _surface.MetalStack = _stack;
      _surface.Temperature = Temperature;
      _surface.FillRatio = Pouring && _stack != null ? 1f : 0f;
    }
  }

  private static ItemStack? ResolveMetal(IWorldAccessor world, string code) {
    if (code.Length == 0)
      return null;
    var loc = new AssetLocation(code);
    if (world.GetItem(loc) is { } item)
      return new ItemStack(item);
    return world.GetBlock(loc) is { } block ? new ItemStack(block) : null;
  }

  private void Sparks() {
    if (!Pouring || _spout == null || owner.Api is not { } api)
      return;

    Refresh();
    Cuboidf box = StreamRenderer.StreamBox(
      _spout.Lip,
      _landing,
      _spout.Width,
      _spout.Depth,
      _rotationY
    );
    ExParticles.MetalSparks(
      api.World,
      new Vec3d(
        Origin.X + (box.X1 + box.X2) / 32.0,
        Origin.Y + box.Y1 / 16.0,
        Origin.Z + (box.Z1 + box.Z2) / 32.0
      ),
      Temperature
    );
  }

  /// <summary>Unregisters and frees the column and the trough surface.</summary>
  public void Dispose() {
    _renderer?.Dispose();
    _renderer = null;
    _surface?.Dispose();
    _surface = null;
  }

  #endregion
}

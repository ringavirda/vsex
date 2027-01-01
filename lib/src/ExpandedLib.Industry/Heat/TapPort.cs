using System;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Molten;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ExpandedLib.Industry.Heat;

/// <summary>The state of one tap-hole: the plug, the pour into what stands under the spout and the stream that
/// shows it. The host block entity owns one, forwards its lifecycle and persists it through
/// <see cref="Declare"/>. A new port is plugged.</summary>
public sealed class TapPort {
  // Milliseconds without an accepted pour after which the stream is taken to have stopped, for a source that
  // stops draining without telling the port.
  private const long StreamStaleMs = 3000;

  private readonly BlockEntity _host;
  private readonly Func<BlockPos?> _spout;
  private readonly System.Func<BlockPos, ILiquidMetalSink?> _sink;
  private readonly MoltenStream _stream;
  private readonly BlockPos? _cell;
  private long _lastPourMs;

  /// <summary>A port in the host's own cell, its column drawn by the block's <c>moltenSpout</c>.</summary>
  /// <param name="host">The block entity that owns the port and is marked dirty by it.</param>
  /// <param name="spout">The cell the tap pours into; null when the block names none, which takes no metal.</param>
  /// <param name="sink">What takes metal in that cell, or null when nothing does. Asked at each pour; a sink
  /// refuses by its <c>CanReceive</c> or by leaving the amount as it was.</param>
  public TapPort(
    BlockEntity host,
    Func<BlockPos?> spout,
    System.Func<BlockPos, ILiquidMetalSink?> sink
  )
    : this(host, null, spout, sink, new MoltenStream(host)) { }

  /// <summary>A port in a cell the host's block does not occupy alone: a part cell of a multiblock whose
  /// principal's entity is the host.</summary>
  /// <param name="host">The principal's entity, marked dirty by the port.</param>
  /// <param name="cell">The world cell of the hole; the position the column is drawn in.</param>
  /// <param name="moltenSpout">The spout in the cell's shape frame.</param>
  /// <param name="turnRad">The cell's turn about Y in radians.</param>
  /// <param name="spout">The cell the tap pours into; null when none is named, which takes no metal.</param>
  /// <param name="sink">What takes metal in that cell, or null when nothing does. Asked at each pour; a sink
  /// refuses by its <c>CanReceive</c> or by leaving the amount as it was.</param>
  public TapPort(
    BlockEntity host,
    BlockPos cell,
    MoltenSpout moltenSpout,
    float turnRad,
    Func<BlockPos?> spout,
    System.Func<BlockPos, ILiquidMetalSink?> sink
  )
    : this(
      host,
      cell,
      spout,
      sink,
      new MoltenStream(host, cell, moltenSpout, turnRad)
    ) { }

  private TapPort(
    BlockEntity host,
    BlockPos? cell,
    Func<BlockPos?> spout,
    System.Func<BlockPos, ILiquidMetalSink?> sink,
    MoltenStream stream
  ) {
    _host = host;
    _cell = cell;
    _spout = spout;
    _sink = sink;
    _stream = stream;
    _stream.Foot = () => StreamFoot;
  }

  /// <summary>Whether this hole lets its metal fall through <see cref="Floor"/> when no sink stands under it,
  /// asked at each use. Null, or false, holds the metal back.</summary>
  public Func<bool>? Spills { get; init; }

  /// <summary>Lands metal that falls from the spout cell and returns the units that left the source, 0 to the
  /// stack's size. Called with the spout cell, the molten stack and its temperature in degrees Celsius.</summary>
  public System.Func<BlockPos, ItemStack, float, int>? Floor { get; init; }

  /// <summary>Whether this sink is handed the metal without its <c>CanReceive</c> being asked, for one that
  /// acts on an offer it then refuses; its <c>ReceiveLiquidMetal</c> must do all the refusing. Null, or false,
  /// hands a sink nothing while its <c>CanReceive</c> answers false.</summary>
  public System.Func<ILiquidMetalSink, bool>? SkipsCanReceive { get; init; }

  /// <summary>Height in voxels, in the spout cell's own frame, of the metal the sink in that cell holds; null
  /// for a sink that shows none, which leaves the spout's declared landing.</summary>
  public System.Func<BlockPos, float?>? SinkLevel { get; init; }

  /// <summary>Whether plugging or breaking out redraws the host's block on the client, for a host whose mesh
  /// shows the plug; false syncs the entity alone.</summary>
  public bool RedrawOnPlug { get; init; }

  /// <summary>The world cell of the hole.</summary>
  public BlockPos Pos => _cell ?? _host.Pos;

  /// <summary>Whether the hole is stopped with its plug.</summary>
  public bool IsPlugged { get; private set; } = true;

  /// <summary>The uid of the player who broke the plug out, saved with the hole; empty while it is plugged and when
  /// nobody is known to have opened it.</summary>
  public string OpenedByUid { get; private set; } = "";

  /// <summary>Whether the last pour moved more than 0 units.</summary>
  public bool Pouring => _stream.Pouring;

  /// <summary>The molten surface drawn on the trough floor while the hole pours, in voxels of the hole's cell
  /// frame before its turn; its far edge in z is the lip's. Null while not pouring and for a hole with no
  /// trough.</summary>
  public Cuboidf? Surface => _stream.Surface;

  /// <summary>Height in voxels, in the hole's cell frame, of what the stream lands on: the metal in the sink,
  /// or the floor a spilling hole's stream falls to. Null when neither is there.</summary>
  public float? StreamFoot {
    get {
      if (_host.Api == null || _spout() is not { } spout)
        return null;
      if (SinkLevel?.Invoke(spout) is { } level)
        return level + (spout.Y - Pos.Y) * 16f;
      return
        Floor != null
        && Spills?.Invoke() == true
        && MoltenSpill.FallCell(_host.Api.World.BlockAccessor, spout)
          is { } cell
        ? (cell.Y - Pos.Y) * 16f
        : null;
    }
  }

  #region Lifecycle

  /// <summary>Builds the column for the host's current block on the client; the host calls it from Initialize
  /// and when its block is exchanged.</summary>
  public void Build() => _stream.Build();

  /// <summary>Frees the column; the host calls it when it is removed or unloaded.</summary>
  public void Dispose() => _stream.Dispose();

  /// <summary>Pushes the pouring state into the column after the host's tree changed; client-side.</summary>
  public void Refresh() => _stream.Refresh();

  /// <summary>Stops the hole or breaks its plug out, and syncs the host (see <see cref="RedrawOnPlug"/>);
  /// plugging ends the pour.
  /// Server side.</summary>
  public void SetPlugged(bool plugged) => SetPlugged(plugged, "");

  /// <summary><see cref="SetPlugged(bool)"/> by a player, kept as <see cref="OpenedByUid"/>.</summary>
  /// <param name="plugged">True to stop the hole, false to break its plug out.</param>
  /// <param name="byUid">The acting player's uid; empty for nobody. A hole already as asked keeps its opener.</param>
  public void SetPlugged(bool plugged, string byUid) {
    if (IsPlugged == plugged)
      return;
    IsPlugged = plugged;
    OpenedByUid = plugged ? "" : byUid;
    if (plugged)
      EndPour();
    _host.MarkDirty(RedrawOnPlug);
  }

  #endregion

  #region Serialization

  /// <summary>Declares the plug's and the stream's tree keys on the host's state: <c>plugged</c>, <c>openedBy</c>,
  /// <c>streamPouring</c>, <c>streamMetal</c> and <c>streamTemperature</c>. A tree without the plug's key loads
  /// plugged; <c>openedBy</c> is absent while <see cref="OpenedByUid"/> is empty.</summary>
  /// <param name="state">The host's state.</param>
  /// <param name="keyPrefix">Put before each key (its first letter raised) for a host of several holes; empty
  /// keeps the plain keys.</param>
  public void Declare(ExBlockState state, string keyPrefix = "") {
    _stream.Declare(state, keyPrefix);
    string plugged = MoltenStream.Key(keyPrefix, "plugged");
    state.Tree(
      plugged,
      tree => tree.SetBool(plugged, IsPlugged),
      (tree, world) => IsPlugged = tree.GetBool(plugged, true)
    );
    state.String(
      MoltenStream.Key(keyPrefix, "openedBy"),
      () => OpenedByUid.Length > 0 ? OpenedByUid : null,
      v => OpenedByUid = v ?? ""
    );
  }

  #endregion

  #region Pouring

  /// <summary>Pours into the sink under the spout, or through <see cref="Floor"/> for a spilling hole with none,
  /// and records the tick in the stream. Server side.</summary>
  /// <param name="moltenMetal">The molten stack on offer; its size is the units. Null pours nothing.</param>
  /// <param name="temperature">Metal temperature in degrees Celsius.</param>
  /// <returns>The units that left the source; 0 while plugged.</returns>
  public int TryPour(ItemStack? moltenMetal, float temperature) {
    int accepted = Pour(moltenMetal, temperature);
    if (accepted > 0)
      _lastPourMs = _host.Api.World.ElapsedMilliseconds;
    _stream.Update(
      accepted > 0,
      moltenMetal?.Collectible?.Code?.ToString() ?? "",
      temperature
    );
    return accepted;
  }

  /// <summary>Records that the source stopped pouring.</summary>
  public void EndPour() => _stream.Update(false, "", 0f);

  /// <summary>Ends the pour when no pour was accepted for more than 3 s of world time; the host calls it from a
  /// server tick.</summary>
  public void EndStalePour() {
    if (
      _stream.Pouring
      && _host.Api.World.ElapsedMilliseconds - _lastPourMs > StreamStaleMs
    )
      EndPour();
  }

  private int Pour(ItemStack? moltenMetal, float temperature) {
    if (IsPlugged || moltenMetal == null || _spout() is not { } spout)
      return 0;

    if (_sink(spout) is not { } sink)
      return Spills?.Invoke() == true
        ? Floor?.Invoke(spout, moltenMetal, temperature) ?? 0
        : 0;

    if (SkipsCanReceive?.Invoke(sink) != true && !sink.CanReceive(moltenMetal))
      return 0;

    sink.BeginFill(Vec3d.Zero);
    // amount is passed by ref and decremented to the leftover; the difference is what was accepted.
    int requested = moltenMetal.StackSize;
    int amount = requested;
    sink.ReceiveLiquidMetal(moltenMetal, ref amount, temperature);
    if (amount < requested)
      sink.OnPourOver();

    return requested - amount;
  }

  #endregion
}

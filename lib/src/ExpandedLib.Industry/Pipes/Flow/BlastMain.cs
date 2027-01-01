using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.FastForwarding;
using ExpandedLib.Networks;
using Vintagestory.API.MathTools;
using IBlockAccessor = Vintagestory.API.Common.IBlockAccessor;
using IWorldAccessor = Vintagestory.API.Common.IWorldAccessor;

namespace ExpandedLib.Industry.Pipes;

/// <summary>What the blowers and the furnaces on each air main last told each other: each blower's offer
/// with its span and time, the gauge the furnace last settled the main at, each furnace's line resistance
/// and the main's own. A network rebuilt by a pipe change starts with nothing recorded. The blowers' side;
/// a furnace draws through <see cref="Heat.AirPort"/>.</summary>
public static class BlastMain {
  internal sealed class Ledger {
    public readonly Dictionary<BlockPos, List<Offer>> Offers = [];
    public float SettledGaugeKPa;
    public long? SettledAtMs;
    public readonly Dictionary<BlockPos, Consumer> Consumers = [];
    public readonly Dictionary<BlockPos, BlockPos> Inlets = [];
    public int ResistanceNodes = -1;
    public List<BlockPos> ResistanceEnds = [];
    public int ResistanceInlets;
    public float MainK;
  }

  internal readonly record struct Consumer(
    float LineK,
    long AtMs,
    IReadOnlyList<BlockPos> Taps
  );

  // CursorHours is the replay step an offer was made in, 0 for a live one.
  internal readonly record struct Offer(
    float RateLps,
    float SpanSeconds,
    long AtMs,
    double CursorHours = 0.0
  );

  internal static readonly ConditionalWeakTable<PipeNetwork, Ledger> Ledgers =
    new();

  /// <summary>Blows <paramref name="litres"/> of air from a producer into <paramref name="main"/> and records what the
  /// main counted of it, headroom or none, as its offer (<see cref="RecordOffer"/>). A ceiling of 1 atm fills the pool to
  /// 1 atm and records a stopped producer. A main a consumer settled within twice <paramref name="seconds"/>, 2 s at the
  /// least, fills to the settled gauge at most. An <paramref name="inlet"/> whose block is no
  /// <see cref="BlockNetworkNode"/> shows a pipe's gas leak on each connector face that opens on air.</summary>
  /// <param name="main">The main blown into.</param>
  /// <param name="producer">The producer's position, its key on the main.</param>
  /// <param name="inlet">The node of <paramref name="main"/> the producer blows into.</param>
  /// <param name="litres">Litres of air pushed; 0 or under pushes nothing and records a stopped producer.</param>
  /// <param name="seconds">Seconds of blowing the litres cover; 0 or under pushes and records nothing.</param>
  /// <param name="temperature">Temperature of the air in degrees Celsius.</param>
  /// <param name="ceilingAtm">The absolute pressure in atm the producer can raise the main to; 1 or over.</param>
  /// <returns>Litres landed, the change of the main's pool; 0 on a main with no server world, as on a
  /// client.</returns>
  /// <exception cref="ArgumentOutOfRangeException"><paramref name="ceilingAtm"/> is under 1.</exception>
  public static float Blow(
    PipeNetwork main,
    BlockPos producer,
    BlockPos inlet,
    float litres,
    float seconds,
    float temperature,
    float ceilingAtm
  ) {
    if (ceilingAtm < 1f)
      throw new ArgumentOutOfRangeException(
        nameof(ceilingAtm),
        ceilingAtm,
        "A blower's ceiling is at least 1 atm."
      );
    if (seconds <= 0f || main.NetworkSystem?.ServerWorld is not { } world)
      return 0f;
    double offered = main.OfferedTotalLitres;
    float before = main.State?.Volume ?? 0f;
    if (litres > 0f) {
      main.ProduceGas(
        litres,
        temperature,
        "Air",
        world.BlockAccessor,
        ceilingAtm,
        bypassLeakCap: false,
        SettledKPa(main, world.ElapsedMilliseconds, Math.Max(2f * seconds, 2f))
          is { } gauge
          ? 1f + gauge / BlastOperatingPoint.AtmosphereKPa
          : null
      );
      LeakOpenInlet(world, inlet, main.NetworkType);
    }
    RecordOffer(
      main,
      producer,
      inlet,
      (float)(main.OfferedTotalLitres - offered),
      seconds,
      world.ElapsedMilliseconds
    );
    return Math.Max(0f, (main.State?.Volume ?? 0f) - before);
  }

  // The network's leak pass reads only cells whose block is a network node.
  private static void LeakOpenInlet(
    IWorldAccessor world,
    BlockPos inlet,
    string networkType
  ) {
    IBlockAccessor blocks = world.BlockAccessor;
    if (
      blocks.GetBlock(inlet) is BlockNetworkNode
      || NetworkMembership.Resolve(blocks, inlet, networkType) is not { } member
    )
      return;
    BlockEntityPipe.SpawnGasLeakAt(
      world,
      inlet,
      [
        .. BlockFacing.ALLFACES.Where(face =>
          member.HasConnectorAt(blocks, inlet, face)
          && blocks.GetBlock(inlet.AddCopy(face)).FirstCodePart() == "air"
        ),
      ],
      1f
    );
  }

  /// <summary>Records a producer's offer on <paramref name="net"/>: <paramref name="litres"/> counted into
  /// <see cref="PipeNetwork.OfferedTotalLitres"/> over the <paramref name="spanSeconds"/> before
  /// <paramref name="atMs"/>. An offer starts where the producer's last one ends when that is within
  /// <paramref name="spanSeconds"/> of <paramref name="atMs"/>, else it replaces the producer's earlier offers.
  /// 0 litres records a stopped producer; a span of 0 or under records nothing.</summary>
  /// <remarks>The world's clock stands still across a fast-forward replay's steps, so a replayed offer replaces the
  /// earlier ones and is still to be blown from <paramref name="atMs"/>: a consumer reads it whole in the step after, and the last of a
  /// replay over the span after it, as a live one.</remarks>
  /// <param name="net">The main the producer blew into.</param>
  /// <param name="producer">The producer's position, its key on the main.</param>
  /// <param name="inlet">The node of <paramref name="net"/> the producer blows into, where the air's path to each
  /// furnace starts.</param>
  /// <param name="litres">Litres the offer added to the main's offered total.</param>
  /// <param name="spanSeconds">Seconds of blowing the offer covers.</param>
  /// <param name="atMs">The world's elapsed milliseconds at the offer.</param>
  public static void RecordOffer(
    PipeNetwork net,
    BlockPos producer,
    BlockPos inlet,
    float litres,
    float spanSeconds,
    long atMs
  ) {
    if (spanSeconds <= 0f)
      return;
    Ledger ledger = Ledgers.GetOrCreateValue(net);
    ledger.Inlets[producer.Copy()] = inlet.Copy();
    if (!ledger.Offers.TryGetValue(producer, out List<Offer>? chain)) {
      chain = [];
      ledger.Offers[producer.Copy()] = chain;
    }
    float rate = Math.Max(0f, litres) / spanSeconds;
    if (FastForward.Replaying) {
      chain.Clear();
      chain.Add(new Offer(rate, spanSeconds, atMs, FastForward.CursorHours));
      return;
    }
    long startMs = atMs;
    if (chain.Count > 0) {
      long lastEndMs = EndMs(chain[^1]);
      if (Math.Abs(atMs - lastEndMs) <= spanSeconds * 1000f)
        startMs = lastEndMs;
    }
    if (startMs == atMs)
      chain.Clear();
    else
      chain.RemoveAll(offer => EndMs(offer) <= atMs);
    chain.Add(new Offer(rate, spanSeconds, startMs));
  }

  internal static long EndMs(Offer offer) =>
    offer.AtMs + (long)(offer.SpanSeconds * 1000f);

  /// <summary>Litres of the producers' last offers on <paramref name="net"/> still to be blown at
  /// <paramref name="nowMs"/>: each offer is spread evenly over the span after it, so what is left is its
  /// litres times the share of the span not yet elapsed. In a fast-forward replay an offer of an earlier step is blown.
  /// 0 on a main with no recorded producer.</summary>
  public static double UnblownLitres(PipeNetwork net, long nowMs) {
    if (!Ledgers.TryGetValue(net, out Ledger? ledger))
      return 0.0;
    double unblown = 0.0;
    foreach (Offer offer in ledger.Offers.Values.SelectMany(chain => chain)) {
      if (FastForward.Replaying && offer.CursorHours != FastForward.CursorHours)
        continue;
      float age = Math.Clamp(
        (nowMs - offer.AtMs) / 1000f,
        0f,
        offer.SpanSeconds
      );
      unblown += offer.RateLps * (offer.SpanSeconds - age);
    }
    return unblown;
  }

  /// <summary>Records the gauge in kPa a consumer left <paramref name="net"/> at, at
  /// <paramref name="atMs"/>.</summary>
  public static void RecordSettle(PipeNetwork net, float gaugeKPa, long atMs) {
    Ledger ledger = Ledgers.GetOrCreateValue(net);
    ledger.SettledGaugeKPa = gaugeKPa;
    ledger.SettledAtMs = atMs;
  }

  /// <summary>The gauge in kPa a producer of <paramref name="net"/> blows against at
  /// <paramref name="nowMs"/>: the consumer's last settled gauge when it settled within
  /// <paramref name="maxAgeSeconds"/>, else <paramref name="poolGaugeKPa"/>, the main's own pool.</summary>
  public static float BackPressureKPa(
    PipeNetwork net,
    float poolGaugeKPa,
    long nowMs,
    float maxAgeSeconds
  ) => SettledKPa(net, nowMs, maxAgeSeconds) ?? poolGaugeKPa;

  // The gauge a consumer last settled the main at, null when none settled it within maxAgeSeconds.
  private static float? SettledKPa(
    PipeNetwork net,
    long nowMs,
    float maxAgeSeconds
  ) =>
    Ledgers.TryGetValue(net, out Ledger? ledger)
    && ledger.SettledAtMs is { } settledAt
    && nowMs - settledAt <= maxAgeSeconds * 1000f
      ? ledger.SettledGaugeKPa
      : null;

  /// <summary>The gauge in kPa a producer blows against on <paramref name="main"/> now:
  /// <see cref="BackPressureKPa"/> at the clock of the main's server world over the main's own pool; the pool's
  /// gauge on a main with no server world, as on a client.</summary>
  /// <param name="main">The main blown into.</param>
  /// <param name="maxAgeSeconds">Seconds a consumer's settled gauge stays readable.</param>
  public static float GaugeKPa(PipeNetwork main, float maxAgeSeconds) {
    float pool = BlastOperatingPoint.GaugeKPa(main.State?.Pressure ?? 0f);
    return main.NetworkSystem?.ServerWorld is { } world
      ? BackPressureKPa(main, pool, world.ElapsedMilliseconds, maxAgeSeconds)
      : pool;
  }

  /// <summary>The furnaces with an entry on <paramref name="net"/>.</summary>
  public static int ConsumerCount(PipeNetwork net) =>
    Ledgers.TryGetValue(net, out Ledger? ledger) ? ledger.Consumers.Count : 0;

  /// <summary>The resistance in kPa per (m3/s)^2 of a main of <paramref name="nodes"/> along the path the air takes
  /// from the nearest of <paramref name="inlets"/> to each of <paramref name="taps"/>, through the fewest joined nodes;
  /// a node no such path crosses adds nothing. Each node on a path is a metre at its tier's
  /// <see cref="BlastOperatingPoint.FrictionPaPerM3s2"/>, counted once however many paths share it; a turn adds one
  /// velocity head, ten metres of riveted straight; an inlet or a tap is no turn. 0 when no tap is joined to an inlet.</summary>
  /// <param name="nodes">The main's nodes.</param>
  /// <param name="inlets">The nodes the blowers blow into; one not in <paramref name="nodes"/> is ignored.</param>
  /// <param name="taps">The nodes the furnaces draw at; one not joined to an inlet is ignored.</param>
  /// <param name="tierAt">The pipe tier at a node, or null for none.</param>
  /// <param name="jointAt">Whether the node at a position is joined to its neighbour on a face; a neighbour in
  /// <paramref name="nodes"/> that it is not joined to does not count.</param>
  public static float Resistance(
    IReadOnlyCollection<BlockPos> nodes,
    IReadOnlyCollection<BlockPos> inlets,
    IReadOnlyCollection<BlockPos> taps,
    Func<BlockPos, string?> tierAt,
    Func<BlockPos, BlockFacing, bool> jointAt
  ) {
    var set = new HashSet<BlockPos>(nodes);
    // Each reached node's face toward the inlet it is reached from; null at an inlet.
    var upstream = new Dictionary<BlockPos, BlockFacing?>();
    var queue = new Queue<BlockPos>();
    foreach (BlockPos inlet in inlets)
      if (set.Contains(inlet) && upstream.TryAdd(inlet, null))
        queue.Enqueue(inlet);
    while (queue.Count > 0) {
      BlockPos pos = queue.Dequeue();
      foreach (BlockFacing face in BlockFacing.ALLFACES) {
        BlockPos next = pos.AddCopy(face);
        if (
          set.Contains(next)
          && !upstream.ContainsKey(next)
          && jointAt(pos, face)
        ) {
          upstream[next] = face.Opposite;
          queue.Enqueue(next);
        }
      }
    }
    var onPath = new HashSet<BlockPos>();
    var turns = new HashSet<BlockPos>();
    foreach (BlockPos tap in taps) {
      if (!upstream.ContainsKey(tap))
        continue;
      BlockPos pos = tap;
      BlockFacing? downstream = null;
      while (true) {
        BlockFacing? up = upstream[pos];
        if (up != null && downstream != null && up != downstream.Opposite)
          turns.Add(pos);
        if (!onPath.Add(pos) || up == null)
          break;
        downstream = up.Opposite;
        pos = pos.AddCopy(up);
      }
    }
    float headPaPerM3s2 =
      10f * BlastOperatingPoint.FrictionPaPerM3s2(BlockPipe.RivetedTier);
    float paPerM3s2 = 0f;
    foreach (BlockPos pos in onPath)
      paPerM3s2 +=
        BlastOperatingPoint.FrictionPaPerM3s2(tierAt(pos))
        + (turns.Contains(pos) ? headPaPerM3s2 : 0f);
    return paPerM3s2 / 1000f;
  }
}

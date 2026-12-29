using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.FastForwarding;
using ExpandedLib.Networks;
using Vintagestory.API.MathTools;
using IBlockAccessor = Vintagestory.API.Common.IBlockAccessor;

namespace ExpandedLib.Industry.Pipes;

/// <summary>The furnaces' side of <see cref="BlastMain"/>: a furnace reads the blowers' offer, registers its line
/// resistance, settles the main by pressure and takes its air.</summary>
internal static class BlastMainDraw {
  /// <summary>What a consumer's last read of a main accounted: the main's reach in litres and the world's elapsed
  /// milliseconds it was read at.</summary>
  public readonly record struct Accounted(double Litres, long AtMs);

  /// <summary>One read of a main by a consumer: the litres reached since its last read and the seconds between
  /// the two, with the accounting for the next read.</summary>
  public readonly record struct ReachRead(
    float Litres,
    float Seconds,
    Accounted Accounted
  );

  /// <summary>One furnace's part of a main's settle: its air in L/s and the gauge in kPa the whole main reads, loss
  /// included.</summary>
  public readonly record struct RunShare(float Lps, float GaugeKPa);

  /// <summary>Records the line resistance <paramref name="lineK"/> (kPa per (m3/s)^2) a furnace draws on
  /// <paramref name="net"/> with at <paramref name="atMs"/>. Replaces the furnace's earlier entry.</summary>
  /// <param name="taps">The nodes of <paramref name="net"/> the furnace draws at, where the air's path from the
  /// blowers ends (<see cref="MainResistance"/>); null keeps those of its earlier entry, none on a first.</param>
  public static void Register(
    PipeNetwork net,
    BlockPos furnace,
    float lineK,
    long atMs,
    IReadOnlyList<BlockPos>? taps = null
  ) {
    BlastMain.Ledger ledger = BlastMain.Ledgers.GetOrCreateValue(net);
    taps ??= ledger.Consumers.TryGetValue(
      furnace,
      out BlastMain.Consumer earlier
    )
      ? earlier.Taps
      : [];
    ledger.Consumers[furnace.Copy()] = new BlastMain.Consumer(
      lineK,
      atMs,
      taps
    );
  }

  /// <summary>Removes a furnace's entry on <paramref name="net"/>; it takes no share of the main's air.</summary>
  public static void Withdraw(PipeNetwork net, BlockPos furnace) {
    if (BlastMain.Ledgers.TryGetValue(net, out BlastMain.Ledger? ledger))
      ledger.Consumers.Remove(furnace);
  }

  /// <summary>Settles <paramref name="net"/> by pressure for the furnace at <paramref name="furnace"/>: registers its
  /// <paramref name="lineK"/>, drops every furnace not registered within <paramref name="maxAgeSeconds"/>, and
  /// takes the blowers' offer <paramref name="offeredLps"/> up to the main's capacity at <paramref name="ceilingKPa"/>.
  /// The furnaces drawing share one gauge, <c>(Q / sum K^(-1/2))^2</c> plus the main's loss, each taking
  /// <c>sqrt(p / K)</c> of the flow <c>Q</c>; the other furnaces' resistances are as they last registered them.</summary>
  /// <param name="net">The main the furnaces draw on.</param>
  /// <param name="furnace">The furnace's position, its key on the main.</param>
  /// <param name="lineK">The furnace's line resistance, kPa per (m3/s)^2; 0 or under takes nothing.</param>
  /// <param name="nowMs">The world's elapsed milliseconds.</param>
  /// <param name="maxAgeSeconds">Seconds a furnace's entry stays valid without being registered again.</param>
  /// <param name="offeredLps">The air the main's blowers offered, L/s; negative counts as 0.</param>
  /// <param name="ceilingKPa">The lowest gauge ceiling of the main's blowers, kPa over ambient.</param>
  /// <param name="mainK">The main's resistance, kPa per (m3/s)^2, from <see cref="MainResistance"/>.</param>
  /// <param name="taps">The nodes the furnace draws at, as <see cref="Register"/> takes them.</param>
  public static RunShare Settle(
    PipeNetwork net,
    BlockPos furnace,
    float lineK,
    long nowMs,
    float maxAgeSeconds,
    float offeredLps,
    float ceilingKPa,
    float mainK,
    IReadOnlyList<BlockPos>? taps = null
  ) {
    if (lineK <= 0f) {
      Withdraw(net, furnace);
      return default;
    }
    Register(net, furnace, lineK, nowMs, taps);
    BlastMain.Ledger ledger = BlastMain.Ledgers.GetOrCreateValue(net);
    DropStale(ledger, nowMs, maxAgeSeconds);
    float invSqrtSum = 0f;
    foreach (BlastMain.Consumer consumer in ledger.Consumers.Values)
      invSqrtSum += 1f / MathF.Sqrt(consumer.LineK);
    float runK = BlastOperatingPoint.SharedK(invSqrtSum) + mainK;
    float flow = Math.Min(
      Math.Max(0f, offeredLps) / 1000f,
      BlastOperatingPoint.CapacityM3s(runK, ceilingKPa)
    );
    return new RunShare(
      flow * 1000f / MathF.Sqrt(lineK) / invSqrtSum,
      BlastOperatingPoint.PressureKPa(runK, flow)
    );
  }

  private static void DropStale(
    BlastMain.Ledger ledger,
    long nowMs,
    float maxAgeSeconds
  ) {
    foreach (
      BlockPos stale in ledger
        .Consumers.Where(c => nowMs - c.Value.AtMs > maxAgeSeconds * 1000f)
        .Select(c => c.Key)
        .ToList()
    )
      ledger.Consumers.Remove(stale);
  }

  /// <summary>The litres of <paramref name="net"/>'s offer a consumer has not yet accounted at <paramref name="nowMs"/>:
  /// its offered total less what the blowers have yet to blow of their last strokes (<see cref="BlastMain.UnblownLitres"/>),
  /// past what earlier reads accounted, so a stroke is read over the span after it and none is read twice.</summary>
  /// <param name="net">The main the consumer draws on.</param>
  /// <param name="nowMs">The world's elapsed milliseconds.</param>
  /// <param name="last">What the consumer's last read accounted, or null for a main it has not read yet, which has
  /// offered nothing yet.</param>
  /// <returns>The litres reached and the seconds since the last read, which are the rate's span, and the accounting
  /// for the next read. A read before the last one reaches nothing and keeps its accounting; one at the same
  /// millisecond reaches what was offered since, over 0 seconds, as does every step of a replay.</returns>
  public static ReachRead Reach(PipeNetwork net, long nowMs, Accounted? last) {
    double reach = net.OfferedTotalLitres - BlastMain.UnblownLitres(net, nowMs);
    if (last is not { } before)
      return new ReachRead(0f, 0f, new Accounted(reach, nowMs));
    if (nowMs < before.AtMs)
      return new ReachRead(0f, 0f, before);
    return new ReachRead(
      (float)Math.Max(0.0, reach - before.Litres),
      FastForward.Replaying ? 0f : (nowMs - before.AtMs) / 1000f,
      new Accounted(Math.Max(before.Litres, reach), nowMs)
    );
  }

  /// <summary>Takes one consumer's air from <paramref name="net"/> for a tick: its share of the blowers' offer when every
  /// consumer on the run settles by pressure (<see cref="Settle"/>), written back to the run as its gauge, or, with
  /// nothing offered, what the main still holds over the atmosphere up to its capacity at that pressure. Records the
  /// gauge it leaves the main at.</summary>
  /// <param name="net">The main drawn on.</param>
  /// <param name="consumer">The consumer's position, its key on the main.</param>
  /// <param name="taps">The nodes of <paramref name="net"/> the consumer draws at.</param>
  /// <param name="lineK">The consumer's line resistance, kPa per (m3/s)^2; 0 or under takes nothing.</param>
  /// <param name="offeredLitres">The litres of the blowers' offer <see cref="Reach"/> accounted this tick.</param>
  /// <param name="offeredSeconds">The seconds those litres were reached over, from <see cref="Reach"/>; 0 reads them
  /// over <paramref name="dt"/>.</param>
  /// <param name="ceilingKPa">The lowest gauge ceiling of the main's blowers, kPa over ambient.</param>
  /// <param name="dt">The tick's span in seconds; a consumer's entry stays valid for the larger of twice this and 2 s.</param>
  /// <param name="nowMs">The world's elapsed milliseconds.</param>
  /// <param name="accessor">The world's block accessor, which reads the main's nodes and settles its pool.</param>
  /// <returns>Litres taken.</returns>
  public static float Draw(
    PipeNetwork net,
    BlockPos consumer,
    IReadOnlyList<BlockPos> taps,
    float lineK,
    float offeredLitres,
    float offeredSeconds,
    float ceilingKPa,
    float dt,
    long nowMs,
    IBlockAccessor accessor
  ) {
    float maxAgeSeconds = Math.Max(2f * dt, 2f);
    if (lineK > 0f) {
      Register(net, consumer, lineK, nowMs, taps);
      DropStale(BlastMain.Ledgers.GetOrCreateValue(net), nowMs, maxAgeSeconds);
    }
    RunShare share = Settle(
      net,
      consumer,
      lineK,
      nowMs,
      maxAgeSeconds,
      offeredSeconds > 0f ? offeredLitres / offeredSeconds
        : dt > 0f ? offeredLitres / dt
        : 0f,
      ceilingKPa,
      MainResistance(net, accessor, nowMs, maxAgeSeconds),
      taps
    );
    float lps = share.Lps;
    float taken;
    if (lps > 0f) {
      net.SettleThroughflow(
        lps * dt,
        1f + share.GaugeKPa / BlastOperatingPoint.AtmosphereKPa,
        accessor
      );
      taken = lps * dt;
    } else if (net.State is { } pool) {
      float held = Math.Max(0f, pool.Volume - pool.MaxVolume);
      float capacity =
        BlastOperatingPoint.CapacityM3s(
          lineK,
          BlastOperatingPoint.GaugeKPa(pool.Pressure)
        )
        * 1000f
        * dt;
      taken = net.TryConsumeGas(Math.Min(held, capacity), accessor);
    } else {
      return 0f;
    }
    BlastMain.RecordSettle(
      net,
      BlastOperatingPoint.GaugeKPa(net.State?.Pressure ?? 1f),
      nowMs
    );
    return taken;
  }

  /// <summary>The resistance in kPa per (m3/s)^2 of the main <paramref name="net"/> along the path its air takes
  /// (<see cref="BlastMain.Resistance"/>), read off its nodes in <paramref name="accessor"/>: from the inlet of each producer whose
  /// last offer blew air and ended within <paramref name="maxAgeSeconds"/> of <paramref name="nowMs"/>, to the taps of
  /// each furnace registered on it. 0 with no such producer or no furnace. Kept until the main's node count, its
  /// blowing inlets or its furnaces' taps change; not kept while a node's chunk is unloaded.</summary>
  /// <param name="net">The main.</param>
  /// <param name="accessor">The world's block accessor.</param>
  /// <param name="nowMs">The world's elapsed milliseconds.</param>
  /// <param name="maxAgeSeconds">Seconds after its last offer ends that a producer still blows.</param>
  public static float MainResistance(
    PipeNetwork net,
    IBlockAccessor accessor,
    long nowMs,
    float maxAgeSeconds = 2f
  ) {
    BlastMain.Ledger ledger = BlastMain.Ledgers.GetOrCreateValue(net);
    List<BlockPos> inlets = ledger
      .Inlets.Where(inlet =>
        ledger.Offers.TryGetValue(inlet.Key, out List<BlastMain.Offer>? chain)
        && chain.Count > 0
        && chain[^1].RateLps > 0f
        && BlastMain.EndMs(chain[^1]) >= nowMs - (long)(maxAgeSeconds * 1000f)
      )
      .Select(inlet => inlet.Value)
      .Distinct()
      .OrderBy(pos => (pos.X, pos.Y, pos.Z))
      .ToList();
    List<BlockPos> taps = ledger
      .Consumers.Values.SelectMany(consumer => consumer.Taps)
      .Distinct()
      .OrderBy(pos => (pos.X, pos.Y, pos.Z))
      .ToList();
    List<BlockPos> ends = [.. inlets, .. taps];
    if (
      ledger.ResistanceNodes != net.Nodes.Count
      || ledger.ResistanceInlets != inlets.Count
      || !ledger.ResistanceEnds.SequenceEqual(ends)
    ) {
      ledger.MainK = BlastMain.Resistance(
        net.Nodes,
        inlets,
        taps,
        pos => (accessor.GetBlock(pos) as BlockPipe)?.Tier,
        (pos, face) =>
          NetworkMembership.Resolve(accessor, pos, net.NetworkType) is { } node
          && node.HasConnectorAt(accessor, pos, face)
          && NetworkMembership.Resolve(
            accessor,
            pos.AddCopy(face),
            net.NetworkType
          )
            is { } far
          && far.HasConnectorAt(accessor, pos.AddCopy(face), face.Opposite)
      );
      bool loaded = net.Nodes.All(pos =>
        accessor.GetChunkAtBlockPos(pos) != null
      );
      ledger.ResistanceNodes = loaded ? net.Nodes.Count : -1;
      ledger.ResistanceEnds = ends;
      ledger.ResistanceInlets = inlets.Count;
    }
    return ledger.MainK;
  }
}

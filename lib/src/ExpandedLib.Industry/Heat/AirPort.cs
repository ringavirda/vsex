using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Industry.Heat;

/// <summary>The air one <see cref="AirPort.Draw"/> took.</summary>
/// <param name="Litres">Litres taken off every main together.</param>
/// <param name="CellsFed">Intake cells on the mains that gave any air.</param>
/// <param name="Temperature">The warmest of those mains' air in degrees Celsius; 0 with no cell fed.</param>
public readonly record struct AirTaken(
  float Litres,
  int CellsFed,
  float Temperature
);

/// <summary>A machine's draw on the air mains its intake cells stand on (<see cref="BlastMain"/>). Each main is
/// one resistance, shared by pressure with everything else drawing on it, and each blower stroke is read once. A
/// tick is <see cref="Read"/> then <see cref="Draw"/>, or <see cref="Take"/>. Server side. Nothing of it is saved: a
/// main not read before has offered nothing yet.</summary>
public sealed class AirPort {
  private readonly record struct Line(
    PipeNetwork Net,
    List<BlockPos> Taps,
    float OfferedLitres,
    float OfferedSeconds,
    float CeilingKPa,
    float Temperature,
    BlastMainDraw.Accounted Accounted
  );

  private readonly BlockEntity _host;
  private Dictionary<Guid, Line> _lines = [];
  private Dictionary<Guid, BlastMainDraw.Accounted> _accounted = [];

  /// <summary>A port of <paramref name="host"/>, whose position is its key on a main.</summary>
  /// <param name="host">The drawing block entity; it need not be initialized yet.</param>
  public AirPort(BlockEntity host) => _host = host;

  /// <summary>Reads each main under <paramref name="cells"/> once. Its offer is the litres its blowers have blown
  /// past what the last <see cref="Draw"/> accounted. A cell with no main, or a main not carrying air, is passed
  /// over.</summary>
  /// <param name="system">The world's network system; with null no main is found.</param>
  /// <param name="cells">World cells the machine takes air at.</param>
  /// <param name="k">The machine's resistance with every cell fed, kPa per (m3/s)^2; 0 or under reads nothing and
  /// withdraws the machine from the mains under <paramref name="cells"/>.</param>
  /// <param name="ambient">The air's temperature in degrees Celsius where neither the pipe at the cell nor the main
  /// states one.</param>
  public void Read(
    BlockNetworkModSystem? system,
    IReadOnlyCollection<BlockPos> cells,
    float k,
    float ambient
  ) {
    _lines = [];
    if (k <= 0f) {
      foreach (BlockPos pos in cells) {
        if (system?.GetNetworkAt(pos) is PipeNetwork net)
          BlastMainDraw.Withdraw(net, _host.Pos);
      }
      return;
    }
    long nowMs = _host.Api.World.ElapsedMilliseconds;
    foreach (BlockPos pos in cells) {
      if (system?.GetNetworkAt(pos) is not PipeNetwork net)
        continue;
      var pipe = _host.BlockEntityAt<BlockEntity>(pos) as BlockEntityPipe;
      string medium = pipe?.Medium ?? net.State?.MediumType ?? "";
      if (medium != "Air")
        continue;
      if (_lines.TryGetValue(net.Id, out Line seen)) {
        seen.Taps.Add(pos);
        continue;
      }
      BlastMainDraw.ReachRead reach = BlastMainDraw.Reach(
        net,
        nowMs,
        _accounted.TryGetValue(net.Id, out BlastMainDraw.Accounted last)
          ? last
          : null
      );
      _lines[net.Id] = new Line(
        net,
        [pos],
        reach.Litres,
        reach.Seconds,
        BlastOperatingPoint.GaugeKPa(net.OfferCeiling),
        pipe?.Temperature ?? net.State?.Temperature ?? ambient,
        reach.Accounted
      );
    }
  }

  /// <summary>Takes the tick's air from each main the last <see cref="Read"/> found: the machine's share of the
  /// blowers' offer by pressure, or with nothing offered what the main holds over the atmosphere. Call once after
  /// each <see cref="Read"/>.</summary>
  /// <param name="k">The resistance <see cref="Read"/> took.</param>
  /// <param name="cellCount">All the machine's intake cells, above 0, fed or not: a main under n of them is drawn
  /// on at <c>k (cellCount / n)^2</c>.</param>
  /// <param name="dt">The tick's span, seconds.</param>
  public AirTaken Draw(float k, int cellCount, float dt) {
    float litres = 0f;
    int fed = 0;
    float temperature = 0f;
    foreach (Line line in _lines.Values) {
      float arrived = BlastMainDraw.Draw(
        line.Net,
        _host.Pos,
        line.Taps,
        BlastOperatingPoint.LineK(k, line.Taps.Count, cellCount),
        line.OfferedLitres,
        line.OfferedSeconds,
        line.CeilingKPa,
        dt,
        _host.Api.World.ElapsedMilliseconds,
        _host.Api.World.BlockAccessor
      );
      litres += arrived;
      if (arrived > 0f) {
        temperature =
          fed > 0 ? Math.Max(temperature, line.Temperature) : line.Temperature;
        fed += line.Taps.Count;
      }
    }
    _accounted = _lines.ToDictionary(l => l.Key, l => l.Value.Accounted);
    return new AirTaken(litres, fed, temperature);
  }

  /// <summary><see cref="Read"/> then <see cref="Draw"/> for a machine that does nothing between them, on its
  /// host's network system. Where neither a pipe nor its main states a temperature, the air is at the configured
  /// <see cref="ExlibValues.AmbientTemperature"/>, not the climate at the host.</summary>
  /// <param name="cells">World cells the machine takes air at.</param>
  /// <param name="k">The machine's resistance with every cell fed, kPa per (m3/s)^2; 0 or under takes nothing and
  /// withdraws the machine.</param>
  /// <param name="dt">The tick's span, seconds.</param>
  public AirTaken Take(IReadOnlyCollection<BlockPos> cells, float k, float dt) {
    Read(_host.NetworkSystem(), cells, k, ExlibValues.AmbientTemperature);
    return Draw(k, cells.Count, dt);
  }

  /// <summary>Withdraws the machine from the mains of the last <see cref="Read"/> and forgets what it accounted of
  /// them.</summary>
  public void Close() {
    foreach (Line line in _lines.Values)
      BlastMainDraw.Withdraw(line.Net, _host.Pos);
    _lines = [];
    _accounted = [];
  }
}

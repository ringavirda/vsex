using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;

namespace ExpandedLib.Testing;

/// <summary>An air main a consumer draws on keeps the gauge the consumer settled it at while a blower blows into it,
/// whenever within the second the blower's tick falls; and every type of a judged blower's assembly that calls
/// <see cref="BlastMain.Blow"/> is judged.</summary>
public static class BlastGaugeLaw {
  internal const string Name = "blast gauge";

  // Where within the second the blower ticks, in ms. The consumer draws at 0, before a blower that ticks there too.
  private static readonly int[] Offsets = [0, 100, 300, 500, 700, 900];

  private const int FillSeconds = 5;
  private const int DrawnSeconds = 4;
  private const float ToleranceKPa = 0.01f;

  /// <summary>One blower and the main it blows into.</summary>
  /// <param name="Code">The blower's block code, the start of its findings.</param>
  /// <param name="Caller">The type whose code calls <see cref="BlastMain.Blow"/>.</param>
  /// <param name="Main">The main, with no opening on air and no consumer.</param>
  /// <param name="Blow">One tick of the blower at a speed that gives air, over the seconds given.</param>
  public sealed record Blower(
    string Code,
    Type Caller,
    PipeNetwork Main,
    Action<float> Blow
  );

  /// <summary>Judges each of <paramref name="blowers"/> as <see cref="BlastGaugeLaw"/> says: fills its main with no
  /// consumer, then has a stand-in consumer take the offered air once a second at a quarter of that gauge, and reads
  /// the main every 100 ms, once for each moment of the second the blower ticks at.</summary>
  /// <remarks>Fires the world's network listener every 200 ms and none of its other listeners, and advances its
  /// clock. A blower that gives the main no pressure or no air is a finding.</remarks>
  /// <param name="world">The world the mains are in, between two seconds of its time.</param>
  /// <param name="blowers">The blowers of one mod or more, each on its own main.</param>
  /// <returns>The blowers, moments judged and findings; <see cref="BlockLaws.Law.Unit"/> is <c>blowers</c>.</returns>
  public static BlockLaws.Law Run(TestWorld world, params Blower[] blowers) {
    var findings = new List<string>();
    foreach (Blower blower in blowers)
      foreach (int offset in Offsets)
        if (Judge(world, blower, offset) is { } finding)
          findings.Add(
            $"{blower.Code} ticking {offset} ms into the second: {finding}"
          );
    foreach (
      Assembly assembly in blowers.Select(b => b.Caller.Assembly).Distinct()
    )
      findings.AddRange(
        Callers(assembly)
          .Except(blowers.Select(b => b.Caller))
          .Select(type =>
            $"{type.FullName} calls BlastMain.Blow and is no blower of the law"
          )
      );
    return new BlockLaws.Law(
      Name,
      blowers.Length,
      blowers.Length * Offsets.Length,
      findings
    ) {
      Unit = "blowers",
    };
  }

  /// <summary>The types of <paramref name="assembly"/> with a method that calls <see cref="BlastMain.Blow"/>, each as
  /// its outermost type.</summary>
  public static IReadOnlyList<Type> Callers(Assembly assembly) =>
    [.. Types(assembly).Where(Blows).Select(Outermost).Distinct()];

  private static IEnumerable<Type> Types(Assembly assembly) {
    try {
      return assembly.GetTypes();
    } catch (ReflectionTypeLoadException e) {
      return e.Types.OfType<Type>();
    }
  }

  private static string? Judge(TestWorld world, Blower blower, int offset) {
    PipeNetwork main = blower.Main;
    for (int i = 0; i < FillSeconds; i++)
      Second(world, blower, offset, null, null);
    float full = Gauge(main);
    if (full <= 0f)
      return "the main holds no pressure";
    float settled = full / 4f;
    double offered = main.OfferedTotalLitres;
    double taken = offered;
    string? finding = null;
    for (int i = 0; i < DrawnSeconds; i++)
      Second(
        world,
        blower,
        offset,
        () => {
          main.SettleThroughflow(
            (float)(main.OfferedTotalLitres - taken),
            1f + settled / BlastOperatingPoint.AtmosphereKPa,
            world.Accessor
          );
          taken = main.OfferedTotalLitres;
          BlastMain.RecordSettle(
            main,
            settled,
            world.World.ElapsedMilliseconds
          );
        },
        ms => {
          if (Math.Abs(Gauge(main) - settled) > ToleranceKPa)
            finding ??=
              $"the gauge reads {Gauge(main):0.00} kPa at {ms} ms, settled at {settled:0.00}";
        }
      );
    return main.OfferedTotalLitres <= offered
      ? "the main is offered no air"
      : finding;
  }

  private static void Second(
    TestWorld world,
    Blower blower,
    int offset,
    Action? draw,
    Action<int>? read
  ) {
    HashSet<long> still = [.. world.TickCallbacks().Select(l => l.Id)];
    draw?.Invoke();
    for (int ms = 0; ms < 1000; ms += TestWorld.SliceMs) {
      if (ms == offset)
        blower.Blow(1f);
      read?.Invoke(ms);
      world.RunSlice(
        TestWorld.SliceMs,
        still,
        () =>
          world.Networks.ListenerTick(
            world.Accessor,
            BlockNetworkModSystem.ListenerIntervalMs / 1000f
          ),
        null
      );
      read?.Invoke(ms + TestWorld.SliceMs);
    }
  }

  private static float Gauge(PipeNetwork main) =>
    BlastOperatingPoint.GaugeKPa(main.State?.Pressure ?? 1f);

  private static bool Blows(Type type) =>
    type.GetMembers(
        BindingFlags.Public
          | BindingFlags.NonPublic
          | BindingFlags.Instance
          | BindingFlags.Static
          | BindingFlags.DeclaredOnly
      )
      .OfType<MethodBase>()
      .Any(Blows);

  private static bool Blows(MethodBase method) {
    byte[] il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
    for (int i = 0; i + 4 < il.Length; i++) {
      if (il[i] != Call)
        continue;
      try {
        if (
          method.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1))
            is { Name: nameof(BlastMain.Blow) } called
          && called.DeclaringType == typeof(BlastMain)
        )
          return true;
      } catch (Exception e)
          when (e is ArgumentException or BadImageFormatException) { }
    }
    return false;
  }

  // The IL opcode `call`, followed by a four-byte method token.
  private const byte Call = 0x28;

  private static Type Outermost(Type type) =>
    type.DeclaringType is { } outer ? Outermost(outer) : type;
}

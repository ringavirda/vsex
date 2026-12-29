using ExpandedLib.Industry.Pipes;
using ExpandedLib.Networks;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Tests;

/// <summary>Builders shared by the pipe suite: real <see cref="BlockPipe"/> instances (the burst
/// path requires the exact type), pipe runs registered with the graph, and loose
/// <see cref="PipeNetwork"/> instances for pool and merge math.</summary>
public static class PipeTestWorld {
  /// <summary>Litres a single pipe holds at 1 atm, matching the value production reads from config.</summary>
  public const float LitresPerPipe = 30f;

  /// <summary>Cast (iiex) tier burst pressure (absolute atm); must equal <c>1 + IiexValues.CastPipeBurstPressure</c>.</summary>
  public const float CastTierBurst = 5.5f;

  /// <summary>Riveted (iiex) tier burst pressure (absolute atm), the config's gauge figure plus ambient.</summary>
  public static float RivetedTierBurst =>
    1f + IiexValues.RivetedPipeBurstPressure;

  /// <summary>Rolled (hpex) tier burst pressure (atm).</summary>
  public const float RolledTierBurst = 12f;

  /// <summary>Cast (iiex) tier throughput (L/s); must equal <c>IiexValues.CastPipeThroughput</c>.</summary>
  public const float CastTierThroughput = 120f;

  /// <summary>Riveted and cast tier throughput (L/s) of air; must equal <c>IiexValues.RivetedPipeAirThroughput</c>.</summary>
  public const float AirTierThroughput = 944f;

  /// <summary>Rolled (hpex) tier throughput (L/s); must equal <c>HpexValues.RolledPipeThroughput</c>.</summary>
  public const float RolledTierThroughput = 250f;

  /// <summary>Registers every tier's burst pressure, throughput and joint family in
  /// <see cref="BlockPipe"/>. Riveted and cast come from iiex's own registration; rolled is registered
  /// here. Call again after any harness load, which empties those registries.</summary>
  public static void SeedTiers() {
    IronIndustryExpandedModSystem.RegisterPipeTiers();

    // Throughput (L/s) is independent of burst pressure and LitresPerPipe; unregistered, every
    // tier falls back to one default.
    BlockPipe.RegisterBurst(BlockPipe.RolledTier, () => RolledTierBurst);
    BlockPipe.RegisterThroughput(
      BlockPipe.RolledTier,
      () => RolledTierThroughput
    );

    // Rolled is welded and mates only with itself. Unregistered, every tier falls back to flanged.
    BlockPipe.RegisterJoint(BlockPipe.RolledTier, BlockPipe.WeldedJoint);
  }

  /// <summary>Fills <paramref name="net"/> with gas until it stops accepting, as blowers do over a
  /// few seconds in game; a single <c>TryProduceGas</c> call stops at the throughput limit.</summary>
  public static void Saturate(
    PipeNetwork net,
    float temperature,
    string gasType,
    IBlockAccessor accessor,
    float maxOutputPressure = 1f,
    bool bypassLeakCap = false
  ) {
    // Bounded: 512 passes is more than any shipped run needs to reach its ceiling.
    for (int i = 0; i < 512; i++) {
      float before = net.State?.Volume ?? 0f;
      net.TryProduceGas(
        float.MaxValue,
        temperature,
        gasType,
        accessor,
        maxOutputPressure,
        bypassLeakCap
      );
      if ((net.State?.Volume ?? 0f) - before <= 0.0001f)
        return;
    }
  }

  /// <summary>The pipe tier a material name selects: <c>"iron"</c> riveted, <c>"steel"</c> cast,
  /// <c>"hadfield"</c> rolled; keys the three registries above.</summary>
  public static string TierOf(string material) =>
    material switch {
      "steel" => BlockPipe.CastTier,
      "hadfield" or "rolled" => BlockPipe.RolledTier,
      _ => BlockPipe.RivetedTier,
    };

  /// <summary>The mod domain that ships a tier, distinct from the behavioural tier in
  /// <see cref="TierOf"/>.</summary>
  public static string DomainOf(string material) =>
    material switch {
      "steel" => "iiex",
      "hadfield" or "rolled" => "hpex",
      _ => "iiex",
    };

  /// <summary>A real <see cref="BlockPipe"/> primed with tier and orientation by reflection
  /// (<c>OnLoaded</c> is skipped); <paramref name="material"/> names a tier (see <see cref="TierOf"/>).</summary>
  public static BlockPipe MakePipe(
    string material = "iron",
    int id = 1,
    string orientation = "ns"
  ) {
    string tier = TierOf(material);
    var pipe = TestBlocks.Configure(
      new BlockPipe(),
      $"{DomainOf(material)}:pipe-{tier}-straight-{orientation}",
      id,
      ("tier", tier),
      ("type", "straight"),
      ("orientation", orientation)
    );
    pipe.SetNetworkTypeForTest("straight");
    pipe.ApplyOrientationForTest(orientation);
    return pipe;
  }

  /// <summary>Builds a straight pipe run of <paramref name="length"/> cells along +Z, each cell
  /// carrying a real <see cref="BlockEntityPipe"/>, and registers it as one network. With
  /// <paramref name="capEnds"/> the two open ends are butted against a solid (non-air) block,
  /// sealing the run.</summary>
  public static (TestWorld world, PipeNetwork net) LiveRun(
    int length,
    string material = "iron",
    bool capEnds = false
  ) {
    var world = new TestWorld();
    world.RegisterNetwork("pipe", sys => new PipeNetwork(sys));

    var pipe = MakePipe(material);
    for (int z = 0; z < length; z++) {
      var pos = new BlockPos(0, 0, z);
      var be = new BlockEntityPipe { Pos = pos.Copy(), Block = pipe };
      world.Place(pos, pipe, be);
      world.Attach(be);
    }

    if (capEnds) {
      var rock = TestBlocks.Configure(new Block(), "game:rock", 99);
      world.Place(new BlockPos(0, 0, -1), rock);
      world.Place(new BlockPos(0, 0, length), rock);
    }

    for (int z = 0; z < length; z++)
      world.AddNode(new BlockPos(0, 0, z), "pipe");

    var net = (PipeNetwork)world.NetworkAt(new BlockPos(0, 0, 0))!;
    return (world, net);
  }

  /// <summary>A bare <see cref="PipeNetwork"/> with <paramref name="nodeCount"/> phantom nodes (no
  /// blocks); <c>MaxVolume = nodeCount * LitresPerPipe</c> with no burst ceiling.</summary>
  public static PipeNetwork LooseNet(
    BlockNetworkModSystem system,
    int nodeCount,
    int baseZ = 0
  ) {
    var net = new PipeNetwork(system);
    for (int i = 0; i < nodeCount; i++)
      net.Nodes.Add(new BlockPos(0, 0, baseZ + i));
    return net;
  }
}

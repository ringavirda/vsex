using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What every shipped block that holds liquid metal must show: its metal drawn by heat, a light, a stream
/// where it pours from a lip, and a canal that feeds it drawn joined to it. The blocks are read from the world as the
/// alpha ships it.</summary>
[Collection(ItemViewsCollection.Name)]
public class MoltenBlockGuards {
  private static readonly Assembly Mod = typeof(IiexConfig).Assembly;

  private const BindingFlags All =
    BindingFlags.Instance
    | BindingFlags.Static
    | BindingFlags.Public
    | BindingFlags.NonPublic
    | BindingFlags.DeclaredOnly;

  private sealed record Shipping(Block Block, Type Type);

  /// <summary>The shipped alpha's blocks that carry a block entity, by code.</summary>
  private static readonly Lazy<Dictionary<string, Shipping>> Shipped = new(
    Load
  );

  private static Dictionary<string, Shipping> Load() {
    using var world = new TestWorld();
    try {
      world.LoadAsShipped([RepoPaths.Mod("iiex")]);
      Dictionary<string, Type> byKey = ReflectionScan
        .GetCandidateTypes(Mod)
        .Where(t => typeof(BlockEntity).IsAssignableFrom(t) && !t.IsAbstract)
        .ToDictionary(t => EntityRegistry.KeyFor("iiex", t));
      var shipped = new Dictionary<string, Shipping>();
      foreach (Block block in world.World.Blocks)
        if (
          block is { Id: not 0, EntityClass: { } key }
          && byKey.TryGetValue(key, out Type? type)
        )
          shipped.TryAdd(block.Code.ToString(), new Shipping(block, type));
      return shipped;
    } finally {
      ItemViewsCollection.Reseed();
    }
  }

  private static IEnumerable<Type> Chain(Type type) {
    for (Type? t = type; t != null && t != typeof(object); t = t.BaseType)
      yield return t;
  }

  private static IEnumerable<Type> Flatten(Type type, int depth = 2) {
    yield return type;
    if (type.HasElementType)
      foreach (Type inner in Flatten(type.GetElementType()!, depth))
        yield return inner;
    foreach (Type arg in type.IsGenericType ? type.GetGenericArguments() : [])
      foreach (Type inner in Flatten(arg, depth))
        yield return inner;
    // A field typed as a block entity points at another block, which is judged by its own type.
    if (
      depth > 0
      && type.Namespace?.StartsWith("IronIndustryExpanded") == true
      && !typeof(BlockEntity).IsAssignableFrom(type)
    )
      foreach (FieldInfo f in type.GetFields(All))
        foreach (Type inner in Flatten(f.FieldType, depth - 1))
          yield return inner;
  }

  private static IEnumerable<Type> FieldTypes(Type type) =>
    Chain(type)
      .SelectMany(t => t.GetFields(All).Select(f => f.FieldType))
      .SelectMany(f => Flatten(f));

  private static IEnumerable<Type> MemberTypes(Type type) =>
    FieldTypes(type)
      .Concat(
        Chain(type)
          .SelectMany(t => t.GetProperties(All).Select(p => p.PropertyType))
      );

  private static bool Holds(Type type) =>
    typeof(IMoltenCell).IsAssignableFrom(type)
    || typeof(ILiquidMetalSink).IsAssignableFrom(type)
    || MemberTypes(type)
      .Any(m =>
        m == typeof(MoltenCharge)
        || m == typeof(BEBehaviorMoltenCell)
        || m == typeof(MoltenHold)
        || m == typeof(MoltenStream)
        || m == typeof(FurnaceTapHole)
        || typeof(IMoltenCell).IsAssignableFrom(m)
      );

  private sealed class OnlyAHold {
    public readonly MoltenHold Kept = new(ArrivalHeat.Mean, static () => { });
  }

  // Fails when Holds passes over a type that keeps its metal in a MoltenHold alone.
  [Fact]
  public void A_type_with_only_a_hold_is_a_holder() {
    Assert.True(Holds(typeof(OnlyAHold)));
    Assert.False(Holds(typeof(object)));
  }

  // A stream's own renderers draw the pour, not the metal the block holds.
  private static bool DrawsByHeat(Type type) =>
    typeof(IMoltenSurface).IsAssignableFrom(type)
    || Chain(type)
      .SelectMany(t => t.GetFields(All).Select(f => f.FieldType))
      .Where(f =>
        f != typeof(MoltenStream)
        && f != typeof(FurnaceTapHole)
        && !f.GetGenericArguments().Contains(typeof(FurnaceTapHole))
      )
      .SelectMany(f => Flatten(f))
      .Any(m => typeof(IRenderer).IsAssignableFrom(m));

  private static bool GivesLight(Type type) =>
    Chain(type).Any(t => t.GetProperty("LitGlow", All) != null);

  private static bool HasStream(Type type) =>
    FieldTypes(type)
      .Any(m => m == typeof(MoltenStream) || m == typeof(FurnaceTapHole));

  private static bool PoursFromLip(Shipping s) =>
    MoltenSpout.Of(s.Block) != null
    || FieldTypes(s.Type).Any(m => m == typeof(FurnaceTapHole))
    || s.Type == typeof(BlockEntityLadle)
    || s.Type == typeof(BlockEntityLadleSupport);

  private static IEnumerable<IGrouping<Type, Shipping>> Holders() =>
    Shipped.Value.Values.Where(s => Holds(s.Type)).GroupBy(s => s.Type);

  // Exempt holders by entity type, each with the reason its rule does not apply.
  private static readonly Dictionary<string, string> NoHeat = new() {
    [nameof(BlockEntityBlastFurnaceCold)] =
      "the pool is drawn by the hearth-metal blocks it sets, in their heat skin",
    [nameof(BlockEntityCupolaFurnace)] =
      "the pool is drawn by the hearth-metal blocks it sets, in their heat skin",
    [nameof(BlockEntityPuddlingFurnace)] =
      "the bath is drawn into the hearth's chunk mesh in its heat skin",
  };

  private static readonly Dictionary<string, string> NoLight = new();

  private static readonly Dictionary<string, string> NoStream = new() {
    [nameof(BlockEntityShankLadle)] =
      "poured by the player's hand, not from a lip",
  };

  private static void Demand(
    string rule,
    System.Func<Type, bool> has,
    Dictionary<string, string> exempt,
    System.Func<Shipping, bool>? applies = null
  ) {
    var failing = new List<string>();
    var stale = new List<string>();
    foreach (IGrouping<Type, Shipping> holder in Holders()) {
      bool needs = applies == null || holder.Any(applies);
      bool ok = has(holder.Key);
      if (needs && !ok && !exempt.ContainsKey(holder.Key.Name))
        failing.Add(holder.Key.Name);
      if (exempt.ContainsKey(holder.Key.Name) && (!needs || ok))
        stale.Add(holder.Key.Name);
    }
    stale.AddRange(exempt.Keys.Where(k => Holders().All(h => h.Key.Name != k)));
    Assert.True(
      failing.Count == 0,
      $"holders of liquid metal with no {rule}: {string.Join(", ", failing)}"
    );
    Assert.True(
      stale.Count == 0,
      $"exemptions from {rule} that no longer apply: {string.Join(", ", stale)}"
    );
  }

  // Fails when a block that holds liquid metal stops drawing it by heat (mutant: BlockEntityLadleSupport's _renderer
  // field held as an object behind a property).
  [Fact]
  public void Every_holder_of_liquid_metal_draws_it_by_heat() =>
    Demand("heat drawing", DrawsByHeat, NoHeat);

  // Fails when a block that holds liquid metal gives no light (mutants: LitGlow of BlockEntityLadleSupport,
  // BlockEntityShaftFurnace or BlockEntityMoltenPuddle a field).
  [Fact]
  public void Every_holder_of_liquid_metal_gives_light() =>
    Demand("light", GivesLight, NoLight);

  // Fails when a block that pours from a lip has no stream (mutant: BlockEntityMoltenCanalSlopeRunner's _stream field
  // typed dynamic).
  [Fact]
  public void Every_block_that_pours_from_a_lip_has_a_stream() {
    var failing = new List<string>();
    foreach (IGrouping<Type, Shipping> holder in Holders())
      if (
        holder.Any(PoursFromLip)
        && !HasStream(holder.Key)
        && !NoStream.ContainsKey(holder.Key.Name)
      )
        failing.Add(holder.Key.Name);
    Assert.True(
      failing.Count == 0,
      $"blocks that pour from a lip with no stream: {string.Join(", ", failing)}"
    );
    Assert.All(
      NoStream.Keys,
      k => Assert.Contains(Holders(), h => h.Key.Name == k)
    );
  }

  // Holders no canal feeds, by entity type.
  private static readonly Dictionary<string, string> NotCanalFed = new() {
    [nameof(BlockEntityLadle)] = "fed by its support's lip",
    [nameof(BlockEntityShankLadle)] = "poured into by hand",
    [nameof(BlockEntityMoltenPuddle)] = "a spill, fed by nothing",
    [nameof(BlockEntityBlastFurnaceCold)] =
      "a furnace; metal leaves it by its taps",
    [nameof(BlockEntityCupolaFurnace)] =
      "a furnace; metal leaves it by its taps",
    [nameof(BlockEntityPuddlingFurnace)] =
      "a furnace; metal leaves it by its tap",
    [nameof(BlockEntityMoltenCanal)] = "a canal",
    [nameof(BlockEntityMoltenCanalStart)] = "a canal",
    [nameof(BlockEntityMoltenCanalSlopeRunner)] = "a canal",
    [nameof(BlockEntityMoltenCanalTap)] = "a canal",
  };

  // Fails when a block a canal can feed is capped where the canal meets it (mutant: the BlockLadleSupport line of
  // BlockMoltenCanal.IsValidNonNetworkConnection removed).
  [Fact]
  public void Every_block_a_canal_can_feed_is_joined_in_the_canals_drawing() {
    var canal = (BlockMoltenCanal)
      Shipped.Value.Values.First(s => s.Block is BlockMoltenCanal).Block;
    var failing = new List<string>();
    foreach (IGrouping<Type, Shipping> holder in Holders())
      if (!NotCanalFed.ContainsKey(holder.Key.Name))
        foreach (Shipping s in holder)
          if (!Joins(canal, s.Block))
            failing.Add(s.Block.Code.ToString());
    Assert.True(
      failing.Count == 0,
      $"blocks a canal feeds that it caps: {string.Join(", ", failing)}"
    );
    Assert.All(
      NotCanalFed.Keys,
      k => Assert.Contains(Holders(), h => h.Key.Name == k)
    );
  }

  private static bool Joins(BlockMoltenCanal canal, Block fed) {
    var accessor = Substitute.For<IBlockAccessor>();
    var principal = new BlockPos(8, 8, 8);
    accessor.GetBlock(Arg.Any<BlockPos>()).Returns(fed);
    if (fed is BlockSandCastingBed or BlockLadleSupport)
      return BlockFacing.HORIZONTALS.Any(face =>
        canal.IsValidNonNetworkConnection(accessor, principal, fed, face)
      );

    IReadOnlyList<LaunderFace> faces = BlockEntitySandStation.LaunderFacesOf(
      fed
    );
    var filler = new BlockStructureFiller();
    accessor
      .GetBlockEntity(Arg.Any<BlockPos>())
      .Returns(new BlockEntityStructureFiller { Principal = principal });
    return faces.Count > 0
      && faces.All(f => {
        var cell = new BlockPos(
          principal.X + f.Offset.X,
          principal.Y + f.Offset.Y,
          principal.Z + f.Offset.Z
        );
        accessor.GetBlock(cell).Returns(f.Offset == default ? fed : filler);
        accessor.GetBlock(principal).Returns(fed);
        return canal.IsValidNonNetworkConnection(
          accessor,
          cell.AddCopy(f.Facing),
          f.Offset == default ? fed : filler,
          f.Facing.Opposite
        );
      });
  }

  // The width, in voxels, a source's surface must have across the flow: the stream's own.
  private static List<string> SurfaceFaults(
    string source,
    Cuboidf surface,
    MoltenSpout spout,
    bool flowAlongZ
  ) {
    Cuboidf stream = StreamRenderer.StreamBox(
      spout.Lip,
      spout.Lip.Y - 1f,
      spout.Width,
      spout.Depth,
      0f
    );
    var faults = new List<string>();
    (float s1, float s2, float t1, float t2) along = flowAlongZ
      ? (surface.Z1, surface.Z2, stream.Z1, stream.Z2)
      : (surface.X1, surface.X2, stream.X1, stream.X2);
    (float s1, float s2, float t1, float t2) across = flowAlongZ
      ? (surface.X1, surface.X2, stream.X1, stream.X2)
      : (surface.Z1, surface.Z2, stream.Z1, stream.Z2);
    if (along.s1 > along.t1 || along.s2 < along.t2)
      faults.Add($"{source}: surface does not reach the stream's far face");
    if (Math.Abs(across.s2 - across.s1 - (across.t2 - across.t1)) > 0.001f)
      faults.Add($"{source}: surface is not as wide as the stream");
    float lift = surface.Y2 - spout.Lip.Y;
    if (lift < 0.02f || lift > 0.04f)
      faults.Add($"{source}: surface stands {lift} over the stream's top");
    return faults;
  }

  // Fails when a source's drawn surface stops short of its stream's far face, is narrower than the stream or lies in
  // its top's plane (mutant: MoltenSpout.SurfaceBox ends at the lip's z; SurfaceLift 0).
  [Fact]
  public void Every_stream_source_draws_its_surface_over_the_top_of_its_stream() {
    var faults = new List<string>();
    foreach (
      (string name, MoltenSpout spout) in new (string, MoltenSpout)[]
      {
        ("blast furnace iron tap", BlockEntityBlastFurnaceCold.IronSpout),
        ("blast furnace slag tap", BlockEntityBlastFurnaceCold.SlagSpout),
        ("cupola iron tap", BlockEntityCupolaFurnace.IronSpout),
      }
    )
      faults.AddRange(Check(name, spout));

    var declared = Shipped
      .Value.Values.Select(s => (s.Block, Spout: MoltenSpout.Of(s.Block)))
      .Where(x => x.Spout != null)
      .ToList();
    Assert.Contains(declared, x => x.Block is BlockMoltenCanalTap);
    foreach ((Block block, MoltenSpout? spout) in declared)
      if (block.Code.Path.StartsWith("casting-smallflask"))
        continue;
      else
        faults.AddRange(Check(block.Code.ToString(), spout!));

    var support = new BlockEntityLadleSupport();
    foreach (float fill in new[] { 0f, 0.5f, 1f }) {
      MoltenSpout lip = support.LipSpoutAt(fill);
      float surfaceY = BlockEntityLadleSupport.SurfaceY(fill);
      var groove = BlockEntityLadleSupport.Groove;
      faults.AddRange(
        SurfaceFaults(
          $"ladle launder at {fill}",
          new Cuboidf(
            groove.X1,
            groove.Y1,
            groove.Z1,
            groove.X2,
            surfaceY,
            groove.Z2
          ),
          lip,
          flowAlongZ: false
        )
      );
    }

    Assert.True(faults.Count == 0, string.Join("\n", faults));

    List<string> Check(string name, MoltenSpout spout) =>
      spout.SurfaceBox is { } box
        ? SurfaceFaults(name, box, spout, flowAlongZ: true)
        : [$"{name}: names no surface"];
  }

  // Fails when a furnace tap's metal starts on its trough past the mouth of the tap-hole (mutant: the cupola's hole at
  // z 16).
  [Theory]
  [InlineData("coldblasthearth", "IronTapCanal", 32f)]
  [InlineData("coldblasthearth", "SlagTapCanal", -32f)]
  [InlineData("cupolahearth", "IronTapCanal", -16f)]
  [InlineData("puddlinghearth", "TapCanal", 0f)]
  public void A_furnace_taps_metal_starts_inside_its_tap_hole(
    string part,
    string canal,
    float toCell
  ) {
    MoltenSpout spout = (part, canal) switch {
      ("coldblasthearth", "IronTapCanal") =>
        BlockEntityBlastFurnaceCold.IronSpout,
      ("coldblasthearth", _) => BlockEntityBlastFurnaceCold.SlagSpout,
      ("cupolahearth", _) => BlockEntityCupolaFurnace.IronSpout,
      _ => MoltenSpout.Of(
        Shipped.Value.Values.First(s => s.Block is BlockPuddlingHearth).Block
      )!,
    };
    JObject shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "shapes/furnace", part + ".json")
      )
    );
    JToken tap = shape
      .SelectTokens("$..elements[*]")
      .Concat(shape.SelectTokens("$..children[*]"))
      .First(e => (string?)e["name"] == canal);
    float origin = (float)tap["from"]![2]! + toCell;
    var ends = tap["children"]!
      .SelectMany(c =>
        new[] { origin + (float)c["from"]![2]!, origin + (float)c["to"]![2]! }
      )
      .ToList();

    Assert.InRange(spout.Hole!.Z, ends.Min(), ends.Max());
  }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;

namespace ExpandedLib.Testing;

/// <summary>A structure copied by WorldEdit saves what the original saves, nothing it saves depends on
/// where it stands, and the copy runs the production ticks and stands in the networks the original
/// does.</summary>
public static class WorldEditLaw {
  internal const string Name = "worldedit";

  private const int Reach = 32;

  private const int CallsKept = 1_000;

  private static readonly string[] OwnCell = ["posx", "posy", "posz"];

  private static readonly string[] Placed = ["at", "from", "to"];

  // Each axis differs between the three places, so a saved coordinate differs whichever axis it is.
  private static readonly Vec3i ToTwin = new(32, 32, 64);
  private static readonly Vec3i ToCopy = new(64, 64, 128);

  /// <summary>One state judged.</summary>
  /// <param name="Name">What a finding calls it.</param>
  /// <param name="Steps">Builds it at the given origin, within 32 blocks to either side along X and Z;
  /// one second of world time passes after each step.</param>
  public sealed record Case(
    string Name,
    params Action<TestWorld, BlockPos>[] Steps
  ) {
    // Filled by a step that could not build its structure.
    internal List<string> Unbuilt { get; init; } = [];
  }

  /// <summary>One case for each blocktype of <paramref name="domain"/> that has a block entity: its first
  /// such variant alone on solid ground, its fillers with it, every construction stage built.</summary>
  [CheckHelper("the cases Run judges, one a blocktype")]
  public static IEnumerable<Case> Alone(TestWorld world, string domain) {
    Block solid = BlockLaws.Solid(world);
    return BlockLaws
      .Blocktypes(world, domain)
      .Select(type =>
        type.FirstOrDefault(b =>
          b.EntityClass != null
          && b is not BlockStructureFiller
          && !InteractionLaw.Unplaceable(b)
        )
      )
      .OfType<Block>()
      .Select(block => {
        var unbuilt = new List<string>();
        return new Case(
          block.Code.ToString(),
          (w, at) => {
            if (BuiltStructure.Stand(w, block, at, solid) == null)
              unbuilt.Add("its placement or reload threw or logged");
          }
        ) {
          Unbuilt = unbuilt,
        };
      });
  }

  /// <summary>A case built by the steps of a setup file, each a step object as JSON. Every cell a step names
  /// under <c>at</c>, <c>from</c> or <c>to</c> is an offset from the case's origin.</summary>
  /// <param name="name">What a finding calls it, lower case words joined by a hyphen.</param>
  /// <param name="steps">The step objects, as a setup file's <c>steps</c> holds them.</param>
  /// <remarks>Starts the belt paths in the world when it holds none. The case
  /// keeps what it placed, so it is run in one world only.</remarks>
  /// <exception cref="InvalidOperationException">Thrown by the law's run: a step is malformed or fails, as
  /// <see cref="SetupScene.Build(SetupFile, IReadOnlyList{string})"/> throws it.</exception>
  [CheckHelper("one case Run judges, built by the steps of a setup")]
  public static Case Linked(string name, params string[] steps) {
    var scenes = new Dictionary<BlockPos, SetupScene>();
    return new Case(
      name,
      [
        .. Enumerable
          .Range(0, steps.Length)
          .Select(i =>
            (Action<TestWorld, BlockPos>)(
              (world, at) =>
              {
                if (!scenes.TryGetValue(at, out SetupScene? scene))
                  scenes[at.Copy()] = scene = SetupScene.Over(
                    world,
                    name,
                    steps.Select(s => Shifted(s, at))
                  );
                scene.RunStep(i);
              }
            )
          ),
      ]
    );
  }

  /// <summary>Builds each case twice, pastes a copy of the first as <c>BlockSchematic</c> places block
  /// entities, unturned, runs three seconds and compares what the entities save.</summary>
  /// <remarks>Starts vanilla's mechanical power in the world when it holds none. The original stays standing. <c>posx</c>, <c>posy</c> and <c>posz</c> are not compared, and -0
  /// equals 0. The cases
  /// share the world and stand 64 blocks apart along X from (64, 64, 64); it must hold nothing there. Every
  /// block outside the <c>game</c> domain runs its <c>OnLoaded</c> first, which
  /// <see cref="TestWorld.LoadAssets(string, string)"/> leaves out.</remarks>
  /// <returns>The law's cases and findings, one for each entity class, tree path and fault, and one for
  /// each case that stands no block entity or, of <see cref="Alone"/>'s, does not stand;
  /// <see cref="Key"/> keys it.</returns>
  public static BlockLaws.Law Run(TestWorld world, IEnumerable<Case> cases) {
    world.KeepCalls(CallsKept);
    if (world.Mods.GetModSystem<MechanicalPowerMod>() == null) {
      var power = new MechanicalPowerMod();
      world.Mods.Register(power);
      power.Start(world.Api);
    }
    foreach (Block block in world.World.Blocks.ToArray())
      if (block is { Id: not 0 } && block.Code.Domain != "game")
        StructureBreaks.Ready(world, block);
    (Case Case, BlockPos At)[] sites =
    [
      .. cases.Select((one, i) => (one, new BlockPos(64 + 64 * i, 64, 64, 0))),
    ];
    int rounds = sites.Select(s => s.Case.Steps.Length).DefaultIfEmpty().Max();
    for (int round = 0; round < rounds; round++) {
      foreach (var (one, at) in sites)
        if (round < one.Steps.Length) {
          one.Steps[round](world, at.Copy());
          one.Steps[round](world, Moved(at, ToTwin));
        }
      Second(world);
    }
    ILookup<int, BlockPos> cells = Cells(world)
      .Where(c => c.Z >= 64 - Reach && c.Z < 64 + Reach)
      .ToLookup(c => (c.X - 64 + Reach) / 64);
    for (int i = 0; i < sites.Length; i++)
      Paste(world, [.. cells[i]]);
    for (int i = 0; i < 3; i++)
      Second(world);

    var faults = new SortedDictionary<string, string>(StringComparer.Ordinal);
    int judged = 0;
    for (int i = 0; i < sites.Length; i++) {
      string name = sites[i].Case.Name;
      BlockPos[] entities =
      [
        .. cells[i].Where(c => world.GetBlockEntity(c) != null),
      ];
      judged += entities.Length;
      foreach (string fault in sites[i].Case.Unbuilt)
        faults.TryAdd($"{name} does not stand", fault);
      if (entities.Length == 0)
        faults.TryAdd($"{name} stands no block entity", "nothing is judged");
      foreach (BlockPos cell in entities) {
        BlockEntity original = world.GetBlockEntity(cell)!;
        string owner = original.Block?.EntityClass ?? original.GetType().Name;
        BlockPos copied = Moved(cell, ToCopy);
        if (Ticking(original) > Ticking(world.GetBlockEntity(copied)))
          faults.TryAdd($"{owner} production stopped in a copy", name);
        if (Joined(world, cell) > Joined(world, copied))
          faults.TryAdd($"{owner} network smaller in a copy", name);
        foreach (
          var (offset, fault) in new[]
          {
            (ToCopy, "changed in a copy"),
            (ToTwin, "depends on its place"),
          }
        )
          foreach (
            var (path, values) in Differences(
              Saved(original),
              Saved(world.GetBlockEntity(Moved(cell, offset)))
            )
          )
            faults.TryAdd($"{owner} {path} {fault}", $"{values} ({name})");
      }
    }
    return new BlockLaws.Law(
      Name,
      sites.Length,
      judged,
      [.. faults.Select(f => $"{f.Key}: {f.Value}")]
    ) {
      Unit = "structures",
    };
  }

  private static int Ticking(BlockEntity? entity) =>
    ProductionProcess.ProcessesOn(entity).Count(p => p.IsTicking);

  private static int Joined(TestWorld world, BlockPos cell) =>
    world
      .Mods.GetModSystem<BlockNetworkModSystem>()
      ?.GetNetworkAt(cell)
      ?.Nodes.Count
    ?? 0;

  /// <summary>The key of one finding: the entity class, the tree path and the fault.</summary>
  [CheckHelper("the key a guard lists a finding of Run by")]
  public static string Key(string finding) =>
    finding[..finding.IndexOf(": ", StringComparison.Ordinal)];

  private static void Second(TestWorld world) {
    world.AdvanceBlockEntityTime(1000);
    world.Tick(1);
  }

  // Every block before the first tree, as BlockSchematic.PlaceEntitiesAndBlockEntities finds them.
  private static void Paste(TestWorld world, BlockPos[] cells) {
    foreach (BlockPos cell in cells)
      foreach (
        int layer in new[] { BlockLayersAccess.Solid, BlockLayersAccess.Fluid }
      )
        if (world.GetBlock(cell, layer) is { Id: not 0 } block)
          world.Accessor.SetBlock(block.BlockId, Moved(cell, ToCopy), layer);
    foreach (BlockPos cell in cells) {
      if (world.GetBlockEntity(cell) is not { } original)
        continue;
      BlockPos at = Moved(cell, ToCopy);
      if (world.GetBlockEntity(at) is not { } copy)
        continue;
      var blocks = new Dictionary<int, AssetLocation>();
      var items = new Dictionary<int, AssetLocation>();
      original.OnStoreCollectibleMappings(blocks, items);
      var saved = new TreeAttribute();
      original.ToTreeAttributes(saved);
      TreeAttribute tree = TreeAttribute.CreateFromBytes(saved.ToBytes());
      tree.SetInt("posx", at.X);
      tree.SetInt("posy", at.InternalY);
      tree.SetInt("posz", at.Z);
      copy.FromTreeAttributes(tree, world.World);
      copy.OnLoadCollectibleMappings(world.World, blocks, items, 0, true);
      copy.OnPlacementBySchematic(
        (ICoreServerAPI)world.Api,
        world.Accessor,
        at,
        null,
        0,
        null,
        true
      );
    }
  }

  private static BlockPos[] Cells(TestWorld world) =>
    [
      .. world
        .SolidBlocks.Concat(world.FluidBlocks)
        .Where(kv => kv.Value.Id != 0)
        .Select(kv => kv.Key.Copy())
        .Distinct(),
    ];

  private static BlockPos Moved(BlockPos cell, Vec3i by) =>
    cell.AddCopy(by.X, by.Y, by.Z);

  private static TreeAttribute Saved(BlockEntity? entity) {
    var tree = new TreeAttribute();
    entity?.ToTreeAttributes(tree);
    foreach (string key in OwnCell)
      tree.RemoveAttribute(key);
    return tree;
  }

  private static IEnumerable<(string Path, string Values)> Differences(
    ITreeAttribute original,
    ITreeAttribute other,
    string prefix = ""
  ) {
    foreach (
      string key in original.Select(e => e.Key).Union(other.Select(e => e.Key))
    ) {
      IAttribute? a = original[key];
      IAttribute? b = other[key];
      if (a is ITreeAttribute from && b is ITreeAttribute to) {
        foreach (
          (string, string) inner in Differences(from, to, $"{prefix}{key}/")
        )
          yield return inner;
        continue;
      }
      if (
        a == null
        || b == null
        || !SameNumber(a, b) && !ExTree.SameValue(a, b)
      )
        yield return ($"{prefix}{key}", $"{Shown(a)} became {Shown(b)}");
    }
  }

  // The bytes of -0 and 0 differ.
  private static bool SameNumber(IAttribute a, IAttribute b) =>
    (a, b) switch {
      (FloatAttribute x, FloatAttribute y) => x.value == y.value,
      (DoubleAttribute x, DoubleAttribute y) => x.value == y.value,
      _ => false,
    };

  private static string Shown(IAttribute? value) {
    string text = value?.ToJsonToken() ?? "nothing";
    return text.Length > 60 ? text[..60] + ".." : text;
  }

  private static JObject Shifted(string step, BlockPos by) {
    JObject json = JObject.Parse(step);
    foreach (JProperty cell in json.Descendants().OfType<JProperty>().ToList())
      if (
        Placed.Contains(cell.Name)
        && cell.Value is JArray { Count: 3 } at
        && at.All(n => n.Type == JTokenType.Integer)
      )
        cell.Value = new JArray(
          (int)at[0] + by.X,
          (int)at[1] + by.Y,
          (int)at[2] + by.Z
        );
    return json;
  }
}

using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Machining;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Structures.Furnaces.Cupola;

/// <summary>
/// The cast iron parts a cupola melts again, with the metal units one of each holds. Pigs, bits, cuttings and other
/// loose scrap are not parts.
/// </summary>
/// <remarks>Covers every casting a pattern gives in cast or pig iron, what the vice and the machine tools make of one,
/// and the fitted all-cast pieces. Worked out from the loaded world at the first question after
/// <see cref="Attach"/>.</remarks>
internal static class CastIronParts {
  /// <summary>A casting a pattern gives: its code, units a piece and the molten item codes it is cast from.</summary>
  internal readonly record struct Casting(
    string Code,
    int Units,
    IReadOnlyList<string> Metals
  );

  /// <summary>One single-piece job: <paramref name="Lost"/> is the units its byproducts carry off.</summary>
  internal readonly record struct Step(string Input, string Output, int Lost);

  private const string VicePath = "iiex:workbench-vice";
  private const int BitUnits = 5;
  private const int CuttingsUnits = 25;

  // All cast, but put together at the grid rather than poured: their units are their materialUnits attribute.
  private static readonly string[] Fitted =
  [
    "iiex:castiron-column-round-base",
    "iiex:castiron-column-round-shaft",
    "iiex:castiron-column-round-head",
    "iiex:castiron-column-square-base",
    "iiex:castiron-column-square-shaft",
    "iiex:castiron-column-square-head",
    "iiex:castiron-beam-n",
    "iiex:castiron-bracket-n",
    "iiex:castiron-gratestairs-north",
    "iiex:castpulley-2",
  ];

  private static IWorldAccessor? _world;
  private static IReadOnlyDictionary<string, int>? _units;
  private static IReadOnlyDictionary<string, int>? _fixed;

  /// <summary>Takes the world the parts are worked out from, dropping what an earlier world gave.</summary>
  public static void Attach(ICoreAPI api) {
    _world = api.World;
    _units = null;
  }

  /// <summary>Stands <paramref name="units"/> in for what a world would give, for a world built by hand.</summary>
  internal static void Use(IReadOnlyDictionary<string, int> units) =>
    _fixed = units;

  /// <summary>Every part by item or block code, with its units; empty before a world is attached.</summary>
  public static IReadOnlyDictionary<string, int> All =>
    _fixed
    ?? (
      _units ??=
        _world == null ? new Dictionary<string, int>() : ReadFrom(_world)
    );

  /// <summary>The metal units one item of <paramref name="code"/> (<c>domain:path</c>) holds; 0 when it is no cast
  /// iron part, or <paramref name="code"/> is null or empty.</summary>
  public static int UnitsOf(string? code) =>
    string.IsNullOrEmpty(code) ? 0
    : All.TryGetValue(new AssetLocation(code).ToString(), out int units) ? units
    : 0;

  /// <summary>As <see cref="UnitsOf(string?)"/>, of the item in <paramref name="stack"/>; 0 for null.</summary>
  public static int UnitsOf(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code ? UnitsOf(code.ToString()) : 0;

  /// <summary>The parts of <paramref name="castings"/>, of <paramref name="fitted"/>, and of whatever
  /// <paramref name="steps"/> make from either, each at the lowest units any route leaves it.</summary>
  internal static Dictionary<string, int> Derive(
    IEnumerable<Casting> castings,
    IEnumerable<Step> steps,
    IEnumerable<(string Code, int Units)> fitted
  ) {
    var units = new Dictionary<string, int>();
    void Lower(string code, int worth) {
      if (worth > 0 && (!units.TryGetValue(code, out int held) || worth < held))
        units[code] = worth;
    }
    foreach (Casting casting in castings)
      if (
        casting.Metals.Any(m =>
          m is "iiex:ingot-castiron" or "iiex:ingot-pigiron"
        )
      )
        Lower(casting.Code, casting.Units);
    foreach ((string code, int worth) in fitted)
      Lower(code, worth);

    List<Step> all = [.. steps];
    bool changed = true;
    while (changed) {
      changed = false;
      foreach (Step step in all) {
        if (!units.TryGetValue(step.Input, out int input))
          continue;
        int before = units.GetValueOrDefault(step.Output, int.MaxValue);
        Lower(step.Output, input - step.Lost);
        changed |= units.GetValueOrDefault(step.Output, int.MaxValue) < before;
      }
    }
    return units;
  }

  /// <summary>The units <paramref name="count"/> of the byproduct <paramref name="code"/> carry off: metal bits and
  /// cuttings count, anything else none.</summary>
  internal static int LostTo(string code, int count) {
    string path = new AssetLocation(code).Path;
    return path.StartsWith("metalbit-", StringComparison.Ordinal)
        ? count * BitUnits
      : path.StartsWith("cuttings-", StringComparison.Ordinal)
        ? count * CuttingsUnits
      : 0;
  }

  // The jobs are JobRegistry.Shared's when `jobs` is null.
  internal static Dictionary<string, int> ReadFrom(
    IWorldAccessor world,
    JobRegistry? jobs = null
  ) {
    jobs ??= JobRegistry.Shared;
    var castings = new List<Casting>();
    var fitted = new List<(string, int)>();
    foreach (CollectibleObject item in world.Collectibles ?? []) {
      if (item?.Code == null)
        continue;
      if (Fitted.Contains(item.Code.ToString()))
        fitted.Add(
          (
            item.Code.ToString(),
            item.Attributes?["materialUnits"].AsInt(0) ?? 0
          )
        );
      foreach (MoldSpec spec in CastingWork.SpecsOf(item))
        castings.Add(
          new Casting(
            spec.Output.Code.ToString(),
            spec.UnitsPerPiece,
            [.. spec.Metals]
          )
        );
    }

    IEnumerable<Step> vice = jobs.JobsOf(VicePath)
      .Where(j =>
        j.Inputs is [{ Quantity: 1 }] && j.Outputs is [{ Quantity: 1 }]
      )
      .Select(j => new Step(
        new AssetLocation(j.Inputs[0].Code).ToString(),
        new AssetLocation(j.Outputs[0].Code).ToString(),
        j.Byproducts.Sum(b => LostTo(b.Code, b.Quantity))
      ));
    var machining = jobs.Schema(MachiningWork.SchemaId) as MachiningWork;
    IEnumerable<Step> tools = jobs
      .Machines.SelectMany(m => machining?.JobsOf(m.Key) ?? [])
      .Where(j => j.Count == 1)
      .Select(j => new Step(
        new AssetLocation(j.Input).ToString(),
        new AssetLocation(j.Output).ToString(),
        j.Byproducts.Sum(b => LostTo(b.Code, b.Count))
      ));
    return Derive(castings, vice.Concat(tools), fitted);
  }
}

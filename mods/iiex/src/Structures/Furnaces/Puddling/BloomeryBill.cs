using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Bills;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The wrought iron's part of an order: the iron a bill takes from Stores followed down to vanilla's
/// bloomery or, by choice, to the puddling furnace. The handbook's Bill does not carry it.</summary>
internal static class BloomeryBill {
  internal const string Bloom = "game:ironbloom";
  internal const string Ball = "iiex:" + WroughtBallItemDefinitions.Code;
  internal const string Fettle = "iiex:" + FettleItemDefinitions.Code;
  internal const string Charcoal = "game:charcoal";

  // BlockEntityBloomery.DoSmelt: units of metal in what one smelted ratio of ore makes.
  private const int BloomUnits = 100;

  /// <summary>An ore the bloomery takes.</summary>
  /// <param name="Code">The full code of the item.</param>
  /// <param name="PerBloom">Items to a bloom.</param>
  /// <param name="PerFuel">Items a piece of fuel fires.</param>
  private sealed record Ore(string Code, double PerBloom, double PerFuel);

  /// <summary>The bill with the group that makes its wrought iron. Iron with a chain of smithing recipes down
  /// to a bloom is summed in whole blooms, with ore enough for any of the ores and the charcoal it fires with;
  /// with the puddling furnace chosen it is summed in balls instead, and their pigs join the Stores. A ball the
  /// bill asks for itself is always puddled, its line moved from Stores to the group. The iron's own lines
  /// stay in Stores, and the ore, charcoal, fettle and fuel are not summed there.</summary>
  /// <param name="world">The world whose recipes and items are read.</param>
  /// <param name="bill">An expanded bill, its lines in department order.</param>
  /// <param name="choices">The choices the bill was expanded with.</param>
  /// <returns><paramref name="bill"/> itself when nothing in it is made so.</returns>
  internal static IReadOnlyList<BillLine> WithIron(
    IWorldAccessor world,
    IReadOnlyList<BillLine> bill,
    IReadOnlyList<BillChoice> choices
  ) {
    bool puddled = IsPuddled(choices);
    BillFor[] iron =
    [
      .. bill.Where(l =>
          l.Department == BillDepartment.Stores && l.Kind == BillLineKind.Store
        )
        .Select(l => new BillFor(
          l.Department,
          l.Kind,
          l.Code,
          Pieces(world, puddled, l.Code, l.Count, []) ?? 0
        ))
        .Where(l => l.Count > 0),
    ];
    BillLine[] drawn =
    [
      .. bill.Where(l =>
        l.Department == BillDepartment.Stores && l.Code == Ball
      ),
    ];
    List<BillLine> lines = [.. bill.Except(drawn)];
    if (!puddled)
      lines.AddRange(Smelt(world, iron));
    double balls = Math.Ceiling(
      drawn.Sum(l => l.Count) + (puddled ? iron.Sum(l => l.Count) : 0)
    );
    if (balls > 0)
      Puddle(
        lines,
        balls,
        [.. puddled ? iron : [], .. drawn.SelectMany(l => l.For ?? [])]
      );
    return lines.Count == bill.Count && balls == 0
      ? bill
      : [.. lines.OrderBy(l => l.Department)];
  }

  /// <summary>The furnaces the group's first line may be switched between.</summary>
  /// <param name="line">A line of a bill <see cref="WithIron"/> made.</param>
  /// <param name="choices">The choices the bill was expanded with.</param>
  /// <returns>The bloomery and the puddling furnace, one of them current; null for any other line and for
  /// balls the bill asks for with no iron of Stores to follow to them.</returns>
  internal static IReadOnlyList<BillOption>? Options(
    BillLine line,
    IReadOnlyList<BillChoice> choices
  ) {
    bool puddled = IsPuddled(choices);
    return
      line.Code == (puddled ? Ball : Bloom)
      && line.Department
        == (puddled ? BillDepartment.Puddling : BillDepartment.Bloomery)
      && (
        !puddled
        || line.For?.Any(f => f.Department == BillDepartment.Stores) == true
      )
      ?
      [
        new(
          Lang.Get(ExlibLang.BillDeptBloomery),
          !puddled,
          [new BillChoice(Bloom, "")]
        ),
        new(
          Lang.Get(ExlibLang.BillDeptPuddling),
          puddled,
          [new BillChoice(Bloom, Ball)]
        ),
      ]
      : null;
  }

  /// <summary>What the ore line's tooltip says of its ores: how many make a bloom and the units in each.</summary>
  /// <param name="line">A line of a bill.</param>
  /// <returns>The text; empty for any other line.</returns>
  internal static string OreHint(BillLine line) =>
    line is { Department: BillDepartment.Bloomery, Notes: [{ } note] }
      ? Lang.Get("iiex:ledger-anyore", note.Figures[2], note.Figures[3])
      : "";

  private static bool IsPuddled(IReadOnlyList<BillChoice> choices) =>
    choices.Any(c => c.Of == Bloom && c.Take == Ball);

  // The blooms, or the balls, that count of a code are smithed from by the recipes that take the fewest; null
  // when no chain of recipes ends at one.
  private static double? Pieces(
    IWorldAccessor world,
    bool puddled,
    string code,
    double count,
    HashSet<string> path
  ) {
    int each =
      puddled ? Shingling.BloomsIn(code) * Shingling.BallsPerPad
      : code == Bloom ? 1
      : 0;
    if (each > 0)
      return count * each;
    if (!path.Add(code))
      return null;
    double? fewest = Bill.Forgings(world, code)
      .Select(e =>
        e.Inputs.Where(i => i.Use == BillUse.Consumed).ToArray() is [var blank]
          ? Pieces(
            world,
            puddled,
            blank.Code,
            Math.Ceiling(count / e.Yield) * blank.Quantity,
            path
          )
          : null
      )
      .Min();
    path.Remove(code);
    return fewest;
  }

  private static IEnumerable<BillLine> Smelt(
    IWorldAccessor world,
    IReadOnlyList<BillFor> iron
  ) {
    double blooms = Math.Ceiling(iron.Sum(l => l.Count));
    Ore[] ores = [.. Ores(world)];
    if (blooms == 0 || ores.Length == 0)
      return [];
    string anyOre = "@(" + string.Join('|', ores.Select(o => o.Code)) + ")";
    BillSources.RegisterName(anyOre, "iiex:bill-anyironore");
    double perBloom = ores.Max(o => o.PerBloom);
    double units = blooms * BloomUnits;
    BillFor bloomLine = new(
      BillDepartment.Bloomery,
      BillLineKind.MadeBy,
      Bloom,
      blooms
    );
    return
    [
      new(
        BillDepartment.Bloomery,
        BillLineKind.MadeBy,
        Bloom,
        blooms,
        "",
        For: iron
      ),
      new(
        BillDepartment.Bloomery,
        BillLineKind.Work,
        anyOre,
        units,
        "",
        [
          new(
            "iiex:bill-ironore",
            [
              units,
              Math.Ceiling(blooms * perBloom),
              perBloom,
              BloomUnits / perBloom,
            ]
          ),
        ],
        For: [bloomLine with { Count = units }]
      ),
      Leaf(
        Charcoal,
        ores.Max(o => Math.Ceiling(blooms * o.PerBloom / o.PerFuel)),
        bloomLine
      ),
    ];
  }

  // What BlockEntityBloomery.CanAdd takes for ore and smelts to a bloom, at its Ore2FuelRatio.
  private static IEnumerable<Ore> Ores(IWorldAccessor world) {
    foreach (Item item in world.Items.Where(i => i?.Code != null)) {
      var stack = new ItemStack(item);
      if (
        item.GetCombustibleProperties(world, stack, null)
          is { SmeltedStack: { } made } burn
        && made.Code?.ToString() == Bloom
        && burn.MeltingPoint
          is >= BlockEntityBloomery.MinTemp
            and < BlockEntityBloomery.MaxTemp
      )
        yield return new Ore(
          item.Code.ToString(),
          (double)burn.SmeltedRatio / Math.Max(1, made.StackSize),
          stack.ItemAttributes?["bloomeryFuelRatio"].AsInt(burn.SmeltedRatio)
            ?? burn.SmeltedRatio
        );
    }
  }

  private static void Puddle(
    List<BillLine> lines,
    double balls,
    IReadOnlyList<BillFor> parents
  ) {
    const double perHeat =
      (double)PuddlingHearthLayout.PigCapacity
      * ItemPig.PigUnits
      / WroughtBallItemDefinitions.BallUnits;
    double full = Math.Floor(balls / perHeat);
    double rest = balls - full * perHeat;
    double pigs =
      full * PuddlingHearthLayout.PigCapacity
      + Math.Ceiling(
        rest * WroughtBallItemDefinitions.BallUnits / ItemPig.PigUnits
      );
    double heats = Math.Ceiling(balls / perHeat);
    double fuelKg =
      heats
      * (IiexValues.PuddlingMeltHours + IiexValues.PuddlingBoilHours)
      / IiexValues.PuddlingPace
      * IiexValues.PuddlingFiringKgPerHour;
    BillFor ballLine = new(
      BillDepartment.Puddling,
      BillLineKind.Work,
      Ball,
      balls
    );
    lines.AddRange([
      new(
        BillDepartment.Puddling,
        BillLineKind.Work,
        Ball,
        balls,
        "",
        [new("iiex:bill-puddle", [balls, pigs, heats])],
        For: parents
      ),
      Leaf(Fettle, heats * FettleItemDefinitions.PerBed, ballLine),
      new(
        BillDepartment.Puddling,
        BillLineKind.Work,
        CupolaBill.Coke,
        1,
        "",
        [
          new(
            "iiex:bill-smeltfuel",
            [Items(fuelKg, CupolaBill.Coke), Items(fuelKg, Charcoal)]
          ),
        ],
        For: [ballLine with { Count = 1 }]
      ),
    ]);
    BillFor charged = ballLine with { Count = pigs };
    int at = lines.FindIndex(l =>
      l.Department == BillDepartment.Stores && l.Code == CupolaBill.Pig
    );
    if (at < 0)
      lines.Add(
        new(
          BillDepartment.Stores,
          BillLineKind.Store,
          CupolaBill.Pig,
          pigs,
          "",
          For: [charged]
        )
      );
    else
      lines[at] = lines[at] with {
        Count = lines[at].Count + pigs,
        For = [.. lines[at].For ?? [], charged],
      };
  }

  private static double Items(double kg, string fuel) =>
    Math.Ceiling(kg / BlockEntityFurnaceCore.FuelItemMassKg(fuel));

  private static BillLine Leaf(string code, double count, BillFor parent) =>
    new(
      parent.Department,
      BillLineKind.Store,
      code,
      count,
      "",
      For: [parent with { Count = count }]
    );
}

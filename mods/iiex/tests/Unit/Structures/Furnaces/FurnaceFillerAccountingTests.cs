using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins that every furnace core layout's declared filler cells match the cells its parts supply.</summary>
public class FurnaceFillerAccountingTests {
  #region Harness

  private static readonly (string Domain, Assembly Assembly)[] Sources =
  [
    ("iiex", typeof(Recipes.Grid.Furnaces.FurnaceRecipeDefinitions).Assembly),
    ("exlib", typeof(ExCodes).Assembly),
  ];

  /// <summary>Every concrete variant code the mods emit, mapped to the def that emits it.</summary>
  private static readonly Lazy<IReadOnlyDictionary<string, JObject>> Defs = new(
    BuildConcreteDefs
  );

  private static IReadOnlyDictionary<string, JObject> BuildConcreteDefs() {
    var byCode = new Dictionary<string, JObject>(StringComparer.Ordinal);
    foreach ((string domain, Assembly asm) in Sources)
      foreach (IExDef def in DefinitionGoldens.Collect(domain, asm)) {
        // Recipe defs serialise as an array.
        if (def.ToJson() is not JObject json)
          continue;
        if (json["code"]?.Value<string>() is not { } code)
          continue;
        JObject resolved = DefinitionLayouts.Resolved(json);
        foreach (string variant in Variants(code, json))
          byCode[$"{domain}:{variant}"] = resolved;
      }
    return byCode;
  }

  /// <summary>The cartesian product of a def's variant groups, in declaration order.</summary>
  private static IEnumerable<string> Variants(string code, JObject def) {
    IEnumerable<string> codes = [code];
    foreach (JToken group in def["variantgroups"] as JArray ?? []) {
      string[] states =
        (group["states"] as JArray)?.Select(s => s.Value<string>()!).ToArray()
        ?? [];
      if (states.Length == 0)
        continue;
      codes = codes.SelectMany(c => states.Select(s => $"{c}-{s}")).ToArray();
    }
    return codes;
  }

  private readonly record struct Cell(int X, int Y, int Z, string Code) {
    public Vec3i Offset => new(X, Y, Z);

    public override string ToString() => $"({X},{Y},{Z})";
  }

  /// <summary>Every cell of a layout, with its legend code resolved through the block numbers.</summary>
  private static IReadOnlyList<Cell> Cells(JObject def) {
    JObject layout = (JObject)def["attributes"]!["multiblockStructure"]!;
    var codes = ((JObject)layout["blockNumbers"]!)
      .Properties()
      .ToDictionary(p => p.Value.Value<int>(), p => p.Name);
    return
    [
      .. ((JArray)layout["offsets"]!).Select(o => new Cell(
        o["x"]!.Value<int>(),
        o["y"]!.Value<int>(),
        o["z"]!.Value<int>(),
        codes[o["w"]!.Value<int>()]
      )),
    ];
  }

  /// <summary>The def a layout cell's code names and its side variant, or null when the code does not resolve to one def.</summary>
  private static (JObject Def, string Side)? PartAt(
    Cell cell,
    IReadOnlyDictionary<string, JObject> defs
  ) {
    if (defs.TryGetValue(cell.Code, out JObject? exact))
      return (exact, SideOf(cell.Code));
    if (!cell.Code.Contains('*', StringComparison.Ordinal))
      return null;

    var pattern = new Regex(
      "^" + string.Join(".*", cell.Code.Split('*').Select(Regex.Escape)) + "$"
    );
    var matches = defs.Where(e => pattern.IsMatch(e.Key)).ToArray();
    if (matches.Length == 0)
      return null;
    string[] emitted = matches
      .Select(m => m.Value["attributes"]?["fillerOffsets"]?.ToString() ?? "")
      .Distinct(StringComparer.Ordinal)
      .ToArray();
    return emitted.Length == 1
      ? (matches[0].Value, SideOf(matches[0].Key))
      : null;
  }

  /// <summary>The trailing orientation segment of a resolved code, or north when it carries none.</summary>
  private static string SideOf(string code) {
    string last = code[(code.LastIndexOf('-') + 1)..];
    return last is "n" or "e" or "s" or "w" ? last : "n";
  }

  private static IReadOnlyList<Cell> Declared(IReadOnlyList<Cell> cells) =>
    [.. cells.Where(c => c.Code == ExCodes.Filler)];

  /// <summary>Every cell the layout's parts fill, each part's <c>fillerOffsets</c> rotated and offset to its cell.</summary>
  private static IReadOnlyList<Cell> Supplied(IReadOnlyList<Cell> cells) {
    var filled = new List<Cell>();
    foreach (Cell cell in cells) {
      if (PartAt(cell, Defs.Value) is not { } found)
        continue;
      (JObject part, string side) = found;
      int angle = ExOrientation.AngleFromSide(side);
      foreach (
        JToken off in part["attributes"]?["fillerOffsets"] as JArray ?? []
      ) {
        Vec3i local = ExOrientation.RotateOffset(
          off["x"]!.Value<int>(),
          off["y"]!.Value<int>(),
          off["z"]!.Value<int>(),
          angle
        );
        filled.Add(
          new Cell(
            cell.X + local.X,
            cell.Y + local.Y,
            cell.Z + local.Z,
            cell.Code
          )
        );
      }
    }
    return filled;
  }

  /// <summary>A furnace core def, found by the family member its <c>type</c> variant names.</summary>
  private static JObject Core(string type) =>
    Defs
      .Value.First(e =>
        e.Key.StartsWith($"iiex:furnace-{type}-", StringComparison.Ordinal)
      )
      .Value;

  private static string Render(IEnumerable<Vec3i> cells) =>
    string.Join(
      " ",
      cells
        .OrderBy(c => c.X)
        .ThenBy(c => c.Y)
        .ThenBy(c => c.Z)
        .Select(c => $"({c.X},{c.Y},{c.Z})")
    );

  #endregion

  #region Declared fillers match supplied fillers

  [Theory]
  [InlineData("puddlinghearth")]
  [InlineData("heatingcore")]
  [InlineData("cokeovencore")]
  [InlineData("cruciblecore")]
  public void Every_declared_filler_is_supplied_by_a_part(string type) {
    IReadOnlyList<Cell> cells = Cells(Core(type));
    var supplied = Supplied(cells).Select(c => c.Offset).ToHashSet();

    Vec3i[] orphans =
    [
      .. Declared(cells)
        .Select(c => c.Offset)
        .Where(o => !supplied.Contains(o)),
    ];

    Assert.True(
      orphans.Length == 0,
      $"{type} declares filler cells no part fills, so the structure can never complete: "
        + Render(orphans)
    );
  }

  // Fails when the top part stops filling the cells above the hearth's 3x3x3 block, or the hearth fills one outside it (mutant: drop (1, 1, 0) from the hearth's FillerOffsets, or the top's fillers).
  [Fact]
  public void The_cupola_hearth_and_top_fill_every_declared_filler() {
    IReadOnlyList<Cell> cells = Cells(Core("cupolahearth"));
    IReadOnlyList<Cell> filled = Supplied(cells);
    var supplied = filled.Select(c => c.Offset).ToHashSet();

    Vec3i[] orphans =
    [
      .. Declared(cells)
        .Select(c => c.Offset)
        .Where(o => !supplied.Contains(o)),
    ];

    Assert.Empty(orphans);
    var byTop = filled
      .Where(c =>
        c.Code.StartsWith("iiex:furnace-cupolatop", StringComparison.Ordinal)
      )
      .Select(c => c.Offset)
      .ToHashSet();
    Vec3i[] above =
    [
      .. Declared(cells).Select(c => c.Offset).Where(o => o.Y >= 5),
    ];
    Assert.NotEmpty(above);
    Assert.All(
      above,
      o => Assert.True(byTop.Contains(o), $"({o.X},{o.Y},{o.Z})")
    );
  }

  /// <summary>The cells round the cupola's chimney, which its top claims and the furnace does not ask for.</summary>
  private static bool IsChimneyRing(Cell cell) =>
    cell is { Y: 8 or 9 }
    && cell.Code.StartsWith("iiex:furnace-cupolatop", StringComparison.Ordinal);

  [Theory]
  [InlineData("puddlinghearth")]
  [InlineData("heatingcore")]
  [InlineData("cupolahearth")]
  [InlineData("cokeovencore")]
  [InlineData("cruciblecore")]
  public void Every_supplied_filler_is_declared_by_the_layout(string type) {
    IReadOnlyList<Cell> cells = Cells(Core(type));
    var declared = Declared(cells).Select(c => c.Offset).ToHashSet();

    string[] strays =
    [
      .. Supplied(cells)
        .Where(c => !declared.Contains(c.Offset) && !IsChimneyRing(c))
        .Select(c => $"{c} from {c.Code}")
        .Distinct(StringComparer.Ordinal),
    ];

    Assert.True(
      strays.Length == 0,
      $"{type} parts fill cells the layout does not declare, so a filler lands outside the "
        + "footprint: "
        + string.Join(" ", strays)
    );
  }

  /// <summary>Every furnace core has fillers to account for, so the two directions above examine something.</summary>
  [Theory]
  [InlineData("puddlinghearth")]
  [InlineData("heatingcore")]
  [InlineData("cupolahearth")]
  [InlineData("cokeovencore")]
  public void Every_furnace_core_has_fillers_to_account_for(string type) {
    IReadOnlyList<Cell> cells = Cells(Core(type));

    Assert.NotEmpty(Declared(cells));
    Assert.NotEmpty(Supplied(cells));
  }

  // Fails when the hearth's fillers are not the seventeen cells round its principal at (0, 0, 0) (mutant: drop (1, 0, -1) from the hearth's FillerOffsets).
  [Fact]
  public void The_hearth_supplies_the_seventeen_cells_round_its_principal() {
    IReadOnlyList<Cell> cells = Cells(Core("puddlinghearth"));

    string hearth = Render(
      Supplied(cells)
        .Where(c => c.Code.Contains("puddlinghearth", StringComparison.Ordinal))
        .Select(c => c.Offset)
    );

    Assert.Equal(
      "(0,0,-2) (0,0,-1) (0,1,-2) (0,1,-1) (0,1,0) (0,2,-2) (0,2,0) (0,3,0) "
        + "(1,0,-2) (1,0,-1) (1,0,0) (1,1,-2) (1,1,-1) (1,1,0) (1,2,-2) (1,2,0) (1,3,0)",
      hearth
    );
  }

  #endregion
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Patterns;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The flask fillings and patterns are the shape tool's output, and each pattern's mold entries agree with the pour
/// slot of its record, the entries read from the casting jobs. Types whose family has not moved are listed in <see cref="FlaskFamilies.NotGenerated"/>.</summary>
[Collection(ItemViewsCollection.Name)]
public class FlaskShapeProvenanceGuards {
  private const double Tolerance = 1e-4;

  private static readonly Regex FillingFile = new(
    @"^.*flask.*-filling-(?!(base|half)\.json$).+\.json$"
  );

  private static readonly Dictionary<string, string> SizeOfStation = new() {
    ["small"] = "smallflask",
    ["floor"] = "floorflask",
    ["pit"] = "pitflask",
    ["long"] = "longflask",
  };

  public sealed record PatternType(string Type, JToken Mold, string? Shape);

  private static IReadOnlyList<PatternType> Types() =>
    [
      .. PatternItemDefinitions.PatternTypes.Select(type => new PatternType(
        type,
        MoldOf(CastingJobSpecs.Of(type)),
        PatternItemDefinitions.ShapeOf(type)
      )),
    ];

  // The jobs' specs in the form Disagreements reads: the units of one piece and one entry a station.
  private static JToken MoldOf(IReadOnlyList<MoldSpec> specs) {
    static JObject Figures(MoldSpec spec) =>
      new() {
        ["pieces"] = spec.Pieces,
        ["fill"] = spec.Fill.ToString().ToLowerInvariant(),
        ["share"] = spec.Share,
        ["exposure"] = spec.Exposure,
      };
    return new JObject {
      ["units"] = Assert.Single(specs.Select(s => s.UnitsPerPiece).Distinct()),
      ["stations"] = new JArray(
        specs.Select(spec => {
          JObject entry = Figures(spec);
          entry["size"] = spec.Station[(spec.Station.IndexOf(':') + 1)..];
          entry["shape"] = spec.Shape;
          if (spec.Core != null)
            entry["core"] = spec.Core;
          if (spec.Mould == MouldKind.Closed)
            entry["mould"] = "closed";
          if (spec.Right is { } right)
            entry["right"] = Figures(right);
          return entry;
        })
      ),
    };
  }

  private static string ShapesDir =>
    Path.Combine(RepoPaths.Assets("iiex"), "shapes");

  private static string CastingsDir =>
    Path.Combine(RepoPaths.Mod("iiex"), "castings");

  private static string AssetShape(string asset) =>
    asset[(asset.IndexOf(':') + 1)..] + ".json";

  #region Provenance

  private static Dictionary<string, string> Rows(string file) =>
    File.Exists(file)
      ? File.ReadLines(file)
        .Where(l => l.Trim().Length > 0)
        .Select(l => JObject.Parse(l))
        .ToDictionary(r => (string)r["path"]!, r => (string)r["sha256"]!)
      : [];

  private static string Sha256(string file) =>
    Convert
      .ToHexString(SHA256.HashData(File.ReadAllBytes(file)))
      .ToLowerInvariant();

  private static bool RowMatches(
    Dictionary<string, string> rows,
    string shape,
    string sha
  ) =>
    rows.Any(r =>
      (r.Key == shape || r.Key.EndsWith("/" + shape, StringComparison.Ordinal))
      && string.Equals(r.Value, sha, StringComparison.OrdinalIgnoreCase)
    );

  private static IEnumerable<string> FlaskFiles(string shapes) =>
    Directory
      .EnumerateFiles(Path.Combine(shapes, "casting"), "*.json")
      .Where(f => FillingFile.IsMatch(Path.GetFileName(f)))
      .Concat(
        Directory.EnumerateFiles(Path.Combine(shapes, "item"), "pattern-*.json")
      )
      .Order();

  private static Dictionary<string, List<string>> FillingOwners(
    IEnumerable<PatternType> types
  ) {
    var owners = new Dictionary<string, List<string>>();
    void Own(string shape, string type) {
      if (!owners.TryGetValue(shape, out List<string>? list))
        owners[shape] = list = [];
      list.Add(type);
    }
    foreach (PatternType t in types)
      foreach (JToken st in t.Mold["stations"]!) {
        string shape = AssetShape((string)st["shape"]!);
        foreach (
          string laid in new[] { shape, shape.Replace(".json", "-right.json") }
        ) {
          Own(laid, t.Type);
          if ((string?)st["mould"] == "closed")
            Own(
              laid.Replace("/longflask-filling-", "/longflask-cope-filling-"),
              t.Type
            );
        }
      }
    return owners;
  }

  private static string[] PatternOwners(
    string rel,
    IEnumerable<PatternType> types
  ) =>
    [
      .. types
        .Where(t =>
          Regex.IsMatch(
            rel,
            $@"^item/{Regex.Escape(Path.GetFileNameWithoutExtension(t.Shape is { } s ? AssetShape(s) : "pattern-" + t.Type))}\.json$"
          )
        )
        .Select(t => t.Type),
    ];

  /// <summary>The faults of the flask fillings and patterns under <paramref name="shapes"/> against the runtime rows.</summary>
  /// <param name="shapes">The mod's shapes folder.</param>
  /// <param name="rowsFile">The <c>runtime-provenance.jsonl</c> rows; absent counts as no rows.</param>
  /// <param name="notGenerated">Families to the types not yet generated.</param>
  /// <param name="types">The pattern types and their mold specs.</param>
  /// <param name="unowned">Shapes under <paramref name="shapes"/> that no type owns and that are kept.</param>
  /// <returns>One line per file with no owning type that is not kept, per kept shape that is missing or owned, per file neither generated nor owned only by listed types, and per listed type that is unknown or wholly generated.</returns>
  public static IReadOnlyList<string> Ungenerated(
    string shapes,
    string rowsFile,
    IReadOnlyDictionary<string, string[]> notGenerated,
    IReadOnlyList<PatternType> types,
    IReadOnlyCollection<string> unowned
  ) {
    Dictionary<string, string> rows = Rows(rowsFile);
    Dictionary<string, List<string>> fillings = FillingOwners(types);
    HashSet<string> listed = [.. notGenerated.Values.SelectMany(t => t)];
    var files = new Dictionary<string, int>();
    var generated = new Dictionary<string, int>();
    var faults = new List<string>();

    foreach (string file in FlaskFiles(shapes)) {
      string rel = Path.GetRelativePath(shapes, file).Replace('\\', '/');
      string[] owners = rel.StartsWith("casting/", StringComparison.Ordinal)
        ? fillings.TryGetValue(rel, out List<string>? o)
          ? [.. o]
          : []
        : PatternOwners(rel, types);
      if (owners.Length == 0) {
        if (!unowned.Contains(rel))
          faults.Add($"{rel}: no pattern type owns it");
        continue;
      }
      if (unowned.Contains(rel))
        faults.Add(
          $"{rel}: owned by {string.Join(", ", owners)}, remove it from the kept list"
        );
      bool made = RowMatches(rows, rel, Sha256(file));
      foreach (string owner in owners) {
        files[owner] = files.GetValueOrDefault(owner) + 1;
        if (made)
          generated[owner] = generated.GetValueOrDefault(owner) + 1;
      }
      if (!made && !owners.All(listed.Contains))
        faults.Add(
          $"{rel}: no runtime row with its sha256 ({string.Join(", ", owners)})"
        );
    }

    foreach (string shape in unowned.Order())
      if (!File.Exists(Path.Combine(shapes, shape)))
        faults.Add($"{shape}: listed as kept and not on disk");
    HashSet<string> known = [.. types.Select(t => t.Type)];
    foreach (string type in listed.Order())
      if (!known.Contains(type))
        faults.Add($"{type}: listed as not generated, and not a pattern type");
      else if (
        files.GetValueOrDefault(type) > 0
        && files[type] == generated.GetValueOrDefault(type)
      )
        faults.Add($"{type}: generated, remove it from the not-generated list");
    return faults;
  }

  /// <summary>Fails when a flask filling or pattern is neither a recorded runtime copy of a generated output nor owned only
  /// by a type of a family not yet moved, or a listed type is wholly generated.</summary>
  [Fact]
  public void Every_flask_filling_and_pattern_is_generated_or_listed() {
    IReadOnlyList<string> faults = Ungenerated(
      ShapesDir,
      Path.Combine(CastingsDir, "runtime-provenance.jsonl"),
      FlaskFamilies.NotGenerated,
      Premise.NotEmpty(Types(), "pattern types"),
      FlaskFamilies.DrawnWithoutPattern
    );
    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  /// <summary>Fails when a type is listed under two families, so a type could be moved from one list and still stand in another.</summary>
  [Fact]
  public void The_not_generated_lists_hold_no_pattern_type_twice() {
    string[] listed = [.. FlaskFamilies.NotGenerated.Values.SelectMany(t => t)];
    Assert.Equal(
      listed.Order(),
      listed.Distinct().Order(),
      StringComparer.Ordinal
    );
  }

  #endregion

  #region Record agreement

  private static IEnumerable<double[]> Bodies(JToken piece) =>
    piece switch {
      JObject b => [Corners(b)],
      JArray a
        when a.Count > 0
          && a[0].Type != JTokenType.Array
          && a[0].Type != JTokenType.Object =>
      [
        [.. a.Select(v => (double)v)],
      ],
      JArray a => a.SelectMany(Bodies),
      _ => [],
    };

  private static double[] Corners(JObject b) =>
    [
      .. new[] { "x1", "y1", "z1", "x2", "y2", "z2" }.Select(k =>
        (double)b[k]!
      ),
    ];

  private sealed record Cut(string Kind, int Into, double[][] Boxes) {
    public bool Is(Cut other) =>
      Kind == other.Kind
      && Into == other.Into
      && Boxes.Length == other.Boxes.Length
      && Boxes
        .Zip(other.Boxes)
        .All(z => z.First.Zip(z.Second).All(v => Near(v.First, v.Second)));

    public override string ToString() =>
      $"{Kind} into {Into} {string.Join("; ", Boxes.Select(b => string.Join(", ", b)))}";
  }

  // The cuts of a feeds array in its order; a head is no cut.
  private static List<Cut> Feeds(JToken? feeds) =>
    [
      .. (feeds as JArray ?? [])
        .Where(f => (string)f["kind"]! != "head")
        .Select(f => new Cut(
          (string)f["kind"]!,
          (int?)f["into"] ?? 0,
          [
            .. ((JArray)f["boxes"]!).Select(b =>
              b.Select(v => (double)v).ToArray()
            ),
          ]
        )),
    ];

  private static bool Near(double a, double b) => Math.Abs(a - b) < Tolerance;

  /// <summary>The disagreements between a pattern type's mold entries and the pour slots of its records.</summary>
  /// <param name="type">The pattern type.</param>
  /// <param name="mold">The type's mold spec with its metal typed, from <see cref="FillingBoxes.Of"/>: <c>units</c> and <c>stations</c>.</param>
  /// <param name="pours">The generated fillings of the type: runtime name and pour slot.</param>
  /// <returns>One line per difference: a station on one side only, a shape name, the pieces a job or fit gives, cavity, feeds, fill, share, core, exposure or units. The units are those of one record where the records differ by the one unit of their rounding, and those of <see cref="FlaskFamilies.KeptUnits"/> for a type listed there. A right entry (<c>right</c>) is compared with the record of side right, keyed <c>/right</c>.</returns>
  public static IReadOnlyList<string> Disagreements(
    string type,
    JToken mold,
    IReadOnlyList<(string Name, JObject Pour)> pours
  ) {
    var faults = new List<string>();
    string Key(string size, string? mould, string side) =>
      $"{size}/{mould ?? "open"}{(side == "right" ? "/right" : "")}";
    var entries = new Dictionary<string, JToken>();
    foreach (JToken st in mold["stations"]!) {
      entries[Key((string)st["size"]!, (string?)st["mould"], "left")] = st;
      if (st["right"] is not JObject changed)
        continue;
      var laid = (JObject)st.DeepClone();
      laid.Remove("right");
      foreach (JProperty changes in changed.Properties())
        laid[changes.Name] = changes.Value.DeepClone();
      entries[Key((string)st["size"]!, (string?)st["mould"], "right")] = laid;
    }
    Dictionary<string, (string Name, JObject Pour)> records =
      pours.ToDictionary(p =>
        Key(
          SizeOfStation[(string)p.Pour["station"]!],
          (string?)p.Pour["mould"],
          (string?)p.Pour["side"] ?? "left"
        )
      );

    long[] poured =
    [
      .. records
        .Values.Select(r => (long)r.Pour["units"]!["perPiece"]!)
        .Distinct()
        .Order(),
    ];
    long charged = (long)mold["units"]!;
    if (FlaskFamilies.KeptUnits.TryGetValue(type, out int kept)) {
      if (charged != kept)
        faults.Add($"{type}: units {charged}, kept at {kept}");
    } else if (
        poured.Length > 0
        && (!poured.Contains(charged) || poured[^1] - poured[0] > 1)
      )
      faults.Add(
        $"{type}: units {charged}, records {string.Join(", ", poured)}"
      );

    foreach (string key in entries.Keys.Except(records.Keys))
      faults.Add($"{type} {key}: mold entry with no record");
    foreach (string key in records.Keys.Except(entries.Keys))
      faults.Add($"{type} {key}: record with no mold entry");

    foreach ((string key, JToken entry) in entries) {
      if (!records.TryGetValue(key, out var rec))
        continue;
      JObject pour = rec.Pour;
      void Differ(string what, object? mine, object? theirs) =>
        faults.Add($"{type} {key}: {what} {mine}, record {theirs}");

      string shape = "iiex:casting/" + rec.Name;
      if (key.EndsWith("/right") && shape.EndsWith("-right"))
        shape = shape[..^"-right".Length];
      if ((string)entry["shape"]! != shape)
        Differ("shape", entry["shape"], shape);

      int laid = ((JArray)pour["pieces"]!).Count;
      if ((int)entry["pieces"]! != laid)
        Differ("pieces", entry["pieces"], laid);
      if (pour["job"] is not JObject job || pour["fit"] is null)
        faults.Add($"{type} {key}: record carries no job and fit");
      else {
        int fit = (int)pour["fit"]!;
        int want =
          job["stock"] is { } s && (bool)s
            ? fit
            : Math.Min((int)job["count"]!, fit);
        if (laid != want)
          Differ(
            "laid",
            laid,
            $"{want} (job {job.ToString(Newtonsoft.Json.Formatting.None)}, fit {fit})"
          );
      }

      List<double[][]> mine =
      [
        .. ((JArray)entry["cavity"]!).Select(p => Bodies(p).ToArray()),
      ];
      List<double[][]> theirs =
      [
        .. ((JArray)pour["cavity"]!).Select(p => Bodies(p).ToArray()),
      ];
      bool sameCavity =
        mine.Count == theirs.Count
        && mine.Zip(theirs)
          .All(z =>
            z.First.Length == z.Second.Length
            && z.First.Zip(z.Second)
              .All(b => b.First.Zip(b.Second).All(v => Near(v.First, v.Second)))
          );
      if (!sameCavity)
        Differ(
          "cavity",
          new JArray(entry["cavity"]!).ToString(
            Newtonsoft.Json.Formatting.None
          ),
          pour["cavity"]!.ToString(Newtonsoft.Json.Formatting.None)
        );

      if ((string)entry["fill"]! != (string)pour["fill"]!)
        Differ("fill", entry["fill"], pour["fill"]);
      JToken units = pour["units"]!;
      long share = (long?)entry["share"] ?? 0;
      if (share != (long)units["share"]!)
        Differ("share", share, units["share"]);
      if ((entry["core"] != null) != (((JArray)pour["cores"]!).Count > 0))
        Differ(
          "core",
          entry["core"] ?? "none",
          $"{((JArray)pour["cores"]!).Count} cores"
        );
      double exposure = (double?)entry["exposure"] ?? 0;
      if (!Near(exposure, (double)pour["exposure"]!))
        Differ("exposure", exposure, pour["exposure"]);

      List<Cut> mineFeeds = Feeds(entry["feeds"]);
      List<Cut> theirFeeds = Feeds(pour["feeds"]);
      if (mineFeeds.Count != theirFeeds.Count)
        Differ("feeds", $"{mineFeeds.Count} cuts", $"{theirFeeds.Count}");
      else
        for (int i = 0; i < mineFeeds.Count; i++)
          if (!mineFeeds[i].Is(theirFeeds[i]))
            Differ($"feed {i}", mineFeeds[i], theirFeeds[i]);
    }
    return faults;
  }

  private static IEnumerable<(string Type, string Name, JObject Pour)> Pours() {
    string[] files = Premise
      .NotEmpty(
        Directory
          .EnumerateFiles(Path.Combine(CastingsDir, "pours"), "*.part.json")
          .Order(),
        "pour records"
      )
      .ToArray();
    foreach (string file in files) {
      if (
        JObject.Parse(File.ReadAllText(file))["pour"] is not JObject { } pour
        || pour["cavity"] is null
      )
        continue;
      string name = Path.GetFileName(file)[..^"-proposed.part.json".Length];
      yield return (
        ((string)pour["pattern"]!)["pattern-".Length..],
        name,
        pour
      );
    }
  }

  /// <summary>Fails when a type outside the not-generated lists has mold entries that differ from its records' pour slots.</summary>
  [Fact]
  public void A_moved_type_has_the_values_of_its_record() {
    HashSet<string> listed =
    [
      .. FlaskFamilies.NotGenerated.Values.SelectMany(t => t),
    ];
    ILookup<string, (string Type, string Name, JObject Pour)> pours = Pours()
      .ToLookup(p => p.Type);
    var faults = new List<string>();
    foreach (PatternType t in Types().Where(t => !listed.Contains(t.Type)))
      faults.AddRange(
        Disagreements(
          t.Type,
          FillingBoxes.Of(t.Mold),
          [.. pours[t.Type].Select(p => (p.Name, p.Pour))]
        )
      );
    Assert.True(faults.Count == 0, string.Join("\n", faults));
  }

  #endregion
}

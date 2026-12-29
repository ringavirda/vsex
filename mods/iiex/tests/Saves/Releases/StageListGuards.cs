using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The construction stage lists of the tree against <c>released/stages/*.json</c>, the lists a
/// released build saved parts on: each block code without its side, then each stage's name and the keys it
/// stored.</summary>
[Collection(SharedIiex.Name)]
public class StageListGuards(SharedIiex shared) {
  public sealed record Released(string? Name, string[] Keys);

  /// <summary>One construction as the tree has it: each stage's name with the keys it stores or reads, each
  /// gone row's name with the stage it is read as, and the old order it gives a stage number.</summary>
  public sealed record Current(
    List<(string? Name, HashSet<string> Keys)> Stages,
    Dictionary<string, string> Gone,
    string[]? Numbered
  );

  // A stored key a kept stage may stop reading, each with its reason.
  private static readonly Dictionary<
    (string Block, string Stage, string Key),
    string
  > Dropped = new[]
  {
    ("first-course", "1"),
    ("second-course", "2"),
    ("third-course", "3"),
  }
    .SelectMany(course =>
      new[]
      {
        ("brick", "the part is one kind of common brick"),
        ("fire", "the part's entity reads it as the kind paid"),
      }.Select(key =>
        (
          Row: (
            "iiex:furnace-coldblasttop",
            course.Item1,
            key.Item1 + course.Item2
          ),
          Why: key.Item2
        )
      )
    )
    .Concat(
      new[]
      {
        ("second-course", "brick2"),
        ("third-course", "brick3"),
        ("fourth-course", "brick4"),
      }.Select(row =>
        (
          Row: ("iiex:furnace-cupolatop", row.Item1, row.Item2),
          Why: "the part is one kind of common brick"
        )
      )
    )
    .Append(
      (
        Row: ("iiex:furnace-cupolatop", "first-course", "brick1"),
        Why: "the part's refractory brick is laid by trowel once it is built"
      )
    )
    .Concat(
      new[]
      {
        ("first-course", "brick1"),
        ("second-course", "brick2"),
        ("back-stone", "brick7"),
        ("slag-notch", "brick8"),
        ("timpstone", "brick10"),
        ("iron-tap", "brick12"),
      }.Select(row =>
        (
          Row: ("iiex:furnace-coldblasthearth", row.Item1, row.Item2),
          Why: "the part's refractory brick is laid by trowel once it is built"
        )
      )
    )
    .Concat(
      new[]
      {
        ("first-course", "brick1"),
        ("second-course", "brick2"),
        ("iron-tap", "brick3"),
        ("third-course", "brick7"),
        ("tuyere-bricks", "brick8"),
      }.Select(row =>
        (
          Row: ("iiex:furnace-cupolahearth", row.Item1, row.Item2),
          Why: "the part's refractory brick is laid by trowel once it is built"
        )
      )
    )
    .Concat(
      new[]
      {
        ("first-course", "brick2"),
        ("second-course", "brick3"),
        ("third-course", "brick4"),
        ("tap-front", "brick5"),
        ("door-jambs", "brick7"),
      }.Select(row =>
        (
          Row: ("iiex:furnace-puddlinghearth", row.Item1, row.Item2),
          Why: "the part's refractory brick is laid by trowel once it is built"
        )
      )
    )
    .Concat(
      new[]
      {
        ("first-course", "brick1"),
        ("second-course", "brick3"),
        ("third-course", "brick4"),
        ("fourth-course", "brick5"),
      }.Select(row =>
        (
          Row: ("iiex:furnace-puddlingfirebox", row.Item1, row.Item2),
          Why: "the part's refractory brick is laid by trowel once it is built"
        )
      )
    )
    .ToDictionary(dropped => dropped.Row, dropped => dropped.Why);

  private static readonly Regex Side = new("-(north|east|south|west|[nesw])$");

  private static readonly Regex Placeholder = new(@"\{([^}]*)\}");

  /// <summary>One line per released stage name neither in its list nor in a row, per row that reads as no
  /// stage, and per released key a kept stage neither stores nor reads and <paramref name="dropped"/> does not
  /// name.</summary>
  public static List<string> Lost(
    IReadOnlyDictionary<string, Released[]> released,
    IReadOnlyDictionary<string, Current> tree,
    IReadOnlyDictionary<(string, string, string), string> dropped
  ) {
    var found = new List<string>();
    foreach ((string block, Current now) in tree)
      foreach ((string gone, string readAs) in now.Gone)
        if (now.Stages.All(s => s.Name != readAs))
          found.Add($"{block}: row '{gone}' reads as no stage '{readAs}'");
    foreach ((string block, Released[] stages) in released) {
      tree.TryGetValue(block, out Current? now);
      foreach (Released stage in stages) {
        if (stage.Name is not { } name)
          continue;
        int kept = now?.Stages.FindIndex(s => s.Name == name) ?? -1;
        if (kept < 0) {
          if (now?.Gone.ContainsKey(name) != true)
            found.Add($"{block}: stage '{name}' is gone with no row");
          continue;
        }
        foreach (string key in stage.Keys)
          if (
            !now!.Stages[kept].Keys.Contains(key)
            && !dropped.ContainsKey((block, name, key))
          )
            found.Add($"{block}: stage '{name}' no longer reads '{key}'");
      }
    }
    return found;
  }

  /// <summary>One line per list with a row for a gone stage whose <c>stagesNumbered</c> is not the order
  /// <paramref name="numbers"/> saved its stage numbers in, and per list with that order and a stage with no
  /// name.</summary>
  public static List<string> Unnumbered(
    IReadOnlyDictionary<string, Released[]> numbers,
    IReadOnlyDictionary<string, Current> tree
  ) {
    var found = new List<string>();
    foreach ((string block, Current now) in tree) {
      if (
        now.Gone.Count > 0
        && numbers.TryGetValue(block, out Released[]? stages)
        && now.Numbered?.SequenceEqual(stages.Select(s => s.Name)) != true
      )
        found.Add($"{block}: stagesNumbered is not the released order");
      if (now.Numbered != null && now.Stages.Any(s => s.Name == null))
        found.Add($"{block}: stagesNumbered with a stage that has no name");
    }
    return found;
  }

  private static string[] Stored(JToken stage) =>
    [
      .. (stage["requireStacks"] as JArray ?? [])
        .Select(i => (string?)(i["storeAs"] ?? i["storeWildCard"]))
        .OfType<string>(),
    ];

  private static Current Read(JToken properties) =>
    new(
      [
        .. properties["stages"]!.Select(s =>
          (
            (string?)s["name"],
            Stored(s)
              .Concat(
                (s["requireStacks"] as JArray ?? []).SelectMany(i =>
                  Placeholder
                    .Matches((string)i["code"]!)
                    .Select(m => m.Groups[1].Value)
                )
              )
              .ToHashSet()
          )
        ),
      ],
      (properties["stagesGone"] as JObject)
        ?.Properties()
        .ToDictionary(p => p.Name, p => (string)p.Value["readAs"]!)
        ?? [],
      properties["stagesNumbered"]?.ToObject<string[]>()
    );

  private Dictionary<string, JToken> Constructions() {
    var found = new Dictionary<string, JToken>();
    foreach (
      Block block in shared.World.World.Blocks.Where(b => b?.Code != null)
    )
      foreach (
        BlockEntityBehaviorType behaviour in block.BlockEntityBehaviors ?? []
      )
        if (behaviour.Name == "ExRightClickConstructable")
          found.TryAdd(block.Code.ToString(), behaviour.properties.Token);
    return found;
  }

  private static string[] Files() =>
    Directory.GetFiles(
      Path.Combine(RepoPaths.Mod("iiex"), "released", "stages"),
      "*.json"
    );

  private static Dictionary<string, Released[]> Read(string file) =>
    JsonConvert.DeserializeObject<Dictionary<string, Released[]>>(
      File.ReadAllText(file)
    )!;

  // Fails when a released stage leaves a list with no row, a row names no stage, a kept stage stops
  // reading a key it stored, or a list with a row gives no old order or another one.
  [Fact]
  public void Every_released_stage_loads_at_a_stage_of_the_tree() {
    var tree = new Dictionary<string, Current>();
    foreach ((string code, JToken properties) in Constructions())
      tree.TryAdd(Side.Replace(code, ""), Read(properties));

    Assert.Empty(
      Premise
        .NotEmpty(Files(), "released stage lists")
        .SelectMany(file => Lost(Read(file), tree, Dropped))
    );
    // The alpha is the one release whose saves hold a stage number with no name.
    Assert.Empty(
      Unnumbered(
        Read(Files().Single(f => Path.GetFileName(f) == "alpha.json")),
        tree
      )
    );
  }

  // Fails when Unnumbered passes a list with a row and no order or another order, or an ordered list with
  // an unnamed stage, or reports a list with no row or one no release saved.
  [Fact]
  [PlantedDefect(typeof(StageListGuards), nameof(Unnumbered))]
  public void A_list_that_lost_stages_without_its_old_order_is_reported() {
    var released = new Dictionary<string, Released[]> {
      ["iiex:part"] = [new("base", []), new("door", [])],
    };
    List<string> Of(string block, string rest) =>
      Unnumbered(
        released,
        new Dictionary<string, Current> {
          [block] = Read(JObject.Parse($$"""{ {{rest}} }""")),
        }
      );
    const string Stages = "\"stages\": [ { \"name\": \"base\" } ]";
    const string Rows =
      Stages + ", \"stagesGone\": { \"door\": { \"readAs\": \"base\" } }";
    const string Order = ", \"stagesNumbered\": [ \"base\", \"door\" ]";
    string[] wrong = ["iiex:part: stagesNumbered is not the released order"];

    Assert.Empty(Of("iiex:part", Rows + Order));
    Assert.Empty(Of("iiex:part", Stages));
    Assert.Empty(Of("iiex:other", Rows));
    Assert.Equal(wrong, Of("iiex:part", Rows));
    Assert.Equal(
      wrong,
      Of("iiex:part", Rows + ", \"stagesNumbered\": [ \"door\", \"base\" ]")
    );
    Assert.Equal(
      ["iiex:part: stagesNumbered with a stage that has no name"],
      Of("iiex:part", "\"stages\": [ { } ]" + Order)
    );
  }

  // Fails when Lost passes a stage taken out of a list, a row that reads as no stage or a key no longer
  // read, or reports a stage its row covers or a key the list of exceptions names.
  [Fact]
  [PlantedDefect(typeof(StageListGuards), nameof(Lost))]
  public void A_stage_taken_out_of_a_list_is_reported() {
    var released = new Dictionary<string, Released[]> {
      ["iiex:part"] =
      [
        new("base", []),
        new("walls", ["brick", "tier"]),
        new("door", []),
      ],
    };
    Current Definition(string rows, string code) =>
      Read(
        JObject.Parse(
          $$"""
          {
            "stages": [
              { "name": "base" },
              { "name": "walls", "requireStacks": [ { "code": "{{code}}", "storeAs": "tier" } ] }
            ],
            "stagesGone": { {{rows}} }
          }
          """
        )
      );
    List<string> Of(
      string rows,
      string code,
      params (string, string, string)[] dropped
    ) =>
      Lost(
        released,
        new Dictionary<string, Current> {
          ["iiex:part"] = Definition(rows, code),
        },
        dropped.ToDictionary(d => d, _ => "planted")
      );
    const string Row = "\"door\": { \"readAs\": \"walls\" }";

    Assert.Empty(Of(Row, "game:{brick}"));
    Assert.Equal(
      ["iiex:part: stage 'door' is gone with no row"],
      Of("", "game:{brick}")
    );
    Assert.Equal(
      ["iiex:part: row 'door' reads as no stage 'roof'"],
      Of("\"door\": { \"readAs\": \"roof\" }", "game:{brick}")
    );
    Assert.Equal(
      ["iiex:part: stage 'walls' no longer reads 'brick'"],
      Of(Row, "game:brick")
    );
    Assert.Empty(Of(Row, "game:brick", ("iiex:part", "walls", "brick")));
  }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Checks;
using ExpandedLib.Testing;
using NSubstitute;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>The setups that declare a <c>pack</c>, read as the playthrough's stages: each stage's
/// <c>after</c> names a stage file that exists and the chain never returns, every gathered code is
/// one a player takes from the world or the kit in <c>craft-kit.json</c>, and every grant names the
/// task that retires it; a stage another names in <c>after</c> ends each standing block of structure material at its cell; structure material is a code a stage places between the <c>place</c> and the <c>complete</c> of another block and does not complete itself.</summary>
public class PlaythroughLaws(ITestOutputHelper output) {
  private static string Setups =>
    Path.Combine(RepoPaths.Mod("iiex"), "tests", "EndToEnd", "live", "setups");

  private static string Kit =>
    Path.Combine(
      RepoPaths.Mod("iiex"),
      "tests",
      "Rules",
      "Lists",
      "craft-kit.json"
    );

  private const string Mod = "iiex";

  private sealed record Grant(string Code, int Count, string? Until);

  private sealed record Stage(
    string Name,
    string[] After,
    Dictionary<string, int> Runs,
    Dictionary<string, int> Gathered,
    Grant[] Grants,
    string[] Standing,
    HashSet<string> Structure
  ) {
    public string Id => $"{Mod}/setups/{Name}";

    public IEnumerable<string> GrantsWithoutUntil =>
      Grants.Where(g => string.IsNullOrWhiteSpace(g.Until)).Select(g => g.Code);
  }

  private static Stage? Read(string file) {
    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
    if (!doc.RootElement.TryGetProperty("pack", out JsonElement pack))
      return null;
    Dictionary<string, int> Counts(string key) =>
      pack.TryGetProperty(key, out JsonElement map)
        ? map.EnumerateObject()
          .ToDictionary(p => p.Name, p => p.Value.GetInt32())
        : [];
    Dictionary<string, int> runs = Counts("after");
    Grant[] grants = pack.TryGetProperty("grants", out JsonElement list)
      ?
      [
        .. list.EnumerateArray()
          .Select(g => new Grant(
            g.GetProperty("code").GetString()!,
            g.TryGetProperty("count", out JsonElement count)
              ? count.GetInt32()
              : 1,
            g.TryGetProperty("until", out JsonElement until)
              ? until.GetString()
              : null
          )),
      ]
      : [];
    string[] standing =
      pack.TryGetProperty("ends", out JsonElement ends)
      && ends.TryGetProperty("standing", out JsonElement entries)
        ? [.. entries.EnumerateArray().Select(e => e.GetString()!)]
        : [];
    return new Stage(
      doc.RootElement.GetProperty("setup").GetString()!,
      [.. runs.Keys],
      runs,
      Counts("gathered"),
      grants,
      standing,
      doc.RootElement.TryGetProperty("steps", out JsonElement steps)
        ? StructureCodes(steps)
        : []
    );
  }

  private static HashSet<string> StructureCodes(JsonElement steps) {
    Dictionary<string, List<(string? Id, string Code)>> windows = [];
    HashSet<string> done = [];
    List<(string? Id, string Code)> closed = [];
    foreach (JsonElement step in steps.EnumerateArray()) {
      if (step.TryGetProperty("place", out JsonElement place)) {
        string? id = place.TryGetProperty("id", out JsonElement i)
          ? i.GetString()
          : null;
        foreach (var laid in windows.Values)
          laid.Add((id, place.GetProperty("code").GetString()!));
        if (id != null)
          windows[id] = [];
      } else if (step.TryGetProperty("complete", out JsonElement complete)) {
        string of = complete.GetProperty("of").GetString()!;
        done.Add(of);
        if (windows.Remove(of, out var laid))
          closed.AddRange(laid);
      }
    }
    return
    [
      .. closed
        .Where(c => c.Id == null || !done.Contains(c.Id))
        .Select(c => c.Code),
    ];
  }

  private static Dictionary<string, Stage> Stages(string setups) =>
    Directory
      .GetFiles(setups, "*.json")
      .Select(Read)
      .OfType<Stage>()
      .ToDictionary(s => s.Id);

  private static int RunsOf(Stage stage, Dictionary<string, Stage> stages) =>
    stages
      .Values.Select(s => s.Runs.GetValueOrDefault(stage.Id))
      .Where(r => r > 0)
      .DefaultIfEmpty(1)
      .Max();

  private static readonly Regex CellEntry = new(
    @"@-?\d+,-?\d+,-?\d+$",
    RegexOptions.Compiled
  );

  // Stages whose successors lay their structure again in their own plots, so its entries are bare codes; hand-listed,
  // each successor named in the stage's own setup.
  private static readonly HashSet<string> Relaid =
  [
    "casting-plant-blast",
    "casting-plant-foundry",
    "play-castpipes",
    "play-puddling",
    "play-stations",
  ];

  private static bool Matches(string pattern, string code) =>
    pattern == code
    || Regex.IsMatch(
      code,
      "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$"
    );

  private static bool Gatherable(string code, HashSet<string> kit) =>
    kit.Any(k => Matches(k, code))
    || GatheredSources.All.Any(s => Matches(s.Pattern, code));

  public static IReadOnlyList<string> Findings(
    string setups,
    string kitFile,
    ITestOutputHelper? output = null
  ) {
    Dictionary<string, Stage> stages = Stages(setups);
    HashSet<string> kit =
    [
      .. JsonDocument
        .Parse(File.ReadAllText(kitFile))
        .RootElement.EnumerateObject()
        .Select(p => p.Name),
    ];
    HashSet<string> structure = [.. stages.Values.SelectMany(s => s.Structure)];
    List<string> findings = [];
    foreach (Stage stage in stages.Values.OrderBy(s => s.Name)) {
      foreach (string after in stage.After)
        if (!stages.ContainsKey(after))
          findings.Add(
            $"{stage.Name}: after names {after}, which is no stage file with a pack."
          );
      if (Cycles(stage, stages))
        findings.Add(
          $"{stage.Name}: its after chain returns to a stage it has passed."
        );
      foreach (
        string code in stage.Gathered.Keys.Where(c => !Gatherable(c, kit))
      )
        findings.Add(
          $"{stage.Name}: gathers {code}, which is neither gathered in the world nor in the kit."
        );
      foreach (string code in stage.GrantsWithoutUntil)
        findings.Add($"{stage.Name}: grants {code} with no until.");
      if (
        !Relaid.Contains(stage.Name)
        && stages.Values.Any(s => s.After.Contains(stage.Id))
      )
        foreach (
          string entry in stage.Standing.Where(e =>
            !CellEntry.IsMatch(e) && structure.Any(code => Matches(e, code))
          )
        )
          findings.Add(
            $"{stage.Name}: ends.standing {entry} is structure material and names no cell, and another stage starts from this one."
          );
    }
    if (findings.Count == 0 && output != null) {
      foreach (Stage stage in stages.Values.OrderBy(s => s.Name)) {
        output.WriteLine(
          $"{stage.Name}: runs {RunsOf(stage, stages)}, "
            + $"gathered through the chain {Total(stage, stages, 1)}"
        );
        foreach (Grant grant in stage.Grants)
          output.WriteLine(
            $"{stage.Name}: grant {grant.Code} x{grant.Count} until {grant.Until}"
          );
      }
      output.WriteLine(
        $"playthrough totals: {stages.Count} stage(s), "
          + $"{stages.Values.Sum(s => s.Gathered.Count)} gathered code(s), "
          + $"{stages.Values.Sum(s => s.Gathered.Values.Sum())} gathered unit(s)"
      );
    }
    return findings;
  }

  private static bool Cycles(Stage stage, Dictionary<string, Stage> stages) {
    HashSet<string> seen = [];
    bool Walk(Stage at) {
      if (!seen.Add(at.Name))
        return true;
      bool back = at.After.Any(a =>
        stages.TryGetValue(a, out Stage? next) && Walk(next)
      );
      seen.Remove(at.Name);
      return back;
    }
    return Walk(stage);
  }

  private static int Total(
    Stage stage,
    Dictionary<string, Stage> stages,
    int runs
  ) =>
    runs
    * (
      stage.Gathered.Values.Sum()
      + stage.Runs.Sum(a =>
        stages.TryGetValue(a.Key, out Stage? before)
          ? Total(before, stages, a.Value)
          : 0
      )
    );

  // Fails when a stage's runs are read from its own after entries instead of the entries of the stages that
  // name it.
  [Fact]
  public void A_stage_takes_its_runs_from_the_stages_that_name_it() {
    string dir = Directory.CreateTempSubdirectory("playlaws").FullName;
    try {
      File.WriteAllText(
        Path.Combine(dir, "a.json"),
        "{\"setup\": \"a\", \"pack\": {\"scope\": \"all\", \"after\": {\"iiex/setups/b\": 3}}}"
      );
      File.WriteAllText(
        Path.Combine(dir, "b.json"),
        "{\"setup\": \"b\", \"pack\": {\"scope\": \"all\"}}"
      );

      Dictionary<string, Stage> stages = Stages(dir);

      Assert.Equal(1, RunsOf(stages["iiex/setups/a"], stages));
      Assert.Equal(3, RunsOf(stages["iiex/setups/b"], stages));
    } finally {
      Directory.Delete(dir, true);
    }
  }

  // Fails when the printout drops the grants, so a grant stands in the pack without being listed.
  [Fact]
  public void Every_grant_is_printed() {
    string dir = Directory.CreateTempSubdirectory("playlaws").FullName;
    try {
      File.WriteAllText(
        Path.Combine(dir, "s.json"),
        "{\"setup\": \"s\", \"pack\": {\"scope\": \"all\", \"grants\": [{\"code\": \"iiex:bolt\", \"count\": 2, \"until\": \"CL1\"}]}}"
      );
      ITestOutputHelper printed = Substitute.For<ITestOutputHelper>();

      Assert.Empty(Findings(dir, Kit, printed));

      printed.Received(1).WriteLine("s: grant iiex:bolt x2 until CL1");
    } finally {
      Directory.Delete(dir, true);
    }
  }

  // Fails when a pack stage breaks a playthrough law or the shipped stages lose their pack.
  [Fact]
  public void The_shipped_stages_hold_the_laws() {
    Premise.NotEmpty(Stages(Setups), "pack stages");
    Assert.Empty(Findings(Setups, Kit, output));
  }

  private static IReadOnlyList<string> Planted(string pack, string? kit = null) {
    string dir = Directory.CreateTempSubdirectory("playlaws").FullName;
    try {
      File.WriteAllText(
        Path.Combine(dir, "s.json"),
        $"{{\"setup\": \"s\", \"pack\": {pack}}}"
      );
      string kitFile = Kit;
      if (kit != null) {
        kitFile = Path.Combine(dir, "kit.txt");
        File.WriteAllText(kitFile, kit);
      }
      return Findings(dir, kitFile);
    } finally {
      Directory.Delete(dir, true);
    }
  }

  // Fails when after is no longer checked against the stage files, so a missing stage passes.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void An_after_naming_no_stage_file_is_refused() =>
    Assert.Contains(
      "after names iiex/setups/nowhere",
      Assert.Single(
        Planted("{\"scope\": \"all\", \"after\": {\"iiex/setups/nowhere\": 1}}")
      )
    );

  // Fails when after is matched on its last segment, so another mod's stage of the same name passes.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void An_after_naming_another_mods_stage_is_refused() =>
    Assert.Contains(
      "after names other/setups/s",
      Assert.Single(
        Planted("{\"scope\": \"all\", \"after\": {\"other/setups/s\": 1}}")
      )
    );

  // Fails when the chain walk stops at the first stage, so a stage that starts from itself passes.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void An_after_chain_that_returns_is_refused() =>
    Assert.Contains(
      "returns to a stage",
      Assert.Single(
        Planted("{\"scope\": \"all\", \"after\": {\"iiex/setups/s\": 1}}")
      )
    );

  // Fails when the gathered check is dropped, so a code made by a recipe passes as gathered.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void A_gathered_code_a_recipe_makes_is_refused() =>
    Assert.Contains(
      "gathers iiex:boltblank",
      Assert.Single(
        Planted("{\"scope\": \"all\", \"gathered\": {\"iiex:boltblank\": 1}}")
      )
    );

  // Fails when the until check is dropped, so a grant that names no task passes.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void A_grant_without_until_is_refused() =>
    Assert.Contains(
      "grants iiex:bolt with no until",
      Assert.Single(
        Planted(
          "{\"scope\": \"all\", \"grants\": [{\"code\": \"iiex:bolt\", \"count\": 1}]}"
        )
      )
    );

  // Fails when a blank until counts as a task, so a grant that names nothing passes.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void A_grant_with_a_blank_until_is_refused() =>
    Assert.Contains(
      "grants iiex:bolt with no until",
      Assert.Single(
        Planted(
          "{\"scope\": \"all\", \"grants\": [{\"code\": \"iiex:bolt\", \"count\": 1, \"until\": \" \"}]}"
        )
      )
    );

  // Fails when the kit check is an exact match, so a kit pattern covers no gathered state.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void A_kit_pattern_covers_a_gathered_state() =>
    Assert.Empty(
      Planted(
        "{\"scope\": \"all\", \"gathered\": {\"game:burnedbrick-fire\": 1}}",
        "{\"game:burnedbrick-*\": {}}"
      )
    );

  // Fails when any kit key is accepted, so a code the kit patterns do not cover passes.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void A_code_no_kit_pattern_covers_is_refused() =>
    Assert.Contains(
      "gathers game:firebrick-fire",
      Assert.Single(
        Planted(
          "{\"scope\": \"all\", \"gathered\": {\"game:firebrick-fire\": 1}}",
          "{\"game:burnedbrick-*\": {}}"
        )
      )
    );

  private const string Furnace =
    "[{\"place\": {\"id\": \"f\", \"code\": \"iiex:furnace-core\", \"at\": [0, 0, 0]}}, "
    + "{\"place\": {\"code\": \"game:brick\", \"at\": [1, 0, 0]}}, "
    + "{\"complete\": {\"of\": \"f\"}}]";

  private static IReadOnlyList<string> PlantedChain(
    string standing,
    string name = "b"
  ) {
    string dir = Directory.CreateTempSubdirectory("playlaws").FullName;
    try {
      File.WriteAllText(
        Path.Combine(dir, "a.json"),
        "{\"setup\": \"a\", \"pack\": {\"scope\": \"all\", \"after\": {\"iiex/setups/"
          + name
          + "\": 1}}}"
      );
      File.WriteAllText(
        Path.Combine(dir, "b.json"),
        $"{{\"setup\": \"{name}\", \"steps\": {Furnace}, \"pack\": {{\"scope\": \"all\", \"ends\": {{\"standing\": {standing}}}}}}}"
      );
      return Findings(dir, Kit);
    } finally {
      Directory.Delete(dir, true);
    }
  }

  // Fails when the cell check is dropped, so a brick entry with no cell passes in a stage another starts from.
  [Fact]
  [PlantedDefect(typeof(PlaythroughLaws), nameof(Findings))]
  public void A_brick_entry_without_a_cell_in_a_named_stage_is_refused() =>
    Assert.Contains(
      "b: ends.standing game:brick is structure material and names no cell",
      Assert.Single(PlantedChain("[\"game:brick\"]"))
    );

  // Fails when a cell entry is refused, so a brick named by its cell cannot be carried.
  [Fact]
  public void A_brick_entry_with_a_cell_in_a_named_stage_passes() =>
    Assert.Empty(PlantedChain("[\"game:brick@1,0,0\"]"));

  // Fails when every entry needs a cell, so a machine placed by itself is refused as if it were structure material.
  [Fact]
  public void A_machine_entry_without_a_cell_in_a_named_stage_passes() =>
    Assert.Empty(PlantedChain("[\"iiex:furnace-core\"]"));

  // Fails when the listed stages are not exempt, so the cupola a successor re-lays must be carried by cells.
  [Fact]
  public void A_brick_entry_without_a_cell_in_a_stage_whose_structure_is_relaid_passes() =>
    Assert.Empty(PlantedChain("[\"game:brick\"]", "casting-plant-blast"));

  // Fails when the named-stage condition is dropped, so a stage no other starts from needs cells too.
  [Fact]
  public void A_brick_entry_without_a_cell_in_an_unnamed_stage_passes() {
    string dir = Directory.CreateTempSubdirectory("playlaws").FullName;
    try {
      File.WriteAllText(
        Path.Combine(dir, "b.json"),
        $"{{\"setup\": \"b\", \"steps\": {Furnace}, \"pack\": {{\"scope\": \"all\", \"ends\": {{\"standing\": [\"game:brick\"]}}}}}}"
      );
      Assert.Empty(Findings(dir, Kit));
    } finally {
      Directory.Delete(dir, true);
    }
  }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A copy of iiex's built assets as the pack's trim tool leaves it, and what the tool
/// printed.</summary>
public sealed class TrimmedStage : IDisposable {
  public TrimmedStage() => Output = Trim(Root, null);

  internal string Root { get; } = Copy();

  internal string Output { get; }

  public void Dispose() => Directory.Delete(Root, recursive: true);

  // The assets the build writes for the pack, of this run's configuration.
  internal static readonly string Built = Path.Combine(
    RepoPaths.Mod("iiex"),
    "src",
    "bin",
    new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name,
    "Mods",
    "mod",
    "assets"
  );

  internal static string Copy() {
    string root = Directory.CreateTempSubdirectory("packtrim").FullName;
    foreach (
      string file in Directory.EnumerateFiles(
        Built,
        "*",
        SearchOption.AllDirectories
      )
    ) {
      string to = Path.Combine(
        root,
        "assets",
        Path.GetRelativePath(Built, file)
      );
      Directory.CreateDirectory(Path.GetDirectoryName(to)!);
      File.Copy(file, to);
    }
    return root;
  }

  // In a process of its own, as the pack runs it: the tool empties the definition registry.
  internal static string Trim(string stage, string? release, string? dll = null) {
    var start = new ProcessStartInfo("dotnet") {
      RedirectStandardOutput = true,
      RedirectStandardError = true,
    };
    foreach (
      string arg in new[]
      {
        Path.Combine(AppContext.BaseDirectory, "ExmodTrim.dll"),
        RepoPaths.Root,
        stage,
        dll ?? typeof(IiexReleases).Assembly.Location,
        Path.Combine(RepoPaths.Mod("iiex"), "src"),
        Path.Combine(RepoPaths.Root, "lib", "src"),
        "--list",
      }
    )
      start.ArgumentList.Add(arg);
    start.Environment.Remove("EXLIB_RELEASE");
    if (release != null)
      start.Environment["EXLIB_RELEASE"] = release;
    using Process process = Process.Start(start)!;
    var error = process.StandardError.ReadToEndAsync();
    string output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    Assert.True(process.ExitCode == 0, output + error.Result);
    return output;
  }
}

public class PackTrimTests(TrimmedStage stage) : IClassFixture<TrimmedStage> {
  private bool Stands(string relative) =>
    File.Exists(Path.Combine(stage.Root, "assets", "iiex", relative));

  private string Text(string relative) =>
    File.ReadAllText(Path.Combine(stage.Root, "assets", "iiex", relative));

  [Theory]
  [InlineData("shapes/engine/watt.json")]
  [InlineData("layouts/engine/watt.json")]
  [InlineData("handbook/en/32-engines.vtml")]
  // Named by a withheld variant in the text of a shipped definition file.
  [InlineData("shapes/item/pattern-castbreastwheellargebeam.json")]
  // Under a path a definition provider states.
  [InlineData("textures/block/furnace/ck.png")]
  // Under a path with a part left open.
  [InlineData("shapes/furnace/chargedoor.json")]
  // Jobs that also name a shipped metal, with the filling one shows and its right twin.
  [InlineData("config/jobs/longflask/castbreastwheellargemiddlering.json")]
  [InlineData("config/jobs/workbench-vice/large-shuttle.json")]
  [InlineData(
    "shapes/casting/longflask-filling-castbreastwheellargemiddlering.json"
  )]
  [InlineData("shapes/casting/longflask-filling-castkilnfloorplate-right.json")]
  // Machines that only a withheld block works.
  [InlineData("config/jobmachines/planer.json")]
  [InlineData("config/jobmachines/boringmachine.json")]
  // Drawn for the release and named by nothing.
  [InlineData("shapes/engine/horizontal-proposed.json")]
  // Named by a marked shape alone.
  [InlineData("textures/block/metal/mercury.png")]
  // Under a path a shipped block's code leaves open.
  [InlineData("shapes/mpenergy/breastwheellarge-mirror.json")]
  public void What_only_a_later_release_uses_goes(string path) {
    Assert.False(Stands(path));
    Assert.False(
      Directory.Exists(Path.Combine(stage.Root, "assets", "iiex", path))
        && Directory
          .EnumerateFiles(Path.Combine(stage.Root, "assets", "iiex", path))
          .Any()
    );
  }

  [Theory]
  [InlineData("itemtypes/casting/pattern.json")]
  [InlineData("config/jobmachines/shaper.json")]
  // Twins of a filling the release still shows.
  [InlineData("shapes/casting/floorflask-filling-castbracket-right.json")]
  public void What_the_release_still_reads_stays(string path) =>
    Assert.True(Stands(path));

  [Fact]
  public void A_file_kept_in_doubt_is_printed() {
    string root = TrimmedStage.Copy();
    try {
      const string mercury = "iiex/textures/block/metal/mercury.png";
      File.WriteAllText(
        Path.Combine(root, "assets/iiex/shapes/block/loose.json"),
        "{ \"textures\": { \"mercury\": \"iiex:block/metal/mercury\" } }"
      );
      string output = TrimmedStage.Trim(root, null);
      Assert.True(File.Exists(Path.Combine(root, "assets", mercury)));
      Assert.Contains(
        $"kept, in doubt: {mercury} (named by iiex/shapes/block/loose.json)",
        output
      );
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when a loose picture of a later metal, which no mark can name outside the mod's domain, is
  // packed.
  [Fact]
  public void A_loose_file_named_after_a_later_state_goes() =>
    Assert.False(
      File.Exists(
        Path.Combine(
          stage.Root,
          "assets/game/textures/block/metal/ingot/cruciblesteel.png"
        )
      )
    );

  // Fails when a craft sequence of a withheld recipe is packed, or one of a shipped recipe is not.
  [Fact]
  public void The_craft_sequences_follow_their_recipes() {
    const string file = "config/craftsequences/workbench.json";
    var full = (JArray)
      JObject.Parse(
        File.ReadAllText(Path.Combine(TrimmedStage.Built, "iiex", file))
      )["sequences"]!;
    var left = (JArray)JObject.Parse(Text(file))["sequences"]!;
    string[] Recipes(JArray of) => [.. of.Select(s => (string)s["recipe"]!)];
    Assert.Contains("iiex:flywheel (from diagram)", Recipes(left));
    Assert.Contains("iiex:flywheel, large (from diagram)", Recipes(full));
    Assert.DoesNotContain("iiex:flywheel, large (from diagram)", Recipes(left));
    var lang = JObject.Parse(Text("lang/en.json"));
    Assert.NotNull(lang["craftstep-mpenergy-flywheel-1"]);
    Assert.Null(lang["craftstep-mpenergy-flywheellarge-1"]);
  }

  // Fails when a key that code names by its constant or its head goes, or a withheld metal keeps its name
  // (mutants: LangConstants answers nothing, `heads` left empty, Follows dropped).
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void A_key_that_code_names_or_completes_stays(string code) {
    var lang = JObject.Parse(Text($"lang/{code}.json"));
    Assert.NotNull(lang["sequenceboard-step"]);
    Assert.NotNull(lang["smokestack-crowded-north"]);
    Assert.NotNull(lang["smokestack-openend-west"]);
    Assert.Null(lang["metal-cruciblesteel"]);
  }

  // Fails when a marked lang key stays in a language, or a mark takes a key it does not match.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void The_marked_lang_keys_leave_every_language(string code) {
    var lang = JObject.Parse(Text($"lang/{code}.json"));
    Assert.Null(lang["boiler-info-water"]);
    Assert.Null(lang["iiex:kiln-ready"]);
    Assert.Null(lang["game:ingameerror-iiex-hoppertop-lidshut"]);
    Assert.NotNull(lang["iiex:tunneldoor-empty"]);
    Assert.NotNull(lang["firebox-empty"]);
  }

  // Fails when the zip's NOTICE lists a file the trim took out, or loses another list.
  [Fact]
  public void The_notice_lists_no_file_that_was_left_out() {
    string root = TrimmedStage.Copy();
    try {
      string notice = Path.Combine(root, "NOTICE.txt");
      File.Copy(Path.Combine(RepoPaths.Root, "NOTICE"), notice);
      TrimmedStage.Trim(root, null);
      string text = File.ReadAllText(notice);
      Assert.DoesNotContain("cruciblesteel.png", text);
      Assert.DoesNotContain("Textures copied from Vintage Story", text);
      Assert.Contains("Textures edited from Vintage Story's", text);
      Assert.Contains("textures/block/slag/slagbrick.png\n", text);
      Assert.Contains("Quoted passages", text);
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  [Fact]
  public void The_files_nothing_reaches_are_counted_and_listed() {
    const string file =
      "unreached: assets/iiex/shapes/block/castanvil/face.json";
    Assert.True(Stands("shapes/block/castanvil/face.json"));
    Assert.Contains(file, stage.Output);
    Assert.Contains(
      $"  {Regex.Count(stage.Output, "  unreached: ")} files nothing reaches stay",
      stage.Output
    );
  }

  // Fails when a diagram picture no shipped diagram draws is packed.
  [Fact]
  public void Every_diagram_picture_left_is_drawn_by_a_diagram() {
    Assert.True(Stands("textures/item/diagram/diag-lathe.png"));
    Assert.DoesNotContain(
      "unreached: assets/iiex/textures/item/diagram/",
      stage.Output
    );
  }

  [Fact]
  public void Every_job_left_has_its_machine_file() {
    var machines = Directory
      .EnumerateFiles(
        Path.Combine(stage.Root, "assets", "iiex", "config", "jobmachines"),
        "*.json"
      )
      .Select(f => (string)JObject.Parse(File.ReadAllText(f))["machine"]!)
      .ToHashSet();
    var jobs = Directory
      .EnumerateFiles(
        Path.Combine(stage.Root, "assets", "iiex", "config", "jobs"),
        "*.json",
        SearchOption.AllDirectories
      )
      .ToList();
    Premise.NotEmpty(jobs, "jobs left");

    var orphans = jobs.Where(f =>
        !machines.Contains(
          (string)JObject.Parse(File.ReadAllText(f))["machine"]!
        )
      )
      .ToList();

    Assert.True(orphans.Count == 0, string.Join("\n", orphans));
  }

  [Fact]
  public void A_job_stays_while_a_kept_file_declares_its_machine_or_none_does() {
    const string jobs = "assets/iiex/config/jobs/";
    string root = TrimmedStage.Copy();
    try {
      string planer = Directory
        .EnumerateFiles(Path.Combine(root, jobs, "planer"), "*.json")
        .First(f => !File.ReadAllText(f).Contains("flywheellarge"));
      var foreign = JObject.Parse(File.ReadAllText(planer));
      foreign["machine"] = "other:machine";
      string elsewhere = Path.Combine(root, jobs, "elsewhere.json");
      File.WriteAllText(elsewhere, foreign.ToString());
      File.WriteAllText(
        Path.Combine(root, "assets/iiex/config/jobmachines/second.json"),
        "{ \"machine\": \"iiex:planer\" }"
      );
      TrimmedStage.Trim(root, null);
      Assert.True(File.Exists(planer));
      Assert.True(File.Exists(elsewhere));
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  [Fact]
  public void A_marked_metal_file_stays_and_is_printed() {
    Assert.True(Stands("config/metals/cruciblesteel.json"));
    Assert.Contains(
      "kept, in doubt: iiex/config/metals/cruciblesteel.json (read before "
        + "the release drop)",
      stage.Output
    );
  }

  [Fact]
  public void A_withheld_variant_is_cut_from_a_shipped_file() {
    string pattern = Text("itemtypes/casting/pattern.json");
    Assert.DoesNotContain("castbreastwheellarge", pattern);
    Assert.Contains("castpipe", pattern);
    JObject.Parse(pattern);
  }

  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void The_names_of_withheld_content_leave_every_language(string code) {
    var keys = JObject
      .Parse(Text($"lang/{code}.json"))
      .Properties()
      .Select(p => p.Name)
      .ToList();
    Assert.DoesNotContain("item-cast-kiln-cone", keys);
    Assert.DoesNotContain("block-enginewatt-*", keys);
    Assert.DoesNotContain("itemcount-flywheellarge-boss", keys);
    Assert.DoesNotContain("itemcount-bored-flywheellarge-boss", keys);
    Assert.DoesNotContain("itemcount-breastwheellarge-ringshroud", keys);
    Assert.DoesNotContain("diagramdesc-furnace-kiln", keys);
    Assert.DoesNotContain("diagramdesc-item-castingotmold", keys);
    Assert.Contains("itemcount-flywheel-boss", keys);
    Assert.Contains("diagramdesc-furnace-cupola", keys);
    Assert.Contains(keys, k => k.StartsWith("block-pipe-"));
    Assert.DoesNotContain(
      "iiex:item-slidebar-iron",
      Text($"config/metalnames/{code}.json")
    );
    Assert.Contains(
      "material-cruciblesteel",
      File.ReadAllText(
        Path.Combine(stage.Root, "assets", "game", "lang", code + ".json")
      )
    );
  }

  [Fact]
  public void An_item_count_key_is_settled_by_the_codes_it_matches() {
    const string file = "assets/iiex/lang/en.json";
    string root = TrimmedStage.Copy();
    try {
      string path = Path.Combine(root, file);
      var json = JObject.Parse(File.ReadAllText(path));
      json["itemcount-flywheellarge-*"] = "{0}";
      json["itemcount-flywheel-*"] = "{0}";
      File.WriteAllText(path, json.ToString());
      TrimmedStage.Trim(root, null);
      var left = JObject.Parse(File.ReadAllText(path));
      Assert.Null(left["itemcount-flywheellarge-*"]);
      Assert.NotNull(left["itemcount-flywheel-*"]);
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  [Theory]
  [InlineData("*")]
  [InlineData("all")]
  public void The_release_override_keeps_everything(string release) {
    string root = TrimmedStage.Copy();
    try {
      Dictionary<string, long> before = Sizes(root);
      string output = TrimmedStage.Trim(root, release);
      Assert.Contains("left out 0 files and 0 lang lines", output);
      Assert.Equal(before, Sizes(root));
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  [Fact]
  public void A_file_whose_variants_cannot_be_listed_stays_whole() {
    const string file = "assets/iiex/blocktypes/pipe/pressurevalve.json";
    string root = TrimmedStage.Copy();
    try {
      string path = Path.Combine(root, file);
      var json = JObject.Parse(File.ReadAllText(path));
      json["allowedVariants"] = new JArray("*");
      File.WriteAllText(path, json.ToString());
      string before = File.ReadAllText(path);
      string output = TrimmedStage.Trim(root, null);
      Assert.Equal(before, File.ReadAllText(path));
      Assert.Contains(
        "iiex/blocktypes/pipe/pressurevalve.json (its variants cannot be listed, "
          + "stays whole)",
        output
      );
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  [Fact]
  public void A_mod_that_declares_no_domain_is_trimmed_under_its_mod_id() {
    string root = Directory.CreateTempSubdirectory("packtrim").FullName;
    try {
      var mod = new PersistedAssemblyBuilder(
        new AssemblyName("nodomain"),
        typeof(object).Assembly
      );
      mod.DefineDynamicModule("nodomain");
      mod.SetCustomAttribute(
        new CustomAttributeBuilder(
          typeof(ExShipsAttribute).GetConstructor([typeof(string)])!,
          ["alpha"],
          [typeof(ExShipsAttribute).GetProperty("Order")!],
          [new[] { "alpha", "later" }]
        )
      );
      mod.SetCustomAttribute(
        new CustomAttributeBuilder(
          typeof(ExReleaseAssetsAttribute).GetConstructors()[0],
          ["later", new[] { "config/held.json" }]
        )
      );
      string dll = Path.Combine(root, "nodomain.dll");
      mod.Save(dll);
      string config = Path.Combine(root, "assets", "nodomain", "config");
      Directory.CreateDirectory(config);
      File.WriteAllText(Path.Combine(config, "held.json"), "{}");
      File.WriteAllText(Path.Combine(config, "kept.json"), "{}");
      File.WriteAllText(
        Path.Combine(root, "modinfo.json"),
        "{\"modid\": \"nodomain\"}"
      );
      TrimmedStage.Trim(root, null, dll);
      Assert.False(File.Exists(Path.Combine(config, "held.json")));
      Assert.True(File.Exists(Path.Combine(config, "kept.json")));
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  private static Dictionary<string, long> Sizes(string root) =>
    Directory
      .EnumerateFiles(root, "*", SearchOption.AllDirectories)
      .ToDictionary(f => f, f => new FileInfo(f).Length);
}

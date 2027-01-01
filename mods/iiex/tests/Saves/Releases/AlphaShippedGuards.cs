using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ExpandedLib.Bills;
using ExpandedLib.Catalogues;
using ExpandedLib.Checks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Machining;
using IronIndustryExpanded.Structures.BeddingFloor;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The iiex alpha as shipped: one world loaded with the declared release in force, and the
/// marks of <see cref="IiexReleases"/> read against it. Fails when a withheld code is registered, when
/// a shipped recipe, construction bill, handbook link, play setup or printed line names a code the world lacks, or
/// when a mark matches nothing.</summary>
[Collection(ItemViewsCollection.Name)]
public class AlphaShippedGuards {
  private const string Domain = "iiex";

  private static readonly string[] RecipeFolders =
  [
    "recipes/grid/",
    "recipes/smithing/",
    "recipes/clayforming/",
  ];

  /// <summary>Play setups that name a withheld code, each with the order that removes the finding. The
  /// finding of a setup listed here stays until the order lands; the list holds nothing else.</summary>
  private static readonly Dictionary<string, string> Known = new() {
    ["play-kiln"] = "runs with EXLIB_RELEASE=all: the kiln is later",
    ["play-kiln-foundry"] = "plays the kiln: runs with EXLIB_RELEASE=all",
  };

  private sealed record Shipped(
    HashSet<string> Registered,
    HashSet<string> Items,
    HashSet<string> Printing,
    List<(string Code, string Line)> Lines,
    string[] UnbuiltKinds,
    HashSet<string> VanillaNamed,
    List<(string Domain, string Code, JObject Json)> Defs,
    List<(string File, JToken Content)> Recipes,
    List<(string File, JToken Content)> Blocktypes,
    HashSet<string> Taken,
    List<(string Id, string[] Codes)> Jobs
  );

  /// <summary>The codes the alpha withholds, as the release list names them, without the domain; kept apart
  /// from <see cref="IiexReleases.LaterCodes"/> so dropping a mark there is seen.</summary>
  private static string[] Withheld =>
    File.ReadAllLines(
      Path.Combine(
        RepoPaths.Mod(Domain),
        "tests",
        "Saves",
        "Releases",
        "later-codes.txt"
      )
    );

  private static readonly Regex CodeToken = new(@"[a-z0-9]+:[a-z0-9_./-]+");

  private static readonly Lazy<Shipped> World = new(Load);

  private static Shipped Load() {
    using var world = new TestWorld();
    try {
      world.LoadAsShipped([RepoPaths.Mod(Domain)]);
      HashSet<string> registered =
      [
        .. world
          .World.Blocks.Where(b => b is { Id: not 0 } && b.Code != null)
          .Select(b => b.Code.ToString()),
        .. world
          .World.Items.Where(i => i?.Code != null)
          .Select(i => i.Code.ToString()),
      ];
      HashSet<string> items =
      [
        .. world
          .World.Items.Where(i => i?.Code != null)
          .Select(i => i.Code.ToString()),
      ];
      AddShippedRecipes(world);
      ProcessText text = ProcessText.Shared;
      HashSet<string> taken = [];
      Alpha(() => {
        text.Build(world.World);
        taken = AlphaUses.Taken(world);
      });
      Assert.NotEmpty(text.Edges);
      var words = new ProcessWords(
        (key, _) => key,
        code => code,
        stack => stack.Collectible.Code.ToString()
      );
      HashSet<string> printing =
      [
        .. world
          .World.Items.Where(i =>
            i?.Code != null && text.Lines(new ItemStack(i), words).Count > 0
          )
          .Select(i => i.Code.ToString()),
      ];
      var spelled = new ProcessWords(
        (key, args) => key + "(" + string.Join("|", args) + ")",
        code => code,
        stack => stack.Collectible.Code.ToString()
      );
      List<(string, string)> lines =
      [
        .. world
          .World.Items.Cast<CollectibleObject>()
          .Concat(world.World.Blocks.Where(b => b is { Id: not 0 }))
          .Where(c => c?.Code != null)
          .SelectMany(c =>
            text.Lines(new ItemStack(c), spelled)
              .Select(l => (c.Code.ToString(), l))
          ),
      ];
      HashSet<string> built =
      [
        .. world
          .World.Blocks.Select(b => MachineKind.Of(b)?.Code)
          .OfType<string>(),
      ];
      string[] unbuilt =
      [
        .. TestKinds
          .All.Select(k => k.Code)
          .Where(c => !built.Contains(c))
          .Select(c => c[(c.IndexOf(':') + 1)..]),
      ];
      HashSet<string> vanilla =
      [
        .. text
          .Edges.SelectMany(e => new[] { e.Input, e.Output })
          .Concat(
            lines.SelectMany(l =>
              CodeToken.Matches(l.Item2).Select(m => m.Value)
            )
          )
          .Where(c =>
            c.StartsWith("game:", StringComparison.Ordinal)
            && c.IndexOfAny(['*', '{']) < 0
          ),
      ];
      List<(string, string, JObject)> defs =
      [
        .. ExDefinitions.Blocks.Select(d => (d.Domain, d.Code, d.ToJson())),
        .. ExDefinitions.Items.Select(d => (d.Domain, d.Code, d.ToJson())),
        .. FileDefs(),
      ];
      return new Shipped(
        registered,
        items,
        printing,
        lines,
        unbuilt,
        vanilla,
        defs,
        [.. RecipeFolders.SelectMany(f => Assets(world, f))],
        [.. Assets(world, "blocktypes/")],
        taken,
        [.. JobRegistry.Shared.Jobs.Select(j => (j.Id, JobCodes(j)))]
      );
    } finally {
      ItemViewsCollection.Reseed();
    }
  }

  // Fails when a bill names the crucible furnace core whether or not the release ships it (mutant:
  // CupolaBill.Crucible lists its line without searching for the block).
  [Fact]
  public void No_shipped_bill_names_a_part_the_release_lacks() {
    using var world = new TestWorld();
    try {
      world.LoadAsShipped([RepoPaths.Mod(Domain)]);
      AddShippedRecipes(world);
      world.ReceiveRecipes();
      string[] withheld = Withheld;
      var found = new SortedSet<string>();
      foreach (
        string code in Premise.NotEmpty(
          world
            .World.Collectibles.Where(c => c?.Code?.Domain == Domain)
            .Select(c => c.Code.ToString()),
          "shipped iiex collectibles"
        )
      )
        foreach (
          BillTextLine line in BillText.Lines(
            world.World,
            Bill.Expand(world.World, code, 1)
          )
        ) {
          if (line.Line is not { } part)
            continue;
          if (line.Stacks.Count == 0)
            found.Add($"{code}: line {part.Code} shows no item");
          if (
            part.Text.StartsWith(Domain + ":", StringComparison.Ordinal)
            && withheld.Any(w =>
              WildcardUtil.Match(w, part.Text[(Domain.Length + 1)..])
            )
          )
            found.Add($"{code}: station {part.Text} is withheld");
        }
      Assert.True(found.Count == 0, string.Join("\n", found));
    } finally {
      ItemViewsCollection.Reseed();
    }
  }

  // Every collectible code a job's stacks and needed tool spell out, wildcards left aside.
  private static string[] JobCodes(Job job) =>
    [
      .. job
        .Inputs.Concat(job.Outputs)
        .Concat(job.Byproducts)
        .Where(s => !s.IsMetal)
        .Select(s => s.Code)
        .Append(job.Needs.Tool ?? "")
        .Where(c => c.Length > 0 && !c.Contains('*')),
    ];

  // AddRecipes reads the job files again, which the load above read under the shipped release.
  private static void AddShippedRecipes(TestWorld world) {
    string? prior = ExReleases.Override;
    string? priorEnv = ExReleases.Env;
    ExReleases.Override = null;
    ExReleases.Env = null;
    try {
      ExDefinitions.RecordDrops();
      CraftWalkGuards.AddRecipes(world);
    } finally {
      ExDefinitions.ClearRecipeDrops();
      ExReleases.Override = prior;
      ExReleases.Env = priorEnv;
    }
  }

  // The block and item defs of iiex's asset files, which no provider registers.
  private static IEnumerable<(string, string, JObject)> FileDefs() {
    HashSet<AssetLocation> registered =
    [
      .. ExDefinitions.Blocks.Select(d => d.Location),
      .. ExDefinitions.Items.Select(d => d.Location),
    ];
    List<IExDef> files =
    [
      .. DefinitionGoldens
        .Collect(Domain, typeof(IronIndustryExpandedModSystem).Assembly)
        .Where(d => !registered.Contains(d.Location)),
    ];
    return files
      .OfType<ExBlockDef>()
      .Select(d => (d.Domain, d.Code, d.ToJson()))
      .Concat(
        files.OfType<ExItemDef>().Select(d => (d.Domain, d.Code, d.ToJson()))
      );
  }

  private static IEnumerable<(string, JToken)> Assets(
    TestWorld world,
    string folder
  ) =>
    world
      .Api.Assets.GetMany<JToken>(world.Api.Logger, folder)
      .Where(a => a.Key.Domain == Domain)
      .Select(a => (a.Key.ToString(), a.Value));

  /// <summary>Every <c>iiex:</c> code named under a recipe's output and ingredients, or a construction's
  /// requirement <c>code</c> and step <c>tool</c>, each <c>{key}</c> placeholder read as <c>*</c>.</summary>
  internal static IEnumerable<string> NamedCodes(JToken content) =>
    content
      .SelectTokens("$..*")
      .OfType<JValue>()
      .Where(v =>
        v.Value is string
        && v.Parent is JProperty { Name: "code" or "tool" or "output" }
      )
      .Select(v => Regex.Replace((string)v.Value!, @"\{[^}]*\}", "*"))
      .Where(c => c.StartsWith(Domain + ":", StringComparison.Ordinal));

  /// <summary>The codes in <paramref name="codes"/> that no member of <paramref name="registered"/>
  /// equals or, for a wildcard, matches.</summary>
  internal static IEnumerable<string> Unregistered(
    IEnumerable<string> codes,
    IReadOnlySet<string> registered
  ) =>
    codes
      .Distinct()
      .Where(c =>
        c.Contains('*')
          ? !registered.Any(r => WildcardUtil.Match(c, r))
          : !registered.Contains(c)
      );

  /// <summary>The <c>iiex:</c> codes a handbook text links with <c>handbook://</c>.</summary>
  internal static IEnumerable<string> LinkedCodes(string text) =>
    Regex
      .Matches(
        text,
        @"handbook://(?:item|block)-" + Domain + @"[-:]([a-z0-9\-_]+)"
      )
      .Select(m => Domain + ":" + m.Groups[1].Value);

  private static string[] LaterPages =>
    [
      .. typeof(IiexReleases)
        .Assembly.GetCustomAttributes<ExReleasePagesAttribute>()
        .SelectMany(a => a.Names),
    ];

  private static string Handbook =>
    Path.Combine(RepoPaths.Mod(Domain), "assets", Domain, "config", "handbook");

  private static IEnumerable<string> PlayCodes(JToken setup) =>
    setup
      .SelectTokens("$..*")
      .OfType<JValue>()
      .Where(v => v.Parent is not JProperty { Name: "lang" })
      .Select(v => v.Value as string)
      .Where(s =>
        s != null && Regex.IsMatch(s, "^" + Domain + @":[a-z0-9\-_*]+$")
      )
      .Select(s => s!);

  private static Dictionary<string, List<string>> PlayFindings() {
    string folder = Path.Combine(
      RepoPaths.Mod(Domain),
      "tests",
      "EndToEnd",
      "live",
      "setups"
    );
    var found = new Dictionary<string, List<string>>();
    foreach (string file in Directory.GetFiles(folder, "play-*.json")) {
      List<string> missing =
      [
        .. Unregistered(
          PlayCodes(JToken.Parse(File.ReadAllText(file))),
          World.Value.Registered
        ),
      ];
      foreach (string before in PacksAfter(folder, file))
        if (Known.ContainsKey(before))
          missing.Add("packs after " + before);
      if (missing.Count > 0)
        found[Path.GetFileNameWithoutExtension(file)] = missing;
    }
    return found;
  }

  /// <summary>The names of the setups a setup file packs after, directly or through other setups.</summary>
  private static IEnumerable<string> PacksAfter(string folder, string file) {
    HashSet<string> seen = [];
    Stack<string> open = new([file]);
    while (open.Count > 0) {
      string path = open.Pop();
      if (!File.Exists(path))
        continue;
      JToken after =
        JToken.Parse(File.ReadAllText(path)).SelectToken("pack.after")
        ?? new JObject();
      foreach (JProperty p in after.OfType<JProperty>()) {
        string name = p.Name.Split('/')[^1];
        if (seen.Add(name))
          open.Push(Path.Combine(folder, name + ".json"));
      }
    }
    return seen;
  }

  // Fails when a mark is dropped from IiexReleases.LaterCodes: its def registers. Also fails
  // on a line that matches no def code, which could never see a dropped mark.
  [Fact]
  public void No_withheld_code_is_registered() {
    List<string> codes =
    [
      .. World
        .Value.Defs.Where(d => d.Domain == Domain)
        .SelectMany(d => IiexReleases.CodesOf(d.Code, d.Json)),
    ];
    string[] dead =
    [
      .. Withheld.Where(w => !codes.Any(c => WildcardUtil.Match(w, c))),
    ];
    Assert.True(
      dead.Length == 0,
      "later-codes.txt lines matching no def code: " + string.Join(", ", dead)
    );
    string[] registered =
    [
      .. World
        .Value.Registered.Where(c =>
          c.StartsWith(Domain + ":", StringComparison.Ordinal)
        )
        .Where(c =>
          Withheld.Any(w => WildcardUtil.Match(w, c[(Domain.Length + 1)..]))
        ),
    ];
    Assert.True(registered.Length == 0, string.Join("\n", registered));
  }

  // Fails when a shipped recipe names a withheld code (a recipe added naming one).
  [Fact]
  public void Shipped_recipes_name_only_registered_codes() {
    string[] found =
    [
      .. World.Value.Recipes.SelectMany(r =>
        Unregistered(NamedCodes(r.Content), World.Value.Registered)
          .Select(c => $"{r.File}: {c}")
      ),
    ];
    Assert.True(found.Length == 0, string.Join("\n", found));
  }

  // Fails when a shipped block's construction names a withheld code.
  [Fact]
  public void Shipped_construction_bills_name_only_registered_codes() {
    string[] found =
    [
      .. World.Value.Blocktypes.SelectMany(b =>
        Unregistered(
            b.Content.SelectTokens(
                "$..[?(@.name == 'ExRightClickConstructable')]"
              )
              .SelectMany(NamedCodes),
            World.Value.Registered
          )
          .Select(c => $"{b.File}: {c}")
      ),
    ];
    Assert.True(found.Length == 0, string.Join("\n", found));
  }

  // Fails when a tooltip of a shipped item or block names a withheld code, or a machine kind no registered block
  // carries (mutant: registeredOnly dropped from the machining job source).
  [Fact]
  public void Shipped_tooltips_name_no_withheld_code_or_machine() {
    string[] unbuilt = World.Value.UnbuiltKinds;
    Assert.NotEmpty(unbuilt);
    Assert.Contains(
      World.Value.Lines,
      l => l.Line.Contains("exlib:processtext-action-step-turn-lathe")
    );
    string[] withheld = Withheld;
    string[] found =
    [
      .. World
        .Value.Lines.Where(l => NamesWithheld(l.Line, withheld, unbuilt))
        .Select(l => l.Code + ": " + l.Line)
        .Distinct(),
    ];
    Assert.True(found.Length == 0, string.Join("\n", found));
  }

  /// <summary>Whether a printed line names a <c>iiex:</c> code that matches a withheld mark, or a machine or action
  /// word keyed to a kind no registered block carries.</summary>
  internal static bool NamesWithheld(
    string line,
    string[] withheld,
    string[] unbuilt
  ) =>
    CodeToken
      .Matches(line)
      .Any(m =>
        (
          m.Value.StartsWith(Domain + ":", StringComparison.Ordinal)
          && withheld.Any(w =>
            WildcardUtil.Match(w, m.Value[(Domain.Length + 1)..])
          )
        )
        || unbuilt.Any(k =>
          Regex.IsMatch(
            m.Value,
            "^exlib:processtext-(action|machine)-.*" + Regex.Escape(k) + "$"
          )
        )
      );

  // Fails when the tooltip check lets pass a line naming a withheld product or ingredient or a machine kind no block carries,
  // or flags a line of registered codes (mutants: the withheld-mark clause dropped; the unbuilt-kind clause dropped).
  [Fact]
  public void The_tooltip_check_flags_a_withheld_code_and_an_unbuilt_machine() {
    string[] withheld = ["axe-cruciblesteel", "forming-planer-*"];
    string[] unbuilt = ["planer"];

    Assert.True(
      NamesWithheld(
        "exlib:processtext-action-line(a()|iiex:axe-cruciblesteel)",
        withheld,
        unbuilt
      )
    );
    Assert.True(
      NamesWithheld(
        "exlib:processtext-action-line(exlib:processtext-action-step-plane-planer()|iiex:castshaft-faced)",
        withheld,
        unbuilt
      )
    );
    Assert.False(
      NamesWithheld(
        "exlib:processtext-action-line(exlib:processtext-action-step-turn-lathe()|iiex:castshaft-faced)",
        withheld,
        unbuilt
      )
    );
  }

  private static Dictionary<string, string> GameLang(string file) {
    using JsonDocument doc = JsonDocument.Parse(
      File.ReadAllText(file),
      new JsonDocumentOptions {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
      }
    );
    return doc
      .RootElement.EnumerateObject()
      .ToDictionary(
        p =>
          p.Name.StartsWith("game:", StringComparison.Ordinal)
            ? p.Name[5..]
            : p.Name,
        p => p.Value.GetString() ?? ""
      );
  }

  // Fails when a vanilla item or block that a tooltip, a mill notice or a bill names has no word in the game's en lang, so it
  // would print as a raw code (mutant: "item-rod-iron" deleted from iiex's game en.json).
  [Fact]
  public void Vanilla_collectibles_the_lines_name_resolve_to_a_word() {
    Dictionary<string, string> lang = GameLang(
      Path.Combine(
        VsAssemblyResolver.InstallPath!,
        "assets",
        "game",
        "lang",
        "en.json"
      )
    );
    foreach (
      (string key, string text) in GameLang(
        Path.Combine(RepoPaths.Assets("game"), "lang", "en.json")
      )
    )
      lang[key] = text;
    Assert.NotEmpty(World.Value.VanillaNamed);
    string[] unnamed =
    [
      .. World
        .Value.VanillaNamed.Select(c =>
          (Code: c, Path: c[(c.IndexOf(':') + 1)..])
        )
        .Where(c =>
        {
          string kind = World.Value.Items.Contains(c.Code) ? "item-" : "block-";
          string key = kind + c.Path;
          return !lang.ContainsKey(key)
            && !lang.Keys.Any(k =>
              k.EndsWith('*')
              && key.StartsWith(k[..^1], StringComparison.Ordinal)
            );
        })
        .Select(c => c.Code)
        .Order(),
    ];
    Assert.True(unnamed.Length == 0, string.Join("\n", unnamed));
  }

  // Fails when a shipped handbook page links a code the world lacks, in any locale.
  [Fact]
  public void Shipped_handbook_pages_link_only_registered_codes() {
    string[] found =
    [
      .. new[] { "en", "ru", "uk" }.SelectMany(locale =>
        HandbookFiles
          .Texts(Domain, locale)
          .Where(p => !LaterPages.Contains(p.Key))
          .SelectMany(p =>
            Unregistered(LinkedCodes(p.Value), World.Value.Registered)
              .Select(c => $"{locale}/{p.Key}: {c}")
          )
      ),
    ];
    Assert.True(found.Length == 0, string.Join("\n", found));
  }

  // Fails when a link of a shipped handbook page, in any locale, names a page that does not ship, an item that is
  // no item of the world, or a block that is no block of it (mutant: a link retargeted to a code the world lacks).
  [Fact]
  public void Every_handbook_link_of_the_guide_resolves() {
    Shipped world = World.Value;
    HashSet<string> blocks = [.. world.Registered.Except(world.Items)];
    var pages = new Dictionary<string, string>();
    foreach (string file in Directory.GetFiles(Handbook, "*.json")) {
      if (LaterPages.Contains(Path.GetFileNameWithoutExtension(file)))
        continue;
      JObject d = JObject.Parse(File.ReadAllText(file));
      pages[(string)d["pageCode"]!] = Path.GetFileNameWithoutExtension(file);
    }

    List<string> found = [];
    foreach (string locale in new[] { "en", "ru", "uk" }) {
      IReadOnlyDictionary<string, string> texts = HandbookFiles.Texts(
        Domain,
        locale
      );
      foreach ((string code, string page) in pages)
        foreach (
          Match m in Regex.Matches(
            texts.GetValueOrDefault(page) ?? "",
            @"handbook://([a-z0-9\-_:]+)"
          )
        ) {
          string target = m.Groups[1].Value;
          bool ok =
            target.StartsWith("item-" + Domain + ":")
              ? world.Items.Contains(target["item-".Length..])
            : target.StartsWith("block-" + Domain + ":")
              ? blocks.Contains(target["block-".Length..])
            : pages.ContainsKey(target);
          if (!ok)
            found.Add($"{locale}/{code}: {target}");
        }
    }

    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when a job the game offers under the alpha names an iiex code the world lacks (mutant:
  // JobRegistry.Shipped returns every job).
  [Fact]
  public void No_shipped_job_names_a_code_the_alpha_lacks() {
    Shipped world = World.Value;
    Assert.NotEmpty(world.Jobs);
    string[] found =
    [
      .. world.Jobs.SelectMany(j =>
        Unregistered(
            j.Codes.Where(c =>
              c.StartsWith(Domain + ":", StringComparison.Ordinal)
            ),
            world.Registered
          )
          .Select(c => j.Id + ": " + c)
      ),
    ];
    Assert.True(found.Length == 0, string.Join("\n", found));
  }

  // Fails when LinkedCodes reads a link into another domain as an iiex code, or Unregistered
  // passes a code the world lacks.
  [Fact]
  public void A_handbook_link_to_an_unregistered_code_is_found() {
    string[] linked =
    [
      .. LinkedCodes(
        "<a href=\"handbook://item-iiex-rod-iron\">x</a> handbook://block-game-soil handbook://block-iiex:forming-lathe-n"
      ),
    ];
    Assert.Equal(["iiex:rod-iron", "iiex:forming-lathe-n"], linked);
    Assert.Equal(
      ["iiex:rod-iron", "iiex:forming-lathe-n"],
      Unregistered(linked, new HashSet<string> { "iiex:bolt" })
    );
  }

  // Fails when a mark of IiexReleases.LaterCodes names a code no def has, or a later page no file.
  [Fact]
  public void Every_mark_matches_something() {
    List<string> codes =
    [
      .. World
        .Value.Defs.Where(d => d.Domain == Domain)
        .SelectMany(d => IiexReleases.CodesOf(d.Code, d.Json)),
    ];
    string[] loose =
    [
      .. IiexReleases.LaterCodes.Where(w =>
        !codes.Any(c => WildcardUtil.Match(w, c))
      ),
    ];
    string[] pages =
    [
      .. LaterPages.Where(p =>
        !File.Exists(Path.Combine(Handbook, p + ".json"))
      ),
    ];
    Assert.True(
      loose.Length == 0,
      "marks matching no def: " + string.Join(", ", loose)
    );
    Assert.True(
      pages.Length == 0,
      "pages with no descriptor: " + string.Join(", ", pages)
    );
  }

  // Fails when an ExReleaseAssets mark of the iiex assembly names a file or a lang key the mod does
  // not have.
  [Fact]
  public void Every_asset_mark_names_a_file_or_a_lang_key() {
    string[] keys =
    [
      .. JObject
        .Parse(
          File.ReadAllText(
            Path.Combine(RepoPaths.Assets(Domain), "lang", "en.json")
          )
        )
        .Properties()
        .Select(p => "lang/" + p.Name[(p.Name.IndexOf(':') + 1)..]),
    ];
    string[] loose =
    [
      .. typeof(IiexReleases)
        .Assembly.GetCustomAttributes<ExReleaseAssetsAttribute>()
        .SelectMany(a => a.Paths)
        .Where(p =>
          p.StartsWith("lang/", StringComparison.Ordinal)
            ? !keys.Any(k => k == p || WildcardUtil.Match(p, k))
            : !File.Exists(
              Path.Combine(RepoPaths.Mod(Domain), "assets", Domain, p)
            )
        ),
    ];
    Assert.True(
      loose.Length == 0,
      "asset marks naming nothing: " + string.Join(", ", loose)
    );
  }

  // Fails when the crucible steel work item patch applies in the alpha.
  [Fact]
  public void The_crucible_steel_work_item_is_not_registered() =>
    Assert.DoesNotContain(
      "game:workitem-cruciblesteel",
      World.Value.Registered
    );

  // Fails when a slag path block is withheld again, or its grid recipe stops shipping or names slag or
  // gravel that the world lacks.
  [Fact]
  public void The_slag_paths_register_with_their_recipe() {
    string[] blocks =
    [
      "iiex:slag-path-free",
      "iiex:slag-pathslab-free",
      "iiex:slag-pathstairs-up-north-free",
    ];
    foreach (string block in blocks)
      Assert.Contains(block, World.Value.Registered);
    Assert.Contains("iiex:slag", World.Value.Registered);
    (string File, JToken Content) recipe = Assert.Single(
      World.Value.Recipes,
      r =>
        r.File.EndsWith("recipes/grid/slagpath.json", StringComparison.Ordinal)
    );
    string[] named = [.. NamedCodes(recipe.Content)];
    foreach (string block in blocks)
      Assert.Contains(block, named);
    Assert.Empty(Unregistered(named, World.Value.Registered));
  }

  // Fails when a play setup other than the Known ones names a code the world lacks, or a known
  // one no longer does.
  [Fact]
  public void Play_setups_name_only_registered_codes() {
    Dictionary<string, List<string>> found = PlayFindings();
    string[] unknown =
    [
      .. found
        .Where(f => !Known.ContainsKey(f.Key))
        .Select(f => $"{f.Key}: {string.Join(", ", f.Value)}"),
    ];
    string[] stale = [.. Known.Keys.Where(k => !found.ContainsKey(k))];
    Assert.True(unknown.Length == 0, string.Join("\n", unknown));
    Assert.True(
      stale.Length == 0,
      "known but clean: " + string.Join(", ", stale)
    );
  }

  // Fails when a registered iiex item prints none of the process lines and has no itemdesc key matching its code in
  // a locale.
  [Fact]
  public void Every_registered_item_prints_a_line_or_has_a_description_in_every_locale() {
    string lang = Path.Combine(RepoPaths.Assets(Domain), "lang");
    string[] bare =
    [
      .. World
        .Value.Items.Where(c =>
          c.StartsWith(Domain + ":", StringComparison.Ordinal)
          && !World.Value.Printing.Contains(c)
        )
        .Select(c => c[(Domain.Length + 1)..]),
    ];
    List<string> found = [];
    foreach (string file in Directory.GetFiles(lang, "*.json")) {
      string[] keys =
      [
        .. JObject
          .Parse(File.ReadAllText(file))
          .Properties()
          .Select(p => p.Name.Split(':')[^1])
          .Where(k => k.StartsWith("itemdesc-", StringComparison.Ordinal))
          .Select(k => k["itemdesc-".Length..]),
      ];
      found.AddRange(
        bare.Where(c => !keys.Any(k => WildcardUtil.Match(k, c)))
          .Select(c => $"{Path.GetFileName(file)}: {c}")
      );
    }
    Assert.True(
      found.Count == 0,
      found.Count
        + " item(s) with neither a process line nor a description:\n"
        + string.Join("\n", found)
    );
  }

  // Fails when the alpha registers a code that nothing in it takes and no group of AlphaUses.Ends names (mutant: the
  // firebox mark dropped from IiexReleases.LaterCodes), or when an ends line matches no such code.
  [Fact]
  public void Every_registered_code_has_a_use_or_is_an_end() {
    string[] untaken =
    [
      .. World
        .Value.Registered.Where(c =>
          c.StartsWith(Domain + ":", StringComparison.Ordinal)
          && !World.Value.Taken.Contains(c)
        )
        .Select(c => c[(Domain.Length + 1)..])
        .Order(),
    ];
    string[] ends = [.. AlphaUses.Ends.SelectMany(e => e.Codes)];
    string[] orphans =
    [
      .. untaken.Where(c => !ends.Any(e => WildcardUtil.Match(e, c))),
    ];
    string[] stale =
    [
      .. ends.Where(e => !untaken.Any(c => WildcardUtil.Match(e, c))),
    ];
    Assert.True(
      orphans.Length == 0,
      "nothing in the alpha takes: " + string.Join(", ", orphans)
    );
    Assert.True(
      stale.Length == 0,
      "ends that something takes, or no code has: " + string.Join(", ", stale)
    );
  }

  /// <summary>The codes a world of the alpha asks for or lists that no recipe makes, as wildcards, each with the
  /// reason it stays; the withheld ones are not listed here.</summary>
  private static readonly Dictionary<string, string> KeptUnmade = new() {
    ["game:workitem-cruciblesteel"] =
      "the crucible steel it is worked from is later",
    ["iiex:castanvil-*"] = "a cast anvil with a face plate fitted by hand",
  };

  // Fails when IiexChecks exempts from Obtainability a code that is neither withheld nor in KeptUnmade (mutant: the
  // iiex:helvefaces exemption put back), or when a line of KeptUnmade matches no exemption.
  [Fact]
  public void An_unmade_code_the_alpha_does_not_withhold_is_kept_by_name() {
    IiexChecks.Declare(Domain);
    var list = (System.Collections.IEnumerable)
      typeof(ExlibChecks)
        .GetField("_exemptions", BindingFlags.NonPublic | BindingFlags.Static)!
        .GetValue(null)!;
    string[] unmade =
    [
      .. list.Cast<object>()
        .Where(e =>
          (string)Read(e, "Domain") == Domain
          && (string)Read(e, "Rule") == "Obtainability"
        )
        .SelectMany(e => (string[])Read(e, "Codes"))
        .Where(c => !Withheld.Any(w => WildcardUtil.Match($"{Domain}:{w}", c))),
    ];

    Assert.Empty(
      unmade.Where(c => !KeptUnmade.Keys.Any(k => WildcardUtil.Match(k, c)))
    );
    Assert.Empty(
      KeptUnmade.Keys.Where(k => !unmade.Any(c => WildcardUtil.Match(k, c)))
    );

    static object Read(object row, string name) =>
      row.GetType().GetProperty(name)!.GetValue(row)!;
  }

  private static void UnderAlpha(Action act) {
    _ = World.Value;
    Alpha(act);
  }

  private static void Alpha(Action act) {
    string? prior = ExReleases.Override;
    ExReleases.Override = "alpha";
    try {
      act();
    } finally {
      ExReleases.Override = prior;
    }
  }

  // Fails when the bedding floor lays flint or peat with the kiln charge withheld (mutant: IsFlint drops the withheld
  // check, or the storable fuel branch lets peat through).
  [Theory]
  [InlineData("game:flint")]
  [InlineData("game:peatbrick")]
  public void The_alpha_bedding_floor_refuses_flint_and_peat(string code) {
    UnderAlpha(() => {
      var rig = new BeddingFloorRig();
      var held = new DummySlot(new ItemStack(rig.World.RegisterItem(code), 8));

      Assert.Equal(LayResult.NotBedding, rig.Be.TryLay(held, wholeStack: true));
      Assert.False(rig.Be.CanLay(held));

      Assert.Equal(8, held.StackSize);
      Assert.True(rig.Be.Bed.IsEmpty);
    });
  }

  // Fails when the alpha floor refuses coal-type fuel (mutant: IsStorable drops the withheld-kiln fuel branch), lays
  // it as kiln fuel, or does not dig it back as itself: 40 coke lays as a lump layer and the same 40 come back.
  [Theory]
  [InlineData("game:coke")]
  [InlineData("game:charcoal")]
  [InlineData("game:ore-bituminouscoal")]
  [InlineData("game:ore-anthracite")]
  [InlineData("game:ore-lignite")]
  public void The_alpha_bedding_floor_stores_coal_type_fuel_as_its_own_layer(
    string code
  ) {
    UnderAlpha(() => {
      var rig = new BeddingFloorRig();
      var held = new DummySlot(new ItemStack(rig.Stock(code), 40));

      Assert.Equal(LayResult.Laid, rig.Be.TryLay(held, wholeStack: true));

      Assert.Equal(BedKind.Lumps, rig.Be.Bed.Kind);
      Assert.Equal(BedRole.Lump, Assert.Single(rig.Be.Bed.Layers).Role);
      ItemStack back = rig.Be.TryTakeBack()!;
      Assert.Equal(code, back.Collectible.Code.ToString());
      Assert.Equal(40, back.StackSize);
      Assert.True(rig.Be.Bed.IsEmpty);
    });
  }

  // Fails when a charging box cannot fill from a coke layer on the alpha floor: 20 coke laid, the box takes 12.
  [Fact]
  public void A_box_fills_from_coke_laid_on_the_alpha_floor() {
    UnderAlpha(() => {
      var rig = new BeddingFloorRig();
      rig.Lay(rig.Stock("game:coke"), 20);
      BeddingFloorRig.Hands hands = rig.Player(null);
      ItemStack box = new(rig.World.RegisterItem("iiex:chargingbox"));
      hands.Held.Itemstack = box;

      rig.Click(0, 0, hands.Player);

      Assert.Empty(hands.Errors);
      ItemStack load = ItemChargingBox.LoadOf(rig.World.World, box)!;
      Assert.Equal("game:coke", load.Collectible.Code.ToString());
      Assert.Equal(12, load.StackSize);
      Assert.Equal(8, rig.Be.Bed.Total);
    });
  }

  // Fails when the alpha floor mixes fuel into a bed of ore, or ore onto stored fuel: the lump bed refuses both.
  [Fact]
  public void The_alpha_floor_keeps_stored_fuel_apart_from_ore_and_burden() {
    UnderAlpha(() => {
      var rig = new BeddingFloorRig();
      rig.Lay(rig.Ore, 10);
      var coke = new DummySlot(new ItemStack(rig.Stock("game:coke"), 5));
      Assert.Equal(LayResult.Kind, rig.Be.TryLay(coke));
      Assert.Equal(5, coke.StackSize);

      var other = new BeddingFloorRig();
      other.Lay(other.Stock("game:coke"), 5);
      var ore = new DummySlot(new ItemStack(other.Ore, 5));
      Assert.Equal(LayResult.Kind, other.Be.TryLay(ore));
    });
  }

  // Fails when a bed saved with kiln layers does not load whole in the alpha, shows a fault, or cannot be taken
  // back layer by layer to empty.
  [Fact]
  public void A_saved_kiln_bed_loads_shows_and_empties_in_the_alpha() {
    var rig = new BeddingFloorRig();
    rig.Lay(rig.Ore, 100);
    rig.Lay(rig.World.RegisterItem("game:ore-bituminouscoal"), 5);
    rig.Lay(rig.World.RegisterItem("game:flint"), 5);
    BedRole[] saved = [.. rig.Be.Bed.Layers.Select(l => l.Role)];
    Assert.Equal(BedKind.Kiln, rig.Be.Bed.Kind);
    Assert.Contains(BedRole.KilnFuel, saved);
    var tree = new TreeAttribute();
    rig.Be.ToTreeAttributes(tree);

    UnderAlpha(() => {
      rig.Be.FromTreeAttributes(tree, rig.World.World);

      Assert.Equal(BedKind.Kiln, rig.Be.Bed.Kind);
      Assert.Equal(saved, rig.Be.Bed.Layers.Select(l => l.Role));
      var info = new StringBuilder();
      rig.Be.GetBlockInfo(rig.Player(null).Player, info);
      Assert.NotEmpty(info.ToString());
      Assert.False(rig.Be.TryDig(new Vec3d(64.5, 111, 64.5)));

      for (int taken = 0; !rig.Be.Bed.IsEmpty; taken++) {
        Assert.True(taken < 50, "the bed does not empty");
        Assert.NotNull(rig.Be.TryTakeBack());
      }
    });
  }
}

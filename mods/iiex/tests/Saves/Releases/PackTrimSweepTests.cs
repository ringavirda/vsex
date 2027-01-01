using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Assets;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>What the loaded game reads of iiex, held against the built assets the pack's trim tool
/// leaves: everything the shipped release reads stands, what only a later release reads is
/// gone.</summary>
[Collection(ItemViewsCollection.Name)]
public partial class PackTrimSweepTests(TrimmedStage stage)
  : IClassFixture<TrimmedStage> {
  private const string Domain = "iiex";

  private static readonly (string Folder, string Extension)[] Named =
  [
    ("shapes", ".json"),
    ("textures", ".png"),
    ("sounds", ".ogg"),
    ("layouts", ".json"),
  ];

  private sealed record Loaded(
    Dictionary<string, List<string>> Shipped,
    Dictionary<string, List<string>> Later,
    HashSet<string> Recipes,
    HashSet<string> Marked,
    HashSet<string> Jobs,
    HashSet<string> ShippedTypes,
    HashSet<string> LaterTypes,
    HashSet<string> RecipeNames
  );

  private static string Full => TrimmedStage.Built;

  private static readonly Lazy<Loaded> Game = new(Load);

  private static Loaded Load() {
    var shipped = new Dictionary<string, List<string>>();
    var all = new Dictionary<string, List<string>>();
    var recipes = new HashSet<string>(StringComparer.Ordinal);
    var marked = new HashSet<string>(StringComparer.Ordinal);
    var jobs = new HashSet<string>(StringComparer.Ordinal);
    var shippedTypes = new HashSet<string>(StringComparer.Ordinal);
    var laterTypes = new HashSet<string>(StringComparer.Ordinal);
    var recipeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string? prior = ExReleases.Override;
    string? priorEnv = ExReleases.Env;
    try {
      using (var world = new TestWorld()) {
        world.LoadAsShipped([RepoPaths.Mod(Domain)]);
        Read(world, shipped, shippedTypes);
        ExReleases.Override = null;
        ExReleases.Env = null;
        ExDefinitions.RecordDrops();
        CraftWalkGuards.AddRecipes(world);
        jobs.UnionWith(JobRegistry.Shared.Jobs.Select(j => j.Id));
        recipes.UnionWith(
          world
            .Api.Assets.GetMany<JToken>(world.Api.Logger, "recipes/")
            .Where(a => a.Key.Domain == Domain)
            .Select(a => Domain + "/" + a.Key.Path)
        );
        recipeNames.UnionWith(
          world
            .Api.Assets.GetMany<JToken>(world.Api.Logger, "recipes/grid/")
            .Where(a => a.Key.Domain == Domain)
            .SelectMany(a => a.Value.SelectTokens("$..name"))
            .Where(n => n.Type == JTokenType.String)
            .Select(n => Domain + ":" + Bare((string)n!))
        );
        marked.UnionWith(
          ExReleases
            .WithheldPages()
            .Concat(ExReleases.WithheldAssets())
            .Select(l => l.Domain + "/" + l.Path)
        );
      }
      using (var world = new TestWorld()) {
        ExReleases.Override = "all";
        world.LoadAsGame([RepoPaths.Mod(Domain)]);
        Read(world, all, laterTypes);
      }
    } finally {
      ExReleases.Override = prior;
      ExReleases.Env = priorEnv;
      ExDefinitions.ClearRecipeDrops();
      ItemViewsCollection.Reseed();
    }
    laterTypes.ExceptWith(shippedTypes);
    return new Loaded(
      shipped,
      all.Where(p => !shipped.ContainsKey(p.Key))
        .ToDictionary(p => p.Key, p => p.Value),
      recipes,
      marked,
      jobs,
      shippedTypes,
      laterTypes,
      recipeNames
    );
  }

  // By code, every string the loaded collectible reads assets through; into `types` the names of
  // the classes it runs.
  private static void Read(
    TestWorld world,
    Dictionary<string, List<string>> into,
    HashSet<string> types
  ) {
    foreach (
      CollectibleObject c in world
        .World.Items.Cast<CollectibleObject>()
        .Concat(world.World.Blocks.Where(b => b is { Id: not 0 }))
        .Where(c => c?.Code?.Domain == Domain)
    ) {
      var found = new List<string>();
      if (c.Attributes?.Token is JToken attributes)
        found.AddRange(Strings(attributes));
      CompositeShape? shape = c switch {
        Block b => b.Shape,
        Item i => i.Shape,
        _ => null,
      };
      if (shape?.Base != null)
        found.Add("shapes/" + shape.Base.Path);
      IEnumerable<KeyValuePair<string, CompositeTexture>> textures = c switch {
        Block b => b.Textures ?? new TextureDictionary(),
        Item i => i.Textures ?? [],
        _ => [],
      };
      foreach (var (_, texture) in textures)
        if (texture.Base != null)
          found.Add("textures/" + texture.Base.Path);
      into[c.Code.ToString()] = found;
      types.Add(c.GetType().Name);
      types.UnionWith(
        (c.CollectibleBehaviors ?? []).Select(b => b.GetType().Name)
      );
      if (c is not Block block)
        continue;
      types.UnionWith(
        (block.BlockBehaviors ?? []).Select(b => b.GetType().Name)
      );
      types.UnionWith(
        (block.BlockEntityBehaviors ?? [])
          .Select(b => b.Name)
          .Append(block.EntityClass)
          .OfType<string>()
          .Select(n => n[(n.LastIndexOf('.') + 1)..])
      );
    }
  }

  private static IEnumerable<string> Strings(JToken token) =>
    token
      .SelectTokens("$..*")
      .Prepend(token)
      .SelectMany(t =>
        t switch {
          JValue { Value: string s } => [s],
          JProperty p => [p.Name],
          _ => Enumerable.Empty<string>(),
        }
      );

  private static IEnumerable<string> FileStrings(string file) =>
    file.EndsWith(".json", StringComparison.Ordinal)
      ? Strings(JToken.Parse(File.ReadAllText(Path.Combine(Full, file))))
      : [];

  private static readonly Lazy<string[]> Tree = new(() =>
    [
      .. Directory
        .EnumerateFiles(Full, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(Full, f).Replace('\\', '/')),
    ]
  );

  // The named files of the full tree that a string means, as paths below assets/.
  private static IEnumerable<string> Files(string value) {
    int colon = value.IndexOf(':');
    string domain = colon < 0 ? Domain : value[..colon];
    string path = Regex.Replace(value[(colon + 1)..], @"\{[^}]*\}", "*");
    if (path.Length == 0 || path == "*" || path.EndsWith('/'))
      yield break;
    foreach (var (folder, extension) in Named) {
      string bare = path.StartsWith(folder + "/", StringComparison.Ordinal)
        ? path[(folder.Length + 1)..]
        : path;
      if (bare.EndsWith(extension, StringComparison.Ordinal))
        bare = bare[..^extension.Length];
      string wanted = $"{domain}/{folder}/{bare}{extension}";
      foreach (string file in Tree.Value)
        if (
          file == wanted
          || wanted.Contains('*') && WildcardUtil.Match(wanted, file)
        )
          yield return file;
    }
  }

  private static HashSet<string> Reach(IEnumerable<string> roots) {
    var seen = new HashSet<string>(StringComparer.Ordinal);
    var asked = new HashSet<string>(StringComparer.Ordinal);
    var open = new Stack<string>(roots);
    while (open.Count > 0) {
      string value = open.Pop();
      if (!asked.Add(value))
        continue;
      foreach (string file in Files(value))
        if (seen.Add(file))
          foreach (string s in FileStrings(file))
            open.Push(s);
    }
    return seen;
  }

  private static bool NamesCode(string pattern, IEnumerable<string> codes) =>
    codes.Any(c =>
      pattern == c || pattern.Contains('*') && WildcardUtil.Match(pattern, c)
    );

  // Whether a data file names a withheld code and no shipped one.
  private static bool Withheld(string file) {
    var named = FileStrings(file)
      .Where(s => s.StartsWith(Domain + ":", StringComparison.Ordinal))
      .Select(s => Regex.Replace(s, @"\{[^}]*\}", "*"))
      .ToList();
    return named.Any(n => NamesCode(n, Game.Value.Later.Keys))
      && !named.Any(n => NamesCode(n, Game.Value.Shipped.Keys));
  }

  // A job file the loaded shipped world did not accept, or one whose machine only withheld files
  // declare.
  private static bool Refused(string file) {
    if (!file.StartsWith($"{Domain}/config/jobs/", StringComparison.Ordinal))
      return false;
    var job = JObject.Parse(File.ReadAllText(Path.Combine(Full, file)));
    if (!Game.Value.Jobs.Contains((string)job["id"]!))
      return true;
    var declaring = Tree
      .Value.Where(f =>
        f.StartsWith($"{Domain}/config/jobmachines/", StringComparison.Ordinal)
        && (string?)
          JObject.Parse(File.ReadAllText(Path.Combine(Full, f)))["machine"]
          == (string?)job["machine"]
      )
      .ToList();
    return declaring.Count > 0 && declaring.All(f => Marked(f) || Withheld(f));
  }

  // A handbook text goes with the page descriptor of its name.
  private static bool Marked(string file) =>
    Game.Value.Marked.Contains(file)
    || file.StartsWith($"{Domain}/handbook/", StringComparison.Ordinal)
      && Game.Value.Marked.Contains(
        $"{Domain}/config/handbook/{Path.GetFileNameWithoutExtension(file)}.json"
      );

  // The data files of the full tree the shipped release reads.
  private static readonly Lazy<string[]> ShippedData = new(() =>
    [
      .. Tree.Value.Where(f =>
      {
        string[] p = f.Split('/');
        if (
          p[1]
            is not (
              "config"
              or "handbook"
              or "patches"
              or "surfaces"
              or "worldgen"
              or "recipes"
            )
          || p[2].StartsWith("metalnames", StringComparison.Ordinal)
          || Marked(f)
        )
          return false;
        if (p[1] == "config" && p[2] == "jobs")
          return !Refused(f);
        if (Withheld(f))
          return false;
        return p[1] != "recipes" || Game.Value.Recipes.Contains(f);
      }),
    ]
  );

  private static IEnumerable<string> ShippedStrings() =>
    Game
      .Value.Shipped.Values.SelectMany(v => v)
      .Concat(
        ShippedData.Value.SelectMany(f =>
          f.StartsWith(
            $"{Domain}/config/craftsequences/",
            StringComparison.Ordinal
          )
            ? SequenceStrings(f)
            : FileStrings(f)
        )
      );

  // The sequences the shipped world keeps: those of the recipes it loaded.
  private static IEnumerable<string> SequenceStrings(string file) =>
    JObject.Parse(File.ReadAllText(Path.Combine(Full, file)))["sequences"]!
      .Where(s => Game.Value.RecipeNames.Contains((string)s["recipe"]!))
      .SelectMany(Strings);

  private bool Stands(string file) =>
    File.Exists(Path.Combine(stage.Root, "assets", file));

  [Fact]
  public void Every_file_the_shipped_release_reads_stands() {
    HashSet<string> reads = Reach(ShippedStrings());
    Premise.NotEmpty(reads, "files the shipped release reads");

    var missing = reads
      .Concat(ShippedData.Value)
      .Where(f => !Stands(f))
      .Order()
      .ToList();

    Assert.True(missing.Count == 0, string.Join("\n", missing));
  }

  [Fact]
  public void What_only_a_later_release_reads_is_gone_or_printed() {
    HashSet<string> later = Reach(Game.Value.Later.Values.SelectMany(v => v));
    later.ExceptWith(Reach(ShippedStrings()));
    later.UnionWith(Tree.Value.Where(Marked));
    later.UnionWith(Tree.Value.Where(Refused));
    later.UnionWith(
      Tree.Value.Where(f =>
        (
          f.Split('/')[1] == "recipes"
          || f.StartsWith(
            $"{Domain}/config/jobmachines/",
            StringComparison.Ordinal
          )
        ) && Withheld(f)
      )
    );
    Premise.NotEmpty(later, "files only a later release reads");

    var left = later
      .Where(f => Stands(f) && !stage.Output.Contains("kept, in doubt: " + f))
      .Order()
      .ToList();

    Assert.True(left.Count == 0, string.Join("\n", left));
  }

  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void The_lang_keys_follow_the_release(string code) {
    string file = $"{Domain}/lang/{code}.json";
    var full = JObject
      .Parse(File.ReadAllText(Path.Combine(Full, file)))
      .Properties()
      .Select(p => p.Name)
      .ToList();
    var left = JObject
      .Parse(File.ReadAllText(Path.Combine(stage.Root, "assets", file)))
      .Properties()
      .Select(p => p.Name)
      .ToHashSet();
    var read = ShippedStrings()
      .Select(s => s.StartsWith(Domain + ":") ? s[(Domain.Length + 1)..] : s)
      .ToHashSet();
    var name = new Regex(
      @"^(?:(?:block|item)(?:desc|info|help)?|itemcount)-(.+)$"
    );
    bool Of(string key, IEnumerable<string> codes) =>
      name.Match(key) is { Success: true } m
        && NamesCode(Domain + ":" + m.Groups[1].Value, codes)
      || key.StartsWith("diagramdesc-", StringComparison.Ordinal)
        && NamesCode(
          Domain + ":diagram-" + key["diagramdesc-".Length..],
          codes
        );

    var missing = full.Where(k =>
        !left.Contains(k)
        && (Of(k, Game.Value.Shipped.Keys) || read.Contains(k))
      )
      .ToList();
    var extra = full.Where(k =>
        left.Contains(k)
        && Of(k, Game.Value.Later.Keys)
        && !Of(k, Game.Value.Shipped.Keys)
      )
      .ToList();

    Assert.True(missing.Count == 0, "missing:\n" + string.Join("\n", missing));
    Assert.True(extra.Count == 0, "left in:\n" + string.Join("\n", extra));
  }

  // A type declared outside any other.
  [GeneratedRegex(
    @"^(?:(?:public|internal|sealed|static|abstract|partial|readonly) )*(?:class|record struct|record|struct|enum|interface) (\w+)",
    RegexOptions.Multiline
  )]
  private static partial Regex Declared();

  [GeneratedRegex(@"IEx\w+Def(?:Provider|Decorator)|IExDefinitionContributor")]
  private static partial Regex Builder();

  // The game finds these without a mention in the code.
  [GeneratedRegex(@":\s*ModSystem\b|\[Harmony")]
  private static partial Regex Found();

  [GeneratedRegex(@"\bIiexLang\s*\.\s*(\w+)")]
  private static partial Regex Constant();

  // The strings of the sources the shipped release runs, and of the rest. A file is later when each of
  // its types is registered for later content alone or is named only by later files.
  private static readonly Lazy<(
    HashSet<string> Shipped,
    HashSet<string> Later
  )> Code = new(() => {
    Loaded game = Game.Value;
    var code = new[]
    {
      Path.Combine(RepoPaths.Mod(Domain), "src"),
      Path.Combine(RepoPaths.Root, "lib", "src", "ExpandedLib"),
      Path.Combine(RepoPaths.Root, "lib", "src", "ExpandedLib.Industry"),
    }
      .SelectMany(d =>
        Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories)
      )
      .Where(f =>
        !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")
      )
      .ToDictionary(
        f => f,
        f => Regex.Replace(File.ReadAllText(f), "//.*", "")
      );
    var types = code.ToDictionary(
      f => f.Key,
      f =>
        Declared().Matches(f.Value).Select(m => m.Groups[1].Value).ToHashSet()
    );
    // What a definition alone states reaches the game in the loaded collectibles.
    foreach (var (file, text) in code)
      if (
        Builder().IsMatch(text)
        && !types[file].Overlaps(game.ShippedTypes)
        && !types[file].Overlaps(game.LaterTypes)
      )
        code.Remove(file);
    var words = code.ToDictionary(
      f => f.Key,
      f => Regex.Matches(f.Value, @"\w+").Select(m => m.Value).ToHashSet()
    );
    var later = code.Where(f => !Found().IsMatch(f.Value))
      .SelectMany(f => types[f.Key])
      .Except(game.ShippedTypes)
      .Where(t =>
        game.LaterTypes.Contains(t)
        || code.Keys.Any(f => !types[f].Contains(t) && words[f].Contains(t))
      )
      .ToHashSet();
    bool Runs(string file) =>
      types[file].Count == 0 || !types[file].IsSubsetOf(later);
    // A shipped file may ask whether something is of a later type without running that type.
    bool Uses(string file, string type) =>
      words[file].Contains(type)
      && !types[file].Contains(type)
      && (
        !game.LaterTypes.Contains(type)
        || Regex.IsMatch(code[file], $@"(?::\s*|\bnew ){type}\b|\b{type}\s*\.")
      );
    List<string> running;
    do
      running = [.. code.Keys.Where(Runs)];
    while (later.RemoveWhere(t => running.Any(f => Uses(f, t))) > 0);

    Dictionary<string, string> constants = typeof(IiexLang)
      .GetFields()
      .Where(f => f.IsLiteral)
      .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);
    HashSet<string> Read(IEnumerable<string> files) =>
      [
        .. files.SelectMany(f =>
          SourceLiterals
            .In(f, code[f])
            .Select(l => l.Value)
            .Concat(
              Constant()
                .Matches(code[f])
                .Select(m => constants.GetValueOrDefault(m.Groups[1].Value))
                .OfType<string>()
            )
            .SelectMany(v => new[] { Bare(v), Refusal(v) })
            // A library's own heads never complete a key of the mod.
            .Where(v => f.StartsWith(RepoPaths.Mod(Domain)) || !v.EndsWith('-'))
        ),
      ];
    return (Read(running), Read(code.Keys.Except(running)));
  });

  private static string Bare(string key) => key[(key.IndexOf(':') + 1)..];

  // A refusal's key as its code alone, the way the code that refuses states it.
  private static string Refusal(string key) =>
    Regex.Replace(Bare(key), "^(?:ingameerror-|placefailure-)?iiex-", "");

  // Whether code with these strings reads a lang key: states it whole, or completes it from a head, or
  // from a stem of its own or of a shipped code and a tail.
  private static bool ReadsKey(HashSet<string> code, string key) {
    string part = Refusal(key);
    if (code.Contains(Bare(key)) || code.Contains(part))
      return true;
    for (int i = part.IndexOf('-'); i > 0; i = part.IndexOf('-', i + 1)) {
      string stem = part[..i];
      if (
        code.Contains(stem + "-")
        || code.Contains(part[i..])
          && (
            code.Contains(stem)
            || Game.Value.Shipped.Keys.Any(c =>
              c == Domain + ":" + stem
              || c.StartsWith(
                Domain + ":" + stem + "-",
                StringComparison.Ordinal
              )
            )
          )
      )
        return true;
    }
    return false;
  }

  // Shipped code reads these only where IiexReleases.ShipsBoilers holds.
  private static readonly string[] BoilerLines = ["flue-boilers"];

  // Fails when a key shipped code reads is marked for a later release, one that only later code
  // reads is not, or a key of BoilerLines ships or is read by no shipped code.
  [Fact]
  public void The_lang_keys_follow_the_code_that_reads_them() {
    string file = $"{Domain}/lang/en.json";
    string[] Keys(string root) =>
      [
        .. JObject
          .Parse(File.ReadAllText(Path.Combine(root, file)))
          .Properties()
          .Select(p => p.Name),
      ];
    string[] left = Keys(Path.Combine(stage.Root, "assets"));
    HashSet<string> data = [.. ShippedStrings().Select(Bare)];
    // These end in a code or a material and follow it, whatever code completes them.
    var name = new Regex(
      "^(?:(?:block|item)(?:desc)?|itemcount|diagramdesc|rcc-ingredient|metal)-"
    );
    bool Shipped(string key) =>
      data.Contains(Bare(key)) || ReadsKey(Code.Value.Shipped, key);

    var withheld = Keys(Full)
      .Except(left)
      .Where(k => !name.IsMatch(Bare(k)) && Shipped(k))
      .ToList();
    Assert.Empty(BoilerLines.Except(withheld));
    var missing = withheld.Except(BoilerLines).ToList();
    var extra = left.Where(k =>
        !name.IsMatch(Bare(k)) && !Shipped(k) && ReadsKey(Code.Value.Later, k)
      )
      .ToList();

    Assert.True(missing.Count == 0, "missing:\n" + string.Join("\n", missing));
    Assert.True(extra.Count == 0, "left in:\n" + string.Join("\n", extra));
  }
}

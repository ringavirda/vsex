using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ExpandedLib.Assets;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Registries;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;

namespace ExmodTrim;

/// <summary>What <see cref="PackTrim.Apply"/> took out of a staged mod.</summary>
/// <param name="Files">Deleted files, relative to the stage.</param>
/// <param name="Cut">Block and item files rewritten without their withheld variants and craft
/// sequence files without the sequences of withheld recipes, relative to the stage.</param>
/// <param name="Lines">Removed lang entries as <c>file: key</c>.</param>
/// <param name="Kept">Files withheld content names that stay for another use.</param>
/// <param name="Unreached">Shapes, textures, sounds and layouts no string reaches, which stay;
/// relative to the stage.</param>
/// <param name="Bytes">Bytes taken out, before compression.</param>
public sealed record TrimResult(
  IReadOnlyList<string> Files,
  IReadOnlyList<string> Cut,
  IReadOnlyList<string> Lines,
  IReadOnlyList<string> Kept,
  IReadOnlyList<string> Unreached,
  long Bytes
) {
  public string Summary =>
    $"later releases: left out {Files.Count} files and {Lines.Count} lang lines, "
    + $"cut variants from {Cut.Count} files, {Bytes / 1024.0:0} KiB unpacked";
}

/// <summary>Removes from a staged mod what only the releases it does not ship use.</summary>
public static partial class PackTrim {
  // Asset folders whose files the game reads only when something names them.
  private static readonly string[] Named =
  [
    "shapes",
    "textures",
    "sounds",
    "layouts",
  ];

  [GeneratedRegex(
    @"^(?:(?:block|item)(?:desc|info|help)?|itemcount)-(.+)$"
  )]
  private static partial Regex NameKey();

  // These keys name a code or a material and go with it, whatever code completes them.
  [GeneratedRegex("^(?:diagramdesc|rcc-ingredient|metal)-")]
  private static partial Regex Follows();

  [GeneratedRegex(@"\{[^}]*\}")]
  private static partial Regex Placeholder();

  // A def states a file without its asset folder; a load at runtime states the folder.
  [GeneratedRegex(@"(?:^|:)(?:shapes|textures|sounds|layouts)/")]
  private static partial Regex Load();

  [GeneratedRegex(@"\$""([^""\n]*\{[^""\n]*)""")]
  private static partial Regex Interpolated();

  // A key named through the constants generated from the language file.
  [GeneratedRegex(@"\b(\w+Lang)\s*\.\s*(\w+)")]
  private static partial Regex Constant();

  [GeneratedRegex(
    @"IEx(?:Block|Item)Def(?:Provider|Decorator)|IExDefinitionContributor"
  )]
  private static partial Regex Provider();

  private sealed record Asset(
    string Relative,
    string Domain,
    string Folder,
    string Rest
  ) {
    public string Stem => Rest[..^Path.GetExtension(Rest).Length];
  }

  /// <summary>Deletes from <paramref name="stage"/> the asset files and lang entries that
  /// content withheld by the release <paramref name="mod"/> ships uses and nothing shipped does,
  /// takes the withheld variants out of the block and item files that code definitions wrote, and the
  /// sequences of withheld recipes out of <c>config/craftsequences</c>. In the stage's
  /// <c>NOTICE.txt</c> the lines naming a deleted file go, with the heading of a list left empty.
  /// A mod that withholds nothing is left untouched.</summary>
  /// <param name="repo">The repository root, holding the mod's asset tree.</param>
  /// <param name="stage">The folder about to be zipped, holding <c>assets/</c> and, for a mod
  /// without <c>ExDomain</c>, its <c>modinfo.json</c>.</param>
  /// <param name="mod">The mod's built assembly, with its domain and release attributes.</param>
  /// <param name="sources">Folders whose C# string literals count as uses.</param>
  /// <remarks>Empties and refills <see cref="ExDefinitions"/>.</remarks>
  /// <exception cref="InvalidDataException">A lang key to leave out shares its line.</exception>
  public static TrimResult Apply(
    string repo,
    string stage,
    Assembly mod,
    IReadOnlyList<string> sources
  ) {
    string? prior = ExReleases.Override;
    string? root = DefinitionGoldens.RepoRootOverride;
    DefinitionGoldens.RepoRootOverride = repo;
    try {
      return Trim(stage, mod, sources);
    } finally {
      ExReleases.Override = prior;
      DefinitionGoldens.RepoRootOverride = root;
    }
  }

  private static TrimResult Trim(
    string stage,
    Assembly mod,
    IReadOnlyList<string> sources
  ) {
    var shipped = new HashSet<string>(StringComparer.Ordinal);
    var withheld = new HashSet<string>(StringComparer.Ordinal);
    var shippedCodes = new HashSet<string>(StringComparer.Ordinal);
    var withheldCodes = new HashSet<string>(StringComparer.Ordinal);
    var shippedStates = new HashSet<string>(StringComparer.Ordinal);
    var withheldStates = new HashSet<string>(StringComparer.Ordinal);
    var marked = new HashSet<string>(StringComparer.Ordinal);

    string[] domains =
    [
      .. mod.GetCustomAttributes<ExDomainAttribute>().Select(a => a.Domain),
    ];
    // A mod that declares no domain is keyed under its mod id.
    if (domains.Length == 0) {
      string info = File.ReadAllText(Path.Combine(stage, "modinfo.json"));
      domains = [(string)JObject.Parse(info)["modid"]!];
    }
    // Defs are read as the tree has them, every release; withheld ones add skipVariants otherwise.
    ExReleases.Override = "*";
    List<(IExDef Def, JToken? Json)> defs = [];
    // The paths below assets/ of the files the build writes from code definitions.
    var built = new HashSet<string>(StringComparer.Ordinal);
    foreach (string domain in domains) {
      ExReleases.DeclareFrom(mod, domain);
      defs.AddRange(
        DefinitionGoldens
          .Collect(domain, mod)
          .Select(d => (d, d is ExRecipeDef ? null : (JToken?)d.ToJson()))
      );
      built.UnionWith(
        DefinitionGoldens.Cases(domain, mod).Select(c => (string)c[0])
      );
    }
    // Null leaves EXLIB_RELEASE and the mod's own declaration to decide.
    ExReleases.Override = null;
    // By a built file's path: the codes of its def that are withheld.
    var later = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
    var whole = new HashSet<string>(StringComparer.Ordinal);
    foreach (var (def, json) in defs) {
      if (json == null)
        continue;
      var mine = new HashSet<string>(StringComparer.Ordinal);
      bool any = Split(
        def,
        json,
        (shipped, shippedCodes, shippedStates),
        (withheld, mine, withheldStates)
      );
      withheldCodes.UnionWith(mine);
      string path = DefinitionGoldens.RelativePath(def);
      if (!built.Contains(path) || mine.Count == 0)
        continue;
      later[path] = mine;
      if (!any)
        whole.Add(path);
    }
    HashSet<string> recipes = ShippedRecipes(
      mod,
      defs.Select(d => d.Def)
        .Where(d => built.Contains(DefinitionGoldens.RelativePath(d))),
      shipped
    );
    foreach (AssetLocation l in ExReleases.WithheldPages())
      marked.Add(l.Domain + "/" + l.Path);
    foreach (AssetLocation l in ExReleases.WithheldAssets())
      marked.Add(l.Domain + "/" + l.Path);
    if (marked.Count == 0 && withheldCodes.Count == 0)
      return new TrimResult([], [], [], [], [], 0);

    string assets = Path.Combine(stage, "assets");
    List<Asset> files =
    [
      .. Directory
        .EnumerateFiles(assets, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(assets, f).Replace('\\', '/'))
        .Order(StringComparer.Ordinal)
        .Select(r => {
          string[] p = r.Split('/', 3);
          return p.Length == 3 ? new Asset(r, p[0], p[1], p[2]) : null;
        })
        .OfType<Asset>(),
    ];
    Dictionary<string, List<string>> strings = files.ToDictionary(
      f => f.Relative,
      f => StringsOf(Path.Combine(assets, f.Relative))
    );

    bool Marked(Asset f) => marked.Contains(f.Domain + "/" + f.Folder + "/" + f.Rest);

    // A handbook source or a surface goes with the descriptor or shape of the same name.
    Asset? Partner(Asset f) =>
      f.Folder switch {
        "handbook" => files.FirstOrDefault(o =>
          o.Domain == f.Domain
          && o.Folder == "config"
          && o.Stem == "handbook/" + f.Stem[(f.Stem.IndexOf('/') + 1)..]
        ),
        "surfaces" => files.FirstOrDefault(o =>
          o.Domain == f.Domain && o.Folder == "shapes" && o.Stem == f.Stem
        ),
        _ => null,
      };

    var data = new List<Asset>();
    var named = new List<Asset>();
    var dropped = new HashSet<Asset>();
    var early = new List<Asset>();
    var jobs = new List<Asset>();
    foreach (Asset f in files) {
      if (Table(f) || Partner(f) != null)
        continue;
      // The metals catalogue is read before the game drops the marked files, so the codes it
      // generates are known to the recipe filter only while the file is there.
      if (
        f.Folder == "config"
        && f.Rest.StartsWith("metals/", StringComparison.Ordinal)
      )
        (Marked(f) ? early : data).Add(f);
      else if (
        Marked(f)
        || whole.Contains(f.Relative)
        || f.Folder == "recipes"
          && built.Contains(f.Relative)
          && !recipes.Contains(f.Relative)
      )
        dropped.Add(f);
      else if (Job(f))
        jobs.Add(f);
      else if (Named.Contains(f.Folder))
        named.Add(f);
      else if (
        f.Folder is not ("blocktypes" or "itemtypes")
        && NamesOnly(strings[f.Relative], domains, shippedCodes, withheldCodes)
      )
        dropped.Add(f);
      else
        data.Add(f);
    }
    // A machine that only dropped files declare takes its jobs with it.
    HashSet<string> gone = Machines(assets, dropped.Where(MachineFile));
    gone.ExceptWith(Machines(assets, data.Where(MachineFile)));
    foreach (Asset f in jobs)
      if (Refused(Path.Combine(assets, f.Relative), f.Domain, gone))
        dropped.Add(f);
      else
        data.Add(f);
    // A built file's own text also names what its withheld variants use.
    foreach (Asset f in dropped.Concat(early))
      if (!built.Contains(f.Relative))
        withheld.UnionWith(strings[f.Relative]);
    var sequences = new Dictionary<Asset, JObject>();
    foreach (Asset f in data.Where(Sequences)) {
      var root = JObject.Parse(File.ReadAllText(Path.Combine(assets, f.Relative)));
      var late = (root["sequences"] ?? new JArray())
        .Where(s =>
          ExDefinitions.DroppedRecipeNames.Contains((string?)s["recipe"] ?? "")
        )
        .ToList();
      if (late.Count == 0)
        continue;
      foreach (JToken sequence in late) {
        Collect(sequence, withheld);
        sequence.Remove();
      }
      var rest = new HashSet<string>(StringComparer.Ordinal);
      Collect(root, rest);
      strings[f.Relative] = [.. rest];
      sequences[f] = root;
    }
    foreach (Asset f in data)
      if (!built.Contains(f.Relative))
        shipped.UnionWith(strings[f.Relative]);

    // A def provider's or decorator's literals build defs; only a load among them is a use.
    var literals = new Dictionary<string, string>(StringComparer.Ordinal);
    Dictionary<string, string> constants = LangConstants(mod);
    foreach (string source in sources)
      foreach (
        string file in Directory.EnumerateFiles(
          source,
          "*.cs",
          SearchOption.AllDirectories
        )
      ) {
        if (
          Path.GetRelativePath(source, file)
            .Split(Path.DirectorySeparatorChar)
            .Any(p => p is "bin" or "obj")
        )
          continue;
        string code = File.ReadAllText(file);
        bool provider = Provider().IsMatch(code);
        string from = Path.GetRelativePath(source, file).Replace('\\', '/');
        foreach (SourceLiteral l in SourceLiterals.In(file, code))
          foreach (string value in Values(l))
            if (!provider || Load().IsMatch(value))
              literals.TryAdd(value, from);
        if (provider)
          continue;
        foreach (Match m in Constant().Matches(code))
          if (
            constants.TryGetValue(
              m.Groups[1].Value + "." + m.Groups[2].Value,
              out string? key
            )
          )
            literals.TryAdd(key, from);
      }

    var index = new Index(named);
    // A path with a part left open keeps no file that is named after withheld content alone.
    HashSet<string> shippedNames = Names(shippedCodes);
    HashSet<string> withheldNames = Names(withheldCodes);
    bool Open(string path) => path.Contains('*') || path.EndsWith('/');
    bool Theirs(Asset f) {
      string[] names =
      [
        Plain(f.Stem[(f.Stem.LastIndexOf('/') + 1)..]),
        Plain(f.Stem),
      ];
      return names.Any(withheldNames.Contains)
        && !names.Any(shippedNames.Contains);
    }
    var paths = literals.Keys.Where(l => l.Contains('/')).ToList();
    HashSet<Asset> used = index.Reach(
      shipped
        .Concat(paths.Where(l => !Open(l)))
        .Concat(
          paths
            .Where(Open)
            .SelectMany(index.Matching)
            .Where(f => !Theirs(f))
            .Select(f => f.Domain + ":" + f.Folder + "/" + f.Rest)
        ),
      strings
    );
    HashSet<Asset> byData = index.Reach(shipped, strings);
    HashSet<Asset> reached = index.Reach(withheld, strings);
    // A filling's -right and cope twins are drawn only where the filling is.
    bool Gone(Asset f) =>
      dropped.Contains(f) || reached.Contains(f) && !used.Contains(f);
    foreach (Asset twin in named.Where(f => !used.Contains(f)))
      if (Filling(twin, files) is { } filling && Gone(filling))
        reached.UnionWith(
          index.Reach(
            [twin.Domain + ":" + twin.Folder + "/" + twin.Rest],
            strings
          )
        );
    // A file nothing reaches stays in the zip, so what it names stays with it.
    var orphans = named.Where(f => !used.Contains(f) && !reached.Contains(f))
      .ToList();
    bool Later(Asset f) {
      string name = f.Stem[(f.Stem.LastIndexOf('/') + 1)..];
      return withheldStates.Contains(name) && !shippedStates.Contains(name);
    }
    dropped.UnionWith(orphans.Where(Later));
    orphans.RemoveAll(Later);
    var held = new Dictionary<Asset, string>();
    foreach (Asset orphan in orphans)
      foreach (Asset f in index.Reach(strings[orphan.Relative], strings))
        if (reached.Contains(f) && !used.Contains(f))
          held.TryAdd(f, orphan.Relative);
    foreach (Asset f in reached)
      if (!used.Contains(f) && !held.ContainsKey(f))
        dropped.Add(f);
    var byCode = literals
      .Where(l => l.Key.Contains('/'))
      .OrderBy(l => l.Key, StringComparer.Ordinal)
      .Select(l => (Literal: l, Files: index.Reach([l.Key], strings)))
      .ToList();
    List<string> kept =
    [
      .. reached
        .Where(f => used.Contains(f) && !byData.Contains(f))
        .Select(f => {
          var by = byCode
            .First(c => c.Files.Contains(f) && used.Contains(f))
            .Literal;
          return $"{f.Relative} (\"{by.Key}\" in {by.Value})";
        })
        .Concat(held.Select(h => $"{h.Key.Relative} (named by {h.Value})"))
        .Concat(
          early.Select(f => $"{f.Relative} (read before the release drop)")
        )
        .Order(StringComparer.Ordinal),
    ];
    foreach (Asset f in files)
      if (Partner(f) is { } other && (dropped.Contains(other) || Marked(f)))
        dropped.Add(f);

    long bytes = 0;
    foreach (Asset f in dropped) {
      string path = Path.Combine(assets, f.Relative);
      bytes += new FileInfo(path).Length;
      File.Delete(path);
    }
    Unlist(
      Path.Combine(stage, "NOTICE.txt"),
      [.. dropped.Select(f => "/assets/" + f.Relative)]
    );

    var unreached = orphans.Select(f => "assets/" + f.Relative).ToList();

    var cut = new List<string>();
    foreach (Asset f in data) {
      if (
        f.Folder is not ("blocktypes" or "itemtypes")
        || !later.TryGetValue(f.Relative, out HashSet<string>? mine)
      )
        continue;
      string path = Path.Combine(assets, f.Relative);
      JObject? trimmed = Cut(
        JObject.Parse(File.ReadAllText(path)),
        f.Domain,
        mine,
        out string? doubt
      );
      if (doubt != null)
        kept.Add($"{f.Relative} ({doubt}, stays whole)");
      if (trimmed == null)
        continue;
      long before = new FileInfo(path).Length;
      File.WriteAllText(path, trimmed.ToString());
      bytes += before - new FileInfo(path).Length;
      cut.Add("assets/" + f.Relative);
    }

    foreach (var (f, root) in sequences) {
      string path = Path.Combine(assets, f.Relative);
      long before = new FileInfo(path).Length;
      File.WriteAllText(path, root.ToString());
      bytes += before - new FileInfo(path).Length;
      cut.Add("assets/" + f.Relative);
    }

    var lines = new List<string>();
    var stringLiterals = literals.Keys.ToHashSet(StringComparer.Ordinal);
    string[] heads =
    [
      .. stringLiterals.Where(l => l.EndsWith('-') && l.Contains(':')),
    ];
    // What a key's tail can name: a code without its domain, or a variant state.
    shippedStates.UnionWith(shippedCodes.Select(Unqualified));
    withheldStates.UnionWith(withheldCodes.Select(Unqualified));
    foreach (Asset f in files.Where(f => Table(f) && f.Rest.EndsWith(".json"))) {
      string path = Path.Combine(assets, f.Relative);
      // A key in another domain's table is read by that domain.
      bool own = domains.Contains(f.Domain);
      string[] late =
      [
        .. marked
          .Where(m => m.StartsWith(f.Domain + "/lang/", StringComparison.Ordinal))
          .Select(m => m[(f.Domain + "/lang/").Length..]),
      ];
      List<string> keys =
      [
        .. JObject
          .Parse(File.ReadAllText(path))
          .Properties()
          .Select(p => p.Name)
          .Where(k =>
            f.Folder == "lang" && late.Any(p => Same(p, Unqualified(k)))
            || Withheld(
              k,
              domains,
              shipped,
              withheld,
              stringLiterals,
              heads,
              shippedCodes,
              withheldCodes,
              shippedStates,
              own ? withheldStates : []
            )
          ),
      ];
      if (keys.Count == 0)
        continue;
      long before = new FileInfo(path).Length;
      RemoveKeys(path, keys);
      bytes += before - new FileInfo(path).Length;
      lines.AddRange(keys.Select(k => f.Relative + ": " + k));
    }

    return new TrimResult(
      [
        .. dropped
          .Select(f => "assets/" + f.Relative)
          .Order(StringComparer.Ordinal),
      ],
      cut,
      lines,
      kept,
      unreached,
      bytes
    );
  }

  // A list is a paragraph of repository paths, under its heading paragraph.
  private static void Unlist(string notice, string[] gone) {
    if (!File.Exists(notice))
      return;
    string text = File.ReadAllText(notice).ReplaceLineEndings("\n");
    var kept = new List<string>();
    bool cut = false;
    foreach (string paragraph in text.TrimEnd('\n').Split("\n\n")) {
      string[] lines = paragraph.Split('\n');
      string[] left =
      [
        .. lines.Where(l => !gone.Any(g => l.EndsWith(g, StringComparison.Ordinal))),
      ];
      cut |= left.Length < lines.Length;
      if (left.Length > 0)
        kept.Add(string.Join("\n", left));
      else
        kept.RemoveAt(kept.Count - 1);
    }
    if (cut)
      File.WriteAllText(notice, string.Join("\n\n", kept) + "\n");
  }

  // Adds each variant's strings, code and states to the shipped or the withheld side; returns whether
  // any variant ships.
  private static bool Split(
    IExDef def,
    JToken json,
    (
      HashSet<string> Strings,
      HashSet<string> Codes,
      HashSet<string> States
    ) shipped,
    (
      HashSet<string> Strings,
      HashSet<string> Codes,
      HashSet<string> States
    ) withheld
  ) {
    (string? release, IReadOnlyList<ExVariantRelease> variants) = def switch {
      ExBlockDef b => (b.ReleaseName, b.VariantReleases),
      ExItemDef i => (i.ReleaseName, i.VariantReleases),
      _ => (null, []),
    };
    if (def is not (ExBlockDef or ExItemDef) || json is not JObject root) {
      Collect(json, shipped.Strings);
      return true;
    }
    string domain = def.Location.Domain;
    string owner = def.Location.ToString();
    bool whole =
      release != null && ExReleases.IsWithheld(domain, release, owner);
    bool any = false;
    foreach (var (code, states, open) in Variants(root)) {
      if (Skipped(root, domain, code))
        continue;
      bool later =
        whole
        || variants.Any(v =>
          ExReleases.IsWithheld(domain, v.Release, owner)
          && v.Wildcards.Any(w => ExReleases.Matches(w, domain, code))
        );
      any |= !later;
      var side = later ? withheld : shipped;
      side.Codes.Add(domain + ":" + code);
      side.States.UnionWith(states.Values);
      JToken resolved = open ? root : Loaded(root, domain, code, states);
      Collect(resolved, side.Strings);
    }
    return any;
  }

  // The recipe files the shipped release holds, as paths below assets/; adds their strings to
  // `shipped`.
  private static HashSet<string> ShippedRecipes(
    Assembly mod,
    IEnumerable<IExDef> defs,
    HashSet<string> shipped
  ) {
    ExDefinitions.Clear();
    foreach (IExDef def in defs)
      switch (def) {
        case ExBlockDef block:
          ExDefinitions.RegisterBlock(block, mod);
          break;
        case ExItemDef item:
          ExDefinitions.RegisterItem(item, mod);
          break;
        case ExRecipeDef recipe:
          ExDefinitions.RegisterRecipe(recipe, mod);
          break;
      }
    var found = new HashSet<string>(StringComparer.Ordinal);
    foreach (
      var (location, asset) in ExDefinitions.BuildRecipeAssets(
        new ExDefinitionOrigin()
      )
    ) {
      found.Add(location.Domain + "/" + location.Path);
      Collect(JToken.Parse(Encoding.UTF8.GetString(asset.Data)), shipped);
    }
    return found;
  }

  private static bool Skipped(JObject root, string domain, string code) =>
    root["skipVariants"] is JArray skip
    && skip.Any(w => ExReleases.Matches((string)w!, domain, code));

  // A variant as the game loads it, less the lists that only say which variants there are.
  private static JObject Loaded(
    JObject root,
    string domain,
    string code,
    Dictionary<string, string> states
  ) {
    var resolved = (JObject)Resolve(root, domain, code, states);
    resolved.Remove("variantgroups");
    resolved.Remove("skipVariants");
    return resolved;
  }

  // The file without the group states, skip wildcards and ByType entries only its withheld codes use.
  // Null when nothing goes, or with `doubt` set when a cut would change what loads.
  private static JObject? Cut(
    JObject root,
    string domain,
    HashSet<string> withheld,
    out string? doubt
  ) {
    doubt = null;
    if (
      root["allowedVariants"] != null
      || root["variantgroups"] is JArray g
        && g.Any(x => x["states"] is not JArray || x["combine"] != null)
    ) {
      doubt = "its variants cannot be listed";
      return null;
    }
    var all = Variants(root);
    var live = all.Where(v =>
        !Skipped(root, domain, v.Code)
        && !withheld.Contains(domain + ":" + v.Code)
      )
      .ToList();
    if (live.Count == 0)
      return null;
    bool Gone(string wildcard) =>
      !live.Any(v => ExReleases.Matches(wildcard, domain, v.Code))
      && withheld.Any(c =>
        ExReleases.Matches(wildcard, domain, c[(c.IndexOf(':') + 1)..])
      );

    var copy = (JObject)root.DeepClone();
    if (copy["variantgroups"] is JArray groups)
      foreach (JToken group in groups) {
        string name = (string?)group["code"] ?? "type";
        var states = (JArray)group["states"]!;
        foreach (JToken state in states.ToList()) {
          bool Has((string, Dictionary<string, string> States, bool) v) =>
            v.States.GetValueOrDefault(name) == (string)state!;
          if (
            !live.Any(Has)
            && all.Any(v => Has(v) && withheld.Contains(domain + ":" + v.Code))
          )
            state.Remove();
        }
      }
    var left = Variants(copy);
    if (copy["skipVariants"] is JArray skips) {
      foreach (JToken skip in skips.ToList())
        if (
          !left.Any(v => ExReleases.Matches((string)skip!, domain, v.Code))
        )
          skip.Remove();
      if (skips.Count == 0)
        copy.Remove("skipVariants");
    }
    foreach (
      JProperty byType in copy.Descendants()
        .OfType<JProperty>()
        .Where(p =>
          p.Name.EndsWith("ByType", StringComparison.OrdinalIgnoreCase)
          && p.Value is JObject
        )
        .ToList()
    ) {
      var map = (JObject)byType.Value;
      var gone = map.Properties().Where(p => Gone(p.Name)).ToList();
      foreach (JProperty entry in gone)
        entry.Remove();
      if (gone.Count > 0 && !map.HasValues)
        byType.Remove();
    }
    if (JToken.DeepEquals(root, copy))
      return null;

    var after = Variants(copy)
      .Where(v => !Skipped(copy, domain, v.Code))
      .ToDictionary(v => v.Code, v => v.States);
    bool same =
      after.Keys.All(c =>
        all.Any(v => v.Code == c) && !Skipped(root, domain, c)
      )
      && live.All(v =>
        after.TryGetValue(v.Code, out var states)
        && JToken.DeepEquals(
          Loaded(root, domain, v.Code, v.States),
          Loaded(copy, domain, v.Code, states)
        )
      );
    if (same)
      return copy;
    doubt = "its shipped variants would load differently";
    return null;
  }

  // Every code of a def with its group states; a group with no listed states is `*` and open.
  private static List<(
    string Code,
    Dictionary<string, string> States,
    bool Open
  )> Variants(JObject root) {
    List<(string, Dictionary<string, string>, bool)> all =
    [
      ((string)root["code"]!, [], false),
    ];
    if (root["variantgroups"] is JArray groups)
      foreach (JToken group in groups) {
        bool open = group["states"] is not JArray;
        string[] states = open
          ? ["*"]
          : [.. ((JArray)group["states"]!).Select(s => (string)s!)];
        string name = (string?)group["code"] ?? "type";
        all =
        [
          .. all.SelectMany(c =>
            states.Select(s =>
              (
                c.Item1 + "-" + s,
                new Dictionary<string, string>(c.Item2) { [name] = s },
                c.Item3 || open
              )
            )
          ),
        ];
      }
    return all;
  }

  // The def as one variant reads it: each ByType property narrowed to its first match, each
  // {group} by the variant's state. A plain property beside its ByType stays.
  private static JToken Resolve(
    JToken token,
    string domain,
    string code,
    Dictionary<string, string> states
  ) {
    switch (token) {
      case JObject o:
        var copy = new JObject();
        foreach (JProperty p in o.Properties()) {
          if (
            p.Name.EndsWith("ByType", StringComparison.OrdinalIgnoreCase)
            && p.Value is JObject byType
          ) {
            JProperty? match = byType
              .Properties()
              .FirstOrDefault(m => ExReleases.Matches(m.Name, domain, code));
            if (match != null)
              copy[p.Name] = Resolve(match.Value, domain, code, states);
          } else {
            copy[p.Name] = Resolve(p.Value, domain, code, states);
          }
        }
        return copy;
      case JArray a:
        return new JArray(a.Select(i => Resolve(i, domain, code, states)));
      case JValue { Value: string s }:
        foreach (var (name, state) in states)
          s = s.Replace("{" + name + "}", state);
        return new JValue(s);
      default:
        return token.DeepClone();
    }
  }

  // An interpolated string's head stands for every path under it; read the whole string instead,
  // each hole as `*`.
  private static IEnumerable<string> Values(SourceLiteral literal) {
    Match whole = Interpolated().Match(literal.Source);
    if (
      !whole.Success
      || !literal.Value.EndsWith('/')
      || literal.Value.Count(c => c == '/') < 2
      || !whole.Groups[1].Value.StartsWith(literal.Value + "{")
    )
      return [literal.Value];
    return [Placeholder().Replace(whole.Groups[1].Value, "*")];
  }

  // The keys of the mod's generated `{Domain}Lang` classes, by class and constant.
  private static Dictionary<string, string> LangConstants(Assembly mod) =>
    mod.GetTypes()
      .Where(t => t.Name.EndsWith("Lang", StringComparison.Ordinal))
      .SelectMany(t => t.GetFields())
      .Where(f => f.IsLiteral && f.FieldType == typeof(string))
      .GroupBy(f => f.DeclaringType!.Name + "." + f.Name)
      .ToDictionary(
        g => g.Key,
        g => (string)g.First().GetRawConstantValue()!,
        StringComparer.Ordinal
      );

  // A table of names by key: a language file, or exlib's per-language metal names.
  private static bool Table(Asset f) =>
    f.Folder == "lang"
    || f.Folder == "config"
      && f.Rest.StartsWith("metalnames/", StringComparison.Ordinal);

  private static string Plain(string name) =>
    name.Replace("-", "").Replace("/", "");

  // Each code's path up to each of its hyphens and whole, without the hyphens.
  private static HashSet<string> Names(IEnumerable<string> codes) {
    var names = new HashSet<string>(StringComparer.Ordinal);
    foreach (string code in codes) {
      string name = "";
      foreach (string part in Unqualified(code).Split('-'))
        names.Add(name += part);
    }
    return names;
  }

  private static string Unqualified(string value) =>
    value[(value.IndexOf(':') + 1)..];

  private static void Collect(JToken token, HashSet<string> into) {
    if (token is JValue { Value: string s })
      into.Add(s);
    if (token is JProperty p)
      into.Add(p.Name);
    foreach (JToken child in token.Children())
      Collect(child, into);
  }

  private static List<string> StringsOf(string path) {
    if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
      return [];
    var found = new HashSet<string>(StringComparer.Ordinal);
    Collect(JToken.Parse(File.ReadAllText(path)), found);
    return [.. found];
  }

  private static bool Sequences(Asset f) =>
    f.Folder == "config"
    && f.Rest.StartsWith("craftsequences/", StringComparison.Ordinal);

  private static bool Job(Asset f) =>
    f.Folder == "config"
    && f.Rest.StartsWith("jobs/", StringComparison.Ordinal);

  private static bool MachineFile(Asset f) =>
    f.Folder == "config"
    && f.Rest.StartsWith("jobmachines/", StringComparison.Ordinal);

  private static HashSet<string> Machines(
    string assets,
    IEnumerable<Asset> files
  ) =>
    files
      .Select(f =>
        new JsonObject(
          JToken.Parse(File.ReadAllText(Path.Combine(assets, f.Relative)))
        )["machine"].AsString()
      )
      .OfType<string>()
      .ToHashSet(StringComparer.OrdinalIgnoreCase);

  // Whether the job loader leaves the job of this file out of the shipped release: a job without a
  // shipped metal or tool, or on a machine of `gone`. A file it cannot read stays.
  private static bool Refused(
    string path,
    string domain,
    HashSet<string> gone
  ) =>
    JobLoader.TryParseJob(
      new JsonObject(JToken.Parse(File.ReadAllText(path))),
      domain,
      out Job? job,
      out _
    )
    && (gone.Contains(job!.Machine) || JobRegistry.Shipped(job) == null);

  // The filling a -right or cope filling is the twin of; null for any other file.
  private static Asset? Filling(Asset twin, List<Asset> files) {
    if (twin.Folder != "shapes" || !twin.Stem.Contains("filling-"))
      return null;
    string stem = twin.Stem.Replace("-cope-filling-", "-filling-");
    if (stem.EndsWith("-right", StringComparison.Ordinal))
      stem = stem[..^"-right".Length];
    return stem == twin.Stem
      ? null
      : files.FirstOrDefault(f =>
        f.Domain == twin.Domain && f.Folder == twin.Folder && f.Stem == stem
      );
  }

  // Whether a data file names a withheld code of the mod and no shipped one.
  private static bool NamesOnly(
    List<string> strings,
    string[] domains,
    HashSet<string> shippedCodes,
    HashSet<string> withheldCodes
  ) {
    bool later = false;
    foreach (string s in strings) {
      int colon = s.IndexOf(':');
      if (colon < 0 || !domains.Contains(s[..colon]))
        continue;
      string pattern = Placeholder().Replace(s, "*");
      if (shippedCodes.Any(c => Same(pattern, c)))
        return false;
      later |= withheldCodes.Any(c => Same(pattern, c));
    }
    return later;
  }

  private static bool Same(string pattern, string code) =>
    pattern == code
    || pattern.Contains('*') && WildcardUtil.Match(pattern, code)
    || code.Contains('*') && WildcardUtil.Match(code, pattern);

  private static bool Withheld(
    string key,
    string[] domains,
    HashSet<string> shipped,
    HashSet<string> withheld,
    HashSet<string> literals,
    string[] heads,
    HashSet<string> shippedCodes,
    HashSet<string> withheldCodes,
    HashSet<string> shippedTails,
    HashSet<string> withheldTails
  ) {
    int colon = key.IndexOf(':');
    string bare = key[(colon + 1)..];
    if (NameKey().Match(bare) is { Success: true } name) {
      string code = name.Groups[1].Value;
      string[] patterns =
        colon >= 0
          ? [key[..(colon + 1)] + code]
          : [.. domains.Select(d => d + ":" + code)];
      if (patterns.Any(p => shippedCodes.Any(c => Same(p, c))))
        return false;
      if (patterns.Any(p => withheldCodes.Any(c => Same(p, c))))
        return true;
    }
    bool Uses(HashSet<string> set) =>
      set.Contains(key)
      || set.Contains(bare)
      || domains.Any(d => set.Contains(d + ":" + bare));
    if (Uses(shipped) || Uses(literals))
      return false;
    // Code completes the key from a head it states.
    if (
      !Follows().IsMatch(bare)
      && heads.Any(h =>
        key.StartsWith(h, StringComparison.Ordinal)
        || domains.Any(d =>
          (d + ":" + bare).StartsWith(h, StringComparison.Ordinal)
        )
      )
    )
      return false;
    // A reader that builds the key from a code or a variant state.
    int hyphen = bare.IndexOf('-');
    string tail = hyphen < 0 ? "" : bare[(hyphen + 1)..];
    return Uses(withheld)
      || withheldTails.Contains(tail) && !shippedTails.Contains(tail);
  }

  private static void RemoveKeys(string path, List<string> keys) {
    var gone = keys.ToHashSet(StringComparer.Ordinal);
    string text = File.ReadAllText(path);
    string cut = Regex.Replace(
      text,
      @"^[ \t]*""((?:[^""\\]|\\.)*)""[ \t]*:[ \t]*""(?:[^""\\]|\\.)*""[ \t]*,?[ \t]*\r?\n",
      m => gone.Contains(m.Groups[1].Value) ? "" : m.Value,
      RegexOptions.Multiline
    );
    cut = Regex.Replace(cut, @",(\s*\}\s*)$", "$1");
    var expected = JObject.Parse(text);
    foreach (string key in keys)
      expected.Remove(key);
    if (!JToken.DeepEquals(JObject.Parse(cut), expected))
      throw new InvalidDataException(
        $"{path}: a key to leave out is not on a line of its own"
      );
    File.WriteAllText(path, cut);
  }

  // The named files by every spelling a string may use for them.
  private sealed class Index {
    private readonly Dictionary<string, List<Asset>> _by = new(
      StringComparer.Ordinal
    );

    public Index(List<Asset> files) {
      foreach (Asset f in files)
        foreach (
          string spelling in new[]
          {
            f.Stem,
            f.Rest,
            f.Folder + "/" + f.Stem,
            f.Folder + "/" + f.Rest,
          }
        ) {
          if (!_by.TryGetValue(spelling, out var list))
            _by[spelling] = list = [];
          list.Add(f);
        }
    }

    public IEnumerable<Asset> Matching(string value) {
      string text = Placeholder().Replace(value.TrimStart('#'), "*");
      int colon = text.IndexOf(':');
      string? domain = colon < 0 ? null : text[..colon];
      string path = text[(colon + 1)..];
      // An interpolated literal's head, long enough to say which files it means.
      if (path.EndsWith('/') && path.Count(c => c == '/') > 1)
        path += "*";
      IEnumerable<Asset> found;
      if (!path.Contains('*'))
        found = _by.GetValueOrDefault(path) ?? [];
      else if (path.Contains('/'))
        found = _by.Where(p => WildcardUtil.Match(path, p.Key))
          .SelectMany(p => p.Value);
      else
        found = [];
      return domain is null or "*"
        ? found
        : found.Where(f => f.Domain == domain);
    }

    public HashSet<Asset> Reach(
      IEnumerable<string> roots,
      Dictionary<string, List<string>> strings
    ) {
      var seen = new HashSet<Asset>();
      var open = new Stack<string>(roots);
      while (open.Count > 0)
        foreach (Asset f in Matching(open.Pop()))
          if (seen.Add(f))
            foreach (string s in strings[f.Relative])
              open.Push(s);
      return seen;
    }
  }
}

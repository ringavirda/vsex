using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Assets;

/// <summary>What an asset file is, decided by where it sits under <c>assets/&lt;domain&gt;/</c>.</summary>
public enum AssetKind {
  Layout,
  Surface,
  Job,
  JobMachine,
  Catalogue,
  BlockType,
  ItemType,
  Recipe,
  Handbook,
  Lang,
  Shape,
  Texture,
  Patch,
  CompactDefinition,
  Other,
}

/// <summary>One file of a mod.</summary>
/// <param name="Kind">The file's kind.</param>
/// <param name="Domain">The first folder under <c>assets/</c>, or the mod's own id for a compact
/// definition.</param>
/// <param name="Path">Forward-slash path below the kind's folder, extension included
/// (<c>shaper/shaper.json</c> for a layout); for <see cref="AssetKind.Other"/>, below the
/// domain.</param>
/// <param name="FullPath">The file's path on disk.</param>
public sealed record AssetEntry(
  AssetKind Kind,
  string Domain,
  string Path,
  string FullPath
) {
  /// <summary>The game's <c>domain:path</c> address without the extension.</summary>
  public string Location =>
    Domain
    + ":"
    + (
      System.IO.Path.GetExtension(Path).Length > 0
        ? Path[..^System.IO.Path.GetExtension(Path).Length]
        : Path
    );
}

/// <summary>What a <see cref="AssetReference"/> points at.</summary>
public enum ReferenceKind {
  /// <summary>A <c>attributes.layout</c> address, naming a layout file.</summary>
  Layout,

  /// <summary>A block or item code in a recipe, naming a block type or item type.</summary>
  Code,

  /// <summary>A job id in a <c>job</c> or <c>jobs</c> member, naming a job or one of its
  /// aliases.</summary>
  Job,

  /// <summary>An element path in an <c>elements</c> or <c>fill.steps</c> array of a layout or
  /// surface, a <c>selectiveElements</c> or <c>ignoreElements</c> entry of a block or item type, or
  /// a clip's keyframe key in a shape. The target is <c>domain:shape#full/path</c>, without the
  /// entry's leading <c>-</c> and trailing <c>/*</c>.</summary>
  Element,
}

/// <summary>How far a reference could be followed inside the mod.</summary>
public enum Resolution {
  /// <summary>The target exists in this mod.</summary>
  Resolved,

  /// <summary>The target names a domain this mod has no assets in, or a code from another
  /// mod; not checked.</summary>
  External,

  /// <summary>The target is in this mod's domain and does not exist.</summary>
  Missing,

  /// <summary>An element of a file that has no shape to look it up in.</summary>
  Unchecked,
}

/// <summary>One reference from a file to another asset, a code, a job or a shape element.</summary>
/// <param name="From">The file holding the reference.</param>
/// <param name="Kind">What the reference points at.</param>
/// <param name="Target">The reference as written (<c>shape#element</c> for an element).</param>
/// <param name="Pointer">JSON pointer to the referring value in <paramref name="From"/>.</param>
/// <param name="Resolution">Whether the target was found.</param>
public sealed record AssetReference(
  AssetEntry From,
  ReferenceKind Kind,
  string Target,
  string Pointer,
  Resolution Resolution
);

/// <summary>A file that could not be parsed.</summary>
public sealed record AssetProblem(AssetEntry Entry, string Message);

/// <summary>
/// Every asset of one mod folder, by kind, and the references between them. The folder rules are
/// those of the asset formats: below <c>assets/&lt;domain&gt;/</c>, <c>layouts/</c>,
/// <c>surfaces/</c>, <c>config/jobs/</c>, <c>config/jobmachines/</c>, any other
/// <c>config/&lt;catalogue&gt;/</c>, <c>blocktypes/</c>, <c>itemtypes/</c>, <c>recipes/</c>,
/// <c>handbook/</c>, <c>lang/</c>, <c>shapes/</c>, <c>textures/</c> and <c>patches/</c>; and
/// <c>defs/</c> beside <c>assets/</c> for compact definitions.
/// <para>
/// A code reference matches a definition whose code equals it or is a hyphen-separated prefix of
/// it (<c>ingot</c> serves <c>ingot-copper</c>); variants are not expanded. A reference to an
/// address in a domain the mod has no assets in is <see cref="Resolution.External"/>, as is a code
/// of another domain than the mod's own that the mod defines nothing in.
/// </para>
/// </summary>
public sealed partial class AssetIndex {
  private readonly List<AssetEntry> _entries = [];
  private readonly List<AssetProblem> _problems = [];
  private readonly Dictionary<string, PositionedJson> _documents = [];
  private readonly HashSet<string> _unparsed = [];
  private readonly Dictionary<string, IReadOnlyList<AssetReference>> _from = [];
  private readonly Dictionary<string, IReadOnlyList<ShapeElement>> _elements =
  [];
  private IReadOnlyDictionary<string, string> _texts =
    new Dictionary<string, string>();
  private HashSet<string> _domains = [];
  private Dictionary<string, List<string>>? _layoutShapes;
  private List<AssetReference>? _references;

  /// <summary>The mod folder's id from its <c>modinfo.json</c>.</summary>
  public string ModId { get; }

  /// <summary>Every file, in path order.</summary>
  public IReadOnlyList<AssetEntry> Entries => _entries;

  /// <summary>Every reference found, in file order.</summary>
  public IReadOnlyList<AssetReference> References =>
    _references ??= [
      .. _entries
        .Where(e => e.Kind != AssetKind.Shape)
        .SelectMany(ReferencesFrom),
    ];

  /// <summary>JSON files that failed to parse; they hold no references.</summary>
  public IReadOnlyList<AssetProblem> Problems => _problems;

  /// <summary>Every block and item code the mod defines, as <c>domain:code</c>.</summary>
  public IReadOnlySet<string> Definitions { get; private set; } =
    new HashSet<string>();

  /// <summary>Every job id and alias the mod defines, as written.</summary>
  public IReadOnlySet<string> JobIds { get; private set; } =
    new HashSet<string>();

  private AssetIndex(string modId) {
    ModId = modId;
  }

  /// <summary>Opens the mod in <paramref name="modFolder"/> and indexes it. The folder is the
  /// mod's project folder, holding <c>modinfo.json</c> itself or in its <c>src/</c>, and
  /// <c>assets/</c> beside it.</summary>
  /// <exception cref="FileNotFoundException">The folder does not exist.</exception>
  /// <exception cref="InvalidDataException"><c>modinfo.json</c> is missing or has no
  /// <c>modid</c>.</exception>
  public static AssetIndex Open(string modFolder) =>
    Open(modFolder, new Dictionary<string, string>());

  /// <summary>Opens the mod as <see cref="Open(string)"/> does, reading the files named in
  /// <paramref name="texts"/> from there instead of from disk.</summary>
  /// <param name="modFolder">The mod's project folder.</param>
  /// <param name="texts">Full path to the text that stands for the file.</param>
  public static AssetIndex Open(
    string modFolder,
    IReadOnlyDictionary<string, string> texts
  ) {
    if (!Directory.Exists(modFolder))
      throw new FileNotFoundException($"No such mod folder: {modFolder}");
    string root = Path.GetFullPath(modFolder);
    string modinfo = Path.Combine(root, "modinfo.json");
    if (!File.Exists(modinfo))
      modinfo = Path.Combine(root, "src", "modinfo.json");
    if (!File.Exists(modinfo))
      throw new InvalidDataException($"{modFolder}: no modinfo.json found");
    string? modId = PositionedJson
      .Parse(File.ReadAllText(modinfo))
      .Root.Get("modid")
      ?.Text;
    if (string.IsNullOrEmpty(modId))
      throw new InvalidDataException($"{modinfo}: no 'modid' field");
    var index = new AssetIndex(modId) { _texts = texts };
    index.Scan(root);
    return index;
  }

  /// <summary>The files of one kind.</summary>
  public IEnumerable<AssetEntry> OfKind(AssetKind kind) =>
    _entries.Where(e => e.Kind == kind);

  /// <summary>The file of <paramref name="kind"/> at <paramref name="domain"/> and
  /// <paramref name="path"/> (extension included, forward slashes), or null.</summary>
  public AssetEntry? Find(AssetKind kind, string domain, string path) =>
    _entries.FirstOrDefault(e =>
      e.Kind == kind && e.Domain == domain && e.Path == path
    );

  /// <summary>The references that point at <paramref name="target"/>, as written.</summary>
  public IEnumerable<AssetReference> ReferencesTo(string target) =>
    References.Where(r => r.Target == target);

  /// <summary>The file at <paramref name="fullPath"/>, or null when the mod has none
  /// there.</summary>
  public AssetEntry? Entry(string fullPath) =>
    _entries.FirstOrDefault(e => e.FullPath == fullPath);

  /// <summary>The document of a JSON file, read on first use. Null when the file is not JSON,
  /// which <see cref="Problems"/> then holds, or has another extension.</summary>
  public PositionedJson? Document(AssetEntry entry) {
    if (_documents.TryGetValue(entry.FullPath, out var doc))
      return doc;
    if (
      !entry.FullPath.EndsWith(".json", StringComparison.Ordinal)
      || _unparsed.Contains(entry.FullPath)
    )
      return null;
    try {
      doc = PositionedJson.Parse(
        _texts.TryGetValue(entry.FullPath, out var text)
          ? text
          : File.ReadAllText(entry.FullPath)
      );
    } catch (FormatException e) {
      _unparsed.Add(entry.FullPath);
      _problems.Add(new AssetProblem(entry, e.Message));
      return null;
    }
    return _documents[entry.FullPath] = doc;
  }

  /// <summary>Whether <see cref="Document"/> already holds the file.</summary>
  internal bool Holds(AssetEntry entry) =>
    _documents.ContainsKey(entry.FullPath);

  /// <summary>Lets the document of a file go; <see cref="Document"/> reads it again when asked.</summary>
  internal void Release(AssetEntry entry) => _documents.Remove(entry.FullPath);

  /// <summary>The full paths of the elements of a shape; empty when the shape is not in the mod or
  /// has none.</summary>
  public IReadOnlyList<string> ElementPaths(string domain, string shapePath) =>
    Find(AssetKind.Shape, domain, shapePath + ".json") is { } entry
      ? [.. Elements(entry).Select(e => e.Path)]
      : [];

  private IReadOnlyList<ShapeElement> Elements(AssetEntry shape) {
    if (_elements.TryGetValue(shape.FullPath, out var found))
      return found;
    return _elements[shape.FullPath] = Document(shape) is { } doc
      ? ShapeElements.Of(doc)
      : [];
  }

  /// <summary>Every shape of this mod that a block type row naming
  /// <paramref name="layoutEntry"/> draws, for the world or the inventory.</summary>
  public IReadOnlyList<AssetEntry> ShapesOf(AssetEntry layoutEntry) =>
    [
      .. LayoutShapeAddresses(layoutEntry)
        .Select(a => Split(a, ModId))
        .Select(a => Find(AssetKind.Shape, a.Domain, a.Path + ".json"))
        .OfType<AssetEntry>(),
    ];

  /// <summary>The shape a surface file draws on: the one its <c>shape</c> member names, else the
  /// one of its own path. Null when this mod has neither.</summary>
  public AssetEntry? ShapeOf(AssetEntry surfaceEntry) {
    var (domain, path) = Document(surfaceEntry)?.Root.Get("shape")?.Text
      is { } named
      ? Split(named, ModId)
      : (surfaceEntry.Domain, surfaceEntry.Path[..^".json".Length]);
    return Find(AssetKind.Shape, domain, path + ".json");
  }

  private IReadOnlyList<string> LayoutShapeAddresses(AssetEntry layoutEntry) {
    _layoutShapes ??= ReadLayoutShapes();
    return _layoutShapes.TryGetValue(layoutEntry.Location, out var found)
      ? found
      : [];
  }

  // Layout location -> the shape addresses of the block type variants that name it.
  private Dictionary<string, List<string>> ReadLayoutShapes() {
    var map = new Dictionary<string, List<string>>();
    foreach (var entry in OfKind(AssetKind.BlockType)) {
      if (Document(entry) is not { } doc || doc.Root.Kind != JsonKind.Object)
        continue;
      JObject raw = JObject.Parse(doc.Text);
      if ((string?)raw["code"] is not { } code)
        continue;
      var variants = BlockItemCatalogue.TryExpand(raw, code);
      if (variants == null) {
        List<string> bases =
        [
          .. raw.Properties()
            .Where(p =>
              p.Name.StartsWith("shape", StringComparison.OrdinalIgnoreCase)
            )
            .SelectMany(p => p.Value.SelectTokens("..base"))
            .Select(t => (string)t!),
        ];
        foreach (var layout in raw.SelectTokens("..layout"))
          Add((string?)layout, bases);
        continue;
      }
      foreach (var variant in variants) {
        var attributes =
          BlockTypeResolution.ByType(raw, "attributes", variant.Code)
          as JObject;
        Add(
          (string?)attributes?["layout"],
          new[] { "shape", "shapeInventory" }
            .Select(k =>
              BlockTypeResolution.ByType(raw, k, variant.Code) as JObject
            )
            .Select(s => (string?)s?["base"])
            .OfType<string>()
            .Select(b => BlockTypeResolution.Substitute(b, variant.States))
        );
      }

      void Add(string? layout, IEnumerable<string> shapes) {
        if (layout == null)
          return;
        var (domain, path) = Split(layout, entry.Domain);
        string key = domain + ":" + path;
        if (!map.TryGetValue(key, out var list))
          map[key] = list = [];
        foreach (string shape in shapes) {
          var (d, p) = Split(shape, entry.Domain);
          if (!list.Contains(d + ":" + p))
            list.Add(d + ":" + p);
        }
      }
    }
    return map;
  }

  /// <summary>The references one file makes, a shape's clips included.</summary>
  public IReadOnlyList<AssetReference> ReferencesFrom(AssetEntry entry) {
    if (_from.TryGetValue(entry.FullPath, out var found))
      return found;
    var references = new List<AssetReference>();
    if (Document(entry) is { } doc) {
      if (entry.Kind == AssetKind.Shape)
        Clips(entry, doc, references);
      else
        Walk(entry, doc.Root, "", false, references);
    }
    return _from[entry.FullPath] = references;
  }

  private void Clips(
    AssetEntry from,
    PositionedJson doc,
    List<AssetReference> references
  ) {
    var elements = Elements(from);
    var clips = doc.Root.Get("animations")?.Items ?? [];
    for (int a = 0; a < clips.Count; a++) {
      var frames = clips[a].Get("keyframes")?.Items ?? [];
      for (int k = 0; k < frames.Count; k++)
        foreach (var m in frames[k].Get("elements")?.Members ?? []) {
          var named = elements.Where(e => e.Name == m.Key).ToList();
          references.Add(
            new(
              from,
              ReferenceKind.Element,
              from.Location + "#" + (named.Count == 1 ? named[0].Path : m.Key),
              JsonEdit.Pointer(
                $"/animations/{a}/keyframes/{k}/elements",
                m.Key
              ),
              named.Count > 0 ? Resolution.Resolved : Resolution.Missing
            )
          );
        }
    }
  }

  private void Scan(string root) {
    string assets = Path.Combine(root, "assets");
    if (Directory.Exists(assets))
      foreach (string domainDir in Directory.GetDirectories(assets).Order())
        foreach (
          string file in Directory
            .EnumerateFiles(domainDir, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
        )
          _entries.Add(Classify(Path.GetFileName(domainDir), domainDir, file));

    string defs = Path.Combine(root, "defs");
    if (Directory.Exists(defs))
      foreach (
        string file in Directory
          .EnumerateFiles(defs, "*.json", SearchOption.AllDirectories)
          .Order(StringComparer.Ordinal)
      )
        _entries.Add(
          new AssetEntry(
            AssetKind.CompactDefinition,
            ModId,
            Rel(defs, file),
            file
          )
        );

    foreach (var entry in _entries)
      if (entry.Kind != AssetKind.Shape)
        Document(entry);

    var definitions = new HashSet<string>();
    var jobIds = new HashSet<string>();
    foreach (var entry in _entries) {
      if (!_documents.TryGetValue(entry.FullPath, out var doc))
        continue;
      if (
        entry.Kind is AssetKind.BlockType or AssetKind.ItemType
        && doc.Root.Get("code")?.Text is { } code
      )
        definitions.Add(entry.Domain + ":" + code);
      if (entry.Kind == AssetKind.Job) {
        if (doc.Root.Get("id")?.Text is { } id)
          jobIds.Add(id);
        foreach (var alias in doc.Root.Get("aliases")?.Items ?? [])
          if (alias.Text is { } a)
            jobIds.Add(a);
      }
    }
    Definitions = definitions;
    JobIds = jobIds;

    _domains = _entries
      .Where(e => e.Kind != AssetKind.CompactDefinition)
      .Select(e => e.Domain)
      .ToHashSet();
  }

  private static string Rel(string root, string file) =>
    Path.GetRelativePath(root, file).Replace('\\', '/');

  private static AssetEntry Classify(
    string domain,
    string domainDir,
    string file
  ) {
    string rel = Rel(domainDir, file);
    string[] parts = rel.Split('/');
    string below(int n) => string.Join('/', parts.Skip(n));
    bool json = rel.EndsWith(".json", StringComparison.Ordinal);
    AssetKind Pick(AssetKind kind) =>
      kind switch {
        AssetKind.Texture or AssetKind.Handbook => kind,
        _ => json ? kind : AssetKind.Other,
      };
    return parts[0] switch {
      "layouts" when parts.Length > 1 => new(
        Pick(AssetKind.Layout),
        domain,
        below(1),
        file
      ),
      "surfaces" when parts.Length > 1 => new(
        Pick(AssetKind.Surface),
        domain,
        below(1),
        file
      ),
      "config" when parts.Length > 2 && parts[1] == "jobs" => new(
        Pick(AssetKind.Job),
        domain,
        below(2),
        file
      ),
      "config" when parts.Length > 2 && parts[1] == "jobmachines" => new(
        Pick(AssetKind.JobMachine),
        domain,
        below(2),
        file
      ),
      "config" when parts.Length > 2 => new(
        Pick(AssetKind.Catalogue),
        domain,
        below(2),
        file
      ),
      "blocktypes" when parts.Length > 1 => new(
        Pick(AssetKind.BlockType),
        domain,
        below(1),
        file
      ),
      "itemtypes" when parts.Length > 1 => new(
        Pick(AssetKind.ItemType),
        domain,
        below(1),
        file
      ),
      "recipes" when parts.Length > 1 => new(
        Pick(AssetKind.Recipe),
        domain,
        below(1),
        file
      ),
      "handbook" when parts.Length > 1 => new(
        Pick(AssetKind.Handbook),
        domain,
        below(1),
        file
      ),
      "lang" when parts.Length > 1 => new(
        Pick(AssetKind.Lang),
        domain,
        below(1),
        file
      ),
      "shapes" when parts.Length > 1 => new(
        Pick(AssetKind.Shape),
        domain,
        below(1),
        file
      ),
      "textures" when parts.Length > 1 => new(
        AssetKind.Texture,
        domain,
        below(1),
        file
      ),
      "patches" when parts.Length > 1 => new(
        Pick(AssetKind.Patch),
        domain,
        below(1),
        file
      ),
      _ => new(AssetKind.Other, domain, rel, file),
    };
  }

  private void Walk(
    AssetEntry from,
    PositionedValue value,
    string pointer,
    bool inAttributes,
    List<AssetReference> references
  ) {
    if (from.Kind is AssetKind.BlockType or AssetKind.ItemType)
      Selections(from, value, pointer, references);
    foreach (var m in value.Members) {
      string at = JsonEdit.Pointer(pointer, m.Key);
      bool attrs = inAttributes || m.Key.StartsWith("attributes");
      if (m.Value.Text is { } text && m.Value.Kind == JsonKind.String)
        Reference(from, m.Key, text, at, attrs, references);
      else if (m.Value.Kind == JsonKind.Array)
        for (int i = 0; i < m.Value.Items.Count; i++) {
          var item = m.Value.Items[i];
          if (item.Kind == JsonKind.String && item.Text is { } t)
            Reference(from, m.Key, t, at + "/" + i, attrs, references);
        }
      Walk(from, m.Value, at, attrs, references);
    }
    for (int i = 0; i < value.Items.Count; i++)
      Walk(from, value.Items[i], pointer + "/" + i, inAttributes, references);
  }

  private void Reference(
    AssetEntry from,
    string key,
    string text,
    string pointer,
    bool inAttributes,
    List<AssetReference> references
  ) {
    if (key == "layout" && inAttributes) {
      var (domain, path) = Split(text, ModId);
      var kind = _domains.Contains(domain)
        ? Find(AssetKind.Layout, domain, path + ".json") != null
          ? Resolution.Resolved
          : Resolution.Missing
        : Resolution.External;
      references.Add(new(from, ReferenceKind.Layout, text, pointer, kind));
    } else if (
        key == "code"
        && from.Kind == AssetKind.Recipe
        && !RecipeName().IsMatch(pointer)
      ) {
      var (domain, code) = Split(text, ModId);
      var resolution =
        !_domains.Contains(domain)
        || code.Contains('*')
        || domain != ModId && !Definitions.Any(d => d.StartsWith(domain + ":"))
          ? Resolution.External
        : Definitions.Any(d =>
          d.StartsWith(domain + ":")
          && (
            d[(domain.Length + 1)..] == code
            || code.StartsWith(d[(domain.Length + 1)..] + "-")
          )
        )
          ? Resolution.Resolved
        : Resolution.Missing;
      references.Add(new(from, ReferenceKind.Code, text, pointer, resolution));
    } else if (
        from.Kind is AssetKind.Layout or AssetKind.Surface
        && (
          key is "element" or "elements"
          || key == "steps" && pointer.Contains("/fill/steps")
        )
      ) {
      List<string> shapes = [];
      if (from.Kind == AssetKind.Surface) {
        if (ShapeOf(from) is { } shape)
          shapes.Add(shape.Location);
        else if (_documents[from.FullPath].Root.Get("shape")?.Text is { } named)
          shapes.Add(named);
      } else {
        if (_documents[from.FullPath].Root.Get("shape")?.Text is { } named)
          shapes.Add(named);
        shapes.AddRange(LayoutShapeAddresses(from));
      }
      Element(from, text, pointer, shapes, references);
    } else if (key is "job" or "jobs") {
      references.Add(
        new(
          from,
          ReferenceKind.Job,
          text,
          pointer,
          JobIds.Contains(text) ? Resolution.Resolved : Resolution.Missing
        )
      );
    }
  }

  // selectiveElements and ignoreElements are paths in the shape of the base beside them, or of any
  // base of the file when the object has none.
  private void Selections(
    AssetEntry from,
    PositionedValue value,
    string pointer,
    List<AssetReference> references
  ) {
    foreach (var m in value.Members) {
      if (m.Key is not ("selectiveElements" or "ignoreElements"))
        continue;
      List<string> shapes = [];
      if (value.Get("base")?.Text is { } own)
        shapes.Add(own);
      else
        shapes.AddRange(Bases(_documents[from.FullPath].Root, false));
      shapes =
      [
        .. shapes
          .Select(s => Split(s, from.Domain))
          .Select(s => s.Domain + ":" + s.Path)
          .Distinct(),
      ];
      for (int i = 0; i < m.Value.Items.Count; i++)
        if (m.Value.Items[i] is { Kind: JsonKind.String } item)
          Element(
            from,
            item.Text!,
            JsonEdit.Pointer(pointer, m.Key) + "/" + i,
            shapes,
            references
          );
    }
  }

  private static IEnumerable<string> Bases(PositionedValue value, bool inShape) {
    foreach (var m in value.Members) {
      bool shape =
        inShape
        || m.Key.StartsWith("shape", StringComparison.OrdinalIgnoreCase);
      if (shape && m.Key == "base" && m.Value.Text is { } text)
        yield return text;
      foreach (string found in Bases(m.Value, shape))
        yield return found;
    }
  }

  private void Element(
    AssetEntry from,
    string text,
    string pointer,
    List<string> shapes,
    List<AssetReference> references
  ) {
    string path = text.StartsWith('-') ? text[1..] : text;
    if (path.EndsWith("/*", StringComparison.Ordinal))
      path = path[..^2];
    var matches = ElementMatch(path);

    void Add(string shape, Resolution resolution) =>
      references.Add(
        new(
          from,
          ReferenceKind.Element,
          shape + "#" + path,
          pointer,
          resolution
        )
      );

    var here = shapes
      .Where(s => _domains.Contains(Split(s, ModId).Domain))
      .ToList();
    if (here.Count == 0) {
      Add(
        shapes.Count == 0 ? from.Location : shapes[0],
        shapes.Count == 0 ? Resolution.Unchecked : Resolution.External
      );
      return;
    }
    var holding = here.Where(s => {
      var (domain, shapePath) = Split(s, ModId);
      return ElementPaths(domain, shapePath).Any(matches);
    })
      .ToList();
    foreach (string shape in holding)
      Add(shape, Resolution.Resolved);
    if (holding.Count == 0)
      Add(here[0], Resolution.Missing);
  }

  /// <summary>Which element paths an element reference's path, <c>*</c> and <c>{n}</c> included,
  /// names.</summary>
  internal static Func<string, bool> ElementMatch(string path) {
    if (!path.Contains('*') && !path.Contains("{n}"))
      return p => p == path;
    var pattern = new Regex(
      "^"
        + Regex.Escape(path).Replace(@"\*", "[^/]*").Replace(@"\{n}", @"\d+")
        + "$"
    );
    return pattern.IsMatch;
  }

  private static (string Domain, string Path) Split(
    string address,
    string domain
  ) {
    int colon = address.IndexOf(':');
    return colon < 0
      ? (domain, address)
      : (address[..colon], address[(colon + 1)..]);
  }

  // The pointer of a recipe's own "code", which names no block or item.
  [GeneratedRegex(@"^(/\d+)?/code$")]
  private static partial Regex RecipeName();
}

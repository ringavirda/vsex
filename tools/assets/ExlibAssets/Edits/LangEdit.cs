using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Assets;

/// <summary>One text of one language file, changed.</summary>
/// <param name="File">The language file's full path.</param>
/// <param name="Key">The key as it was; the new key for an added one.</param>
/// <param name="Old">The text as the file had it, quotes included; null for an added
/// key.</param>
/// <param name="New">The text as the file now has it, or the new key of a renamed one; null for a
/// removed key.</param>
public sealed record LangChange(
  string File,
  string Key,
  string? Old,
  string? New
);

/// <summary>Why an edit is not made.</summary>
/// <param name="File">The file or folder the reason is about.</param>
/// <param name="Message">The reason.</param>
/// <param name="Address">Whether the request names nothing, or cannot be read, as opposed to
/// being refused.</param>
public sealed record LangRefusal(string File, string Message, bool Address);

/// <summary>A line outside the language files that a person has to judge.</summary>
/// <param name="File">The file's full path.</param>
/// <param name="Line">The 1-based line.</param>
/// <param name="Text">The line, trimmed.</param>
public sealed record LangDependent(string File, int Line, string Text);

/// <summary>What an edit of <see cref="LangEdit"/> did. With a refusal, the edit set is
/// untouched.</summary>
/// <param name="Changes">The texts changed, key by key, then file by file.</param>
/// <param name="OutOfDate">The languages whose text of a changed key was not given.</param>
/// <param name="Dependents">The lines that spell a changed key.</param>
/// <param name="Refusals">The reasons the edit was not made.</param>
public sealed record LangResult(
  IReadOnlyList<LangChange> Changes,
  IReadOnlyList<(string Code, string Key)> OutOfDate,
  IReadOnlyList<LangDependent> Dependents,
  IReadOnlyList<LangRefusal> Refusals
);

/// <summary>
/// Adds, changes, removes and renames the keys of one domain's language files in an
/// <see cref="EditSet"/>. The languages are the <c>lang/*.json</c> files, the
/// <c>worldconfig-</c> ones left out. A key is matched as the file spells it.
/// </summary>
public sealed partial class LangEdit {
  private readonly EditSet _edits;
  private readonly string _mod;
  private readonly string _domain;
  private readonly string _folder;
  private readonly SortedDictionary<string, string> _files = new(
    StringComparer.Ordinal
  );

  /// <summary>The language codes, sorted.</summary>
  public IReadOnlyCollection<string> Codes => _files.Keys;

  /// <summary>The language files of <paramref name="domain"/> of the mod in
  /// <paramref name="modFolder"/>.</summary>
  public LangEdit(EditSet edits, string modFolder, string domain) {
    _edits = edits;
    _mod = Path.GetFullPath(modFolder);
    _domain = domain;
    _folder = Path.Combine(_mod, "assets", domain, "lang");
    if (Directory.Exists(_folder))
      foreach (string file in Directory.GetFiles(_folder, "*.json")) {
        string code = Path.GetFileNameWithoutExtension(file);
        if (IsLanguage(code))
          _files[code] = file;
      }
  }

  /// <summary>The domains of <paramref name="index"/> that have a language file.</summary>
  public static IReadOnlyList<string> Domains(AssetIndex index) =>
    [
      .. index
        .OfKind(AssetKind.Lang)
        .Where(e => IsLanguage(Path.GetFileNameWithoutExtension(e.Path)))
        .Select(e => e.Domain)
        .Distinct()
        .Order(StringComparer.Ordinal),
    ];

  private static bool IsLanguage(string code) =>
    !code.StartsWith("worldconfig-", StringComparison.Ordinal);

  /// <summary>Gives each key its texts by language code. A key no file has needs a text for every
  /// language and goes after <paramref name="after"/>, else after the last key sharing the longest
  /// run of hyphen segments, else last; further new keys follow it in order.</summary>
  /// <remarks>Refused: a key given twice, a new key without a text for every language, and
  /// numbered placeholders that differ between the given texts or from the ones that
  /// stay.</remarks>
  public LangResult Set(
    IReadOnlyList<(
      string Key,
      IReadOnlyDictionary<string, string> Texts
    )> items,
    string? after = null
  ) {
    var docs = Read();
    var refusals = new List<LangRefusal>();
    var changes = new List<LangChange>();
    var outOfDate = new List<(string, string)>();
    if (after != null && !Present(docs, after).Any())
      refusals.Add(new(_folder, $"{after}: no such key to go after", true));
    foreach (var g in items.GroupBy(i => i.Key).Where(g => g.Count() > 1))
      refusals.Add(new(_folder, $"{g.Key}: repeated key", false));

    var previous = new Dictionary<string, string>();
    foreach (var (key, texts) in items) {
      if (!Known(docs, key, refusals))
        continue;
      List<string> present = [.. Present(docs, key)];
      if (present.Count == 0)
        foreach (string code in Codes.Where(c => !texts.ContainsKey(c)))
          refusals.Add(
            new(_files[code], $"{key}: a new key needs a {code} text", false)
          );
      CheckPlaceholders(docs, key, texts, present, refusals);
      if (refusals.Count > 0)
        continue;

      bool changed = false;
      foreach (string code in Codes) {
        if (!texts.TryGetValue(code, out string? text))
          continue;
        PositionedJson doc = docs[code];
        PositionedValue? old = doc.Root.Get(key);
        if (old != null && old.Text == text)
          continue;
        string pointer = JsonEdit.Pointer("", key);
        if (old != null) {
          docs[code] = JsonEdit.SetValue(doc, pointer, new JValue(text));
        } else {
          string? anchor =
            present.Count == 0 && previous.TryGetValue(code, out string? last)
              ? last
            : after != null && doc.Root.Get(after) != null ? after
            : Kin(doc, key);
          docs[code] = JsonEdit.InsertMember(
            doc,
            "",
            key,
            new JValue(text),
            anchor
          );
        }
        if (present.Count == 0)
          previous[code] = key;
        changes.Add(
          new(_files[code], key, Raw(doc, old), Raw(docs[code], key))
        );
        changed = true;
      }
      if (changed)
        outOfDate.AddRange(
          Codes.Where(c => !texts.ContainsKey(c)).Select(c => (c, key))
        );
    }
    if (refusals.Count > 0)
      return new([], [], [], refusals);
    Put(docs);
    var search = new Search(
      _mod,
      _domain,
      changes.Select(c => c.Key).Distinct()
    );
    return new(
      changes,
      outOfDate,
      Ordered([.. search.Code(), .. search.Data(), .. search.Wiki()]),
      []
    );
  }

  /// <summary>Removes the keys from every language file.</summary>
  /// <remarks>Refused: a key that a string of the mod's JSON or its handbook spells whole, and,
  /// unless <paramref name="codeSeen"/>, one that a C# literal spells whole.</remarks>
  public LangResult Remove(IReadOnlyList<string> keys, bool codeSeen) {
    var docs = Read();
    var refusals = new List<LangRefusal>();
    var changes = new List<LangChange>();
    foreach (string key in keys.Distinct()) {
      if (!Known(docs, key, refusals))
        continue;
      if (!Present(docs, key).Any()) {
        refusals.Add(new(_folder, $"{key}: no such key", true));
        continue;
      }
      foreach (string code in Present(docs, key).ToList()) {
        PositionedJson doc = docs[code];
        docs[code] = JsonEdit.RemoveMember(doc, JsonEdit.Pointer("", key));
        changes.Add(new(_files[code], key, Raw(doc, doc.Root.Get(key)), null));
      }
    }
    var search = new Search(_mod, _domain, keys);
    List<LangDependent> literals = [.. search.Code()];
    foreach (LangDependent d in search.Data())
      refusals.Add(new(d.File, $"line {d.Line}: names a key: {d.Text}", false));
    if (!codeSeen)
      foreach (LangDependent d in literals)
        refusals.Add(
          new(
            d.File,
            $"line {d.Line}: names a key (--code-seen): {d.Text}",
            false
          )
        );
    if (refusals.Count > 0)
      return new([], [], [], refusals);
    Put(docs);
    return new(
      changes,
      [],
      Ordered([.. literals, .. search.Prefixes(), .. search.Wiki()]),
      []
    );
  }

  /// <summary>Gives the key <paramref name="old"/> the name <paramref name="key"/> in every
  /// language file that has it, its text and place kept.</summary>
  /// <remarks>Refused: a <paramref name="key"/> already present, and, unless
  /// <paramref name="codeSeen"/>, an <paramref name="old"/> that a C# literal spells
  /// whole.</remarks>
  public LangResult Rename(string old, string key, bool codeSeen) {
    var docs = Read();
    var refusals = new List<LangRefusal>();
    var changes = new List<LangChange>();
    if (!Known(docs, old, refusals))
      return new([], [], [], refusals);
    if (!Present(docs, old).Any())
      return new([], [], [], [new(_folder, $"{old}: no such key", true)]);
    foreach (string code in Codes)
      if (Spellings(_domain, key).Any(s => docs[code].Root.Get(s) != null))
        refusals.Add(new(_files[code], $"{key}: already a key", false));
    var search = new Search(_mod, _domain, [old]);
    List<LangDependent> literals = [.. search.Code()];
    if (!codeSeen)
      foreach (LangDependent d in literals)
        refusals.Add(
          new(
            d.File,
            $"line {d.Line}: names {old} (--code-seen): {d.Text}",
            false
          )
        );
    if (refusals.Count > 0)
      return new([], [], [], refusals);
    foreach (string code in Present(docs, old).ToList()) {
      docs[code] = JsonEdit.RenameKey(
        docs[code],
        JsonEdit.Pointer("", old),
        key
      );
      changes.Add(new(_files[code], old, old, key));
    }
    Put(docs);
    return new(
      changes,
      [],
      Ordered([
        .. literals,
        .. search.Data(),
        .. search.Prefixes(),
        .. search.Wiki(),
      ]),
      []
    );
  }

  private Dictionary<string, PositionedJson> Read() =>
    _files.ToDictionary(f => f.Key, f => _edits.Document(f.Value));

  private void Put(Dictionary<string, PositionedJson> docs) {
    foreach (var (code, doc) in docs)
      _edits.Put(_files[code], doc);
  }

  private IEnumerable<string> Present(
    Dictionary<string, PositionedJson> docs,
    string key
  ) => Codes.Where(c => docs[c].Root.Get(key) != null);

  // Refuses a key without a domain that the files have only with one, and a key a file repeats.
  private bool Known(
    Dictionary<string, PositionedJson> docs,
    string key,
    List<LangRefusal> refusals
  ) {
    foreach (string code in Codes)
      if (docs[code].Root.Members.Count(m => m.Key == key) > 1) {
        refusals.Add(new(_files[code], $"{key}: repeated key", false));
        return false;
      }
    if (key.Contains(':') || Present(docs, key).Any())
      return true;
    foreach (string code in Codes) {
      string? full = docs[code]
        .Root.Members.Select(m => m.Key)
        .FirstOrDefault(k => k.EndsWith(":" + key, StringComparison.Ordinal));
      if (full != null) {
        refusals.Add(
          new(_files[code], $"{key}: the file spells it {full}", false)
        );
        return false;
      }
    }
    return true;
  }

  private void CheckPlaceholders(
    Dictionary<string, PositionedJson> docs,
    string key,
    IReadOnlyDictionary<string, string> texts,
    List<string> present,
    List<LangRefusal> refusals
  ) {
    var given = Codes
      .Where(texts.ContainsKey)
      .Select(c => (Code: c, Set: Placeholders(texts[c])))
      .ToList();
    var staying = present
      .Where(c => !texts.ContainsKey(c))
      .Select(c =>
        (Code: c, Set: Placeholders(docs[c].Root.Get(key)!.Text ?? ""))
      );
    if (given.Count == 0)
      return;
    var first = given[0];
    foreach (var other in given.Skip(1).Concat(staying))
      if (!first.Set.SetEquals(other.Set))
        refusals.Add(
          new(
            _files[other.Code],
            $"{key}: placeholders differ: {first.Code} has "
              + $"{Listed(first.Set)}, {other.Code} has {Listed(other.Set)}",
            false
          )
        );
  }

  // The plural forms, {p0:...}, hold each language's own words and are not compared.
  [GeneratedRegex(@"\{\d+(:[^{}]*)?\}")]
  private static partial Regex Placeholder();

  private static HashSet<string> Placeholders(string text) =>
    [.. Placeholder().Matches(text).Select(m => m.Value)];

  private static string Listed(HashSet<string> set) =>
    set.Count == 0 ? "none" : string.Join(" ", set.Order());

  private static string? Kin(PositionedJson doc, string key) {
    string[] parts = key.Split('-');
    string? found = null;
    int best = 1;
    foreach (JsonMember m in doc.Root.Members) {
      int shared = m
        .Key.Split('-')
        .Zip(parts)
        .TakeWhile(p => p.First == p.Second)
        .Count();
      if (shared >= best) {
        best = shared;
        found = m.Key;
      }
    }
    return found;
  }

  private static string? Raw(PositionedJson doc, PositionedValue? value) =>
    value == null ? null : doc.Text[value.Start..value.End];

  private static string? Raw(PositionedJson doc, string key) =>
    Raw(doc, doc.Root.Get(key));

  private static IReadOnlyList<string> Spellings(string domain, string key) =>
    !key.Contains(':') ? [key, domain + ":" + key]
    : key.StartsWith("game:", StringComparison.Ordinal) ? [key, key[5..]]
    : [key];

  private static IReadOnlyList<LangDependent> Ordered(
    IEnumerable<LangDependent> found
  ) =>
    [
      .. found
        .Distinct()
        .OrderBy(d => d.File, StringComparer.Ordinal)
        .ThenBy(d => d.Line),
    ];

  // Where the keys are spelled outside the language files.
  internal sealed partial class Search {
    private readonly string _mod;
    private readonly HashSet<string> _spellings;
    private readonly Lazy<List<SourceLiteral>> _literals;
    private readonly bool _variants;

    public Search(
      string mod,
      string domain,
      IEnumerable<string> keys,
      bool variants = false
    ) {
      _variants = variants;
      _mod = mod;
      _spellings = [.. keys.SelectMany(k => Spellings(domain, k))];
      _literals = new(() => [.. SourceLiterals.Read(mod)]);
    }

    public IEnumerable<LangDependent> Code() =>
      _literals
        .Value.Where(l => Spells(l.Value))
        .Select(l => new LangDependent(l.File, l.Line, l.Source));

    private bool Spells(string text) =>
      _spellings.Contains(text)
      || _variants
        && _spellings.Any(s =>
          text.StartsWith(s + "-", StringComparison.Ordinal)
        );

    public IEnumerable<LangDependent> Prefixes() =>
      _literals
        .Value.Where(l =>
          l.Value.EndsWith('-')
          && _spellings.Any(s =>
            s.StartsWith(l.Value, StringComparison.Ordinal)
          )
        )
        .Select(l => new LangDependent(l.File, l.Line, l.Source));

    // Strings of the mod's JSON, and words of its handbook pages.
    public IEnumerable<LangDependent> Data() {
      foreach (string folder in new[] { "assets", "defs" }) {
        string root = Path.Combine(_mod, folder);
        if (!Directory.Exists(root))
          continue;
        foreach (
          string file in Directory.EnumerateFiles(
            root,
            "*",
            SearchOption.AllDirectories
          )
        ) {
          string[] parts = Path.GetRelativePath(root, file)
            .Split(Path.DirectorySeparatorChar);
          if (parts.Contains("lang") || parts.Contains("shapes"))
            continue;
          if (file.EndsWith(".json", StringComparison.Ordinal))
            foreach (LangDependent d in Strings(file))
              yield return d;
          else if (parts.Contains("handbook"))
            foreach (LangDependent d in Words(file))
              yield return d;
        }
      }
    }

    public IEnumerable<LangDependent> Wiki() {
      for (var at = new DirectoryInfo(_mod); at != null; at = at.Parent) {
        string git = Path.Combine(at.FullName, ".git");
        if (!Directory.Exists(git) && !File.Exists(git))
          continue;
        string wiki = Path.Combine(at.FullName, "wiki", "pages");
        return Directory.Exists(wiki)
          ? Directory
            .EnumerateFiles(wiki, "*.md", SearchOption.AllDirectories)
            .SelectMany(Words)
          : [];
      }
      return [];
    }

    private IEnumerable<LangDependent> Strings(string file) {
      string text = File.ReadAllText(file);
      if (!_spellings.Any(s => text.Contains(s, StringComparison.Ordinal)))
        return [];
      PositionedJson doc;
      try {
        doc = PositionedJson.Parse(text);
      } catch (FormatException) {
        return Words(file);
      }
      var found = new List<LangDependent>();
      string[] lines = text.Split('\n');
      Walk(doc.Root);
      return found;

      void Walk(PositionedValue value) {
        if (value.Kind == JsonKind.String && Spells(value.Text!)) {
          int line = doc.LineColumn(value.Start).Line;
          found.Add(new(file, line, lines[line - 1].Trim()));
        }
        foreach (JsonMember m in value.Members)
          Walk(m.Value);
        foreach (PositionedValue item in value.Items)
          Walk(item);
      }
    }

    private IEnumerable<LangDependent> Words(string file) =>
      File.ReadLines(file)
        .Select((line, i) => new LangDependent(file, i + 1, line.Trim()))
        .Where(d =>
          Word().Matches(d.Text).Any(m => Spells(m.Value.TrimEnd('.', ':')))
        );

    [GeneratedRegex(@"[A-Za-z0-9_:*./\-]+")]
    private static partial Regex Word();
  }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ExpandedLib.Assets;

/// <summary>A line that names a target, or may.</summary>
/// <param name="File">The file's full path.</param>
/// <param name="Line">The 1-based line.</param>
/// <param name="Text">That line, trimmed.</param>
/// <param name="Certain">Whether the line is a reference; false for one a person has to
/// judge.</param>
public sealed record AssetHit(string File, int Line, string Text, bool Certain);

/// <summary>What names an asset: the mod's JSON, C#, handbook and the repository's wiki.</summary>
public static class AssetRefs {
  /// <summary>What names the element at <paramref name="path"/> of a shape.</summary>
  public static IReadOnlyList<AssetHit> ToElement(
    AssetIndex index,
    string modFolder,
    AssetEntry shape,
    string path
  ) {
    string leaf = path[(path.LastIndexOf('/') + 1)..];
    var hits = index
      .References.Concat(index.ReferencesFrom(shape))
      .Where(r => {
        if (r.Kind != ReferenceKind.Element)
          return false;
        int hash = r.Target.IndexOf('#');
        if (r.Target[..hash] != shape.Location)
          return false;
        var matches = AssetIndex.ElementMatch(r.Target[(hash + 1)..]);
        return matches(path) || r.From == shape && matches(leaf);
      })
      .Select(r => At(index, r.From, r.Pointer))
      .ToList();
    foreach (
      var config in index.Entries.Where(e =>
        e.Kind is AssetKind.Catalogue or AssetKind.JobMachine or AssetKind.Job
      )
    )
      if (index.Document(config) is { } doc)
        Strings(
          doc.Root,
          v => {
            if (v.Text == leaf)
              hits.Add(Line(config.FullPath, doc, v, false));
          }
        );
    hits.AddRange(
      SourceLiterals
        .Read(modFolder)
        .Where(l => l.Value == path || l.Value == leaf)
        .Select(l => new AssetHit(l.File, l.Line, l.Source, false))
    );
    return Ordered(hits);
  }

  /// <summary>The element references of the mod's JSON that name one of
  /// <paramref name="paths"/> of a shape; its own clips are not looked at.</summary>
  public static IReadOnlyList<AssetHit> ToElements(
    AssetIndex index,
    AssetEntry shape,
    IReadOnlyCollection<string> paths
  ) =>
    Ordered(
      index
        .References.Where(r => {
          if (r.Kind != ReferenceKind.Element)
            return false;
          int hash = r.Target.IndexOf('#');
          return r.Target[..hash] == shape.Location
            && paths.Any(AssetIndex.ElementMatch(r.Target[(hash + 1)..]));
        })
        .Select(r => At(index, r.From, r.Pointer))
    );

  /// <summary>What names a file: by its address, and by the codes or job ids it
  /// defines.</summary>
  public static IReadOnlyList<AssetHit> ToFile(
    AssetIndex index,
    string modFolder,
    AssetEntry entry
  ) {
    var doc = index.Document(entry);
    var hits = new List<AssetHit>();
    List<string> names = [entry.Location];
    bool variants = false;
    if (
      entry.Kind
      is AssetKind.BlockType
        or AssetKind.ItemType
        or AssetKind.CompactDefinition
    ) {
      if (doc?.Root.Get("code")?.Text is { } code) {
        names = [entry.Domain + ":" + code];
        variants = true;
      }
    } else if (entry.Kind == AssetKind.Job && doc != null) {
      names =
      [
        .. new[] { doc.Root.Get("id") }
          .Concat(doc.Root.Get("aliases")?.Items ?? [])
          .Select(v => v?.Text)
          .OfType<string>(),
      ];
    } else if (entry.Kind == AssetKind.Shape) {
      foreach (var r in index.References)
        if (
          r.Kind == ReferenceKind.Element
          && r.Target.StartsWith(entry.Location + "#", StringComparison.Ordinal)
        )
          hits.Add(At(index, r.From, r.Pointer));
      foreach (var surface in index.OfKind(AssetKind.Surface))
        if (index.ShapeOf(surface) == entry)
          hits.Add(new(surface.FullPath, 1, "its surfaces", true));
    }
    var own = (entry.Kind == AssetKind.Shape ? null : doc?.Root) is { } root
      ? new[] { root.Get("code"), root.Get("id") }
        .Concat(root.Get("aliases")?.Items ?? [])
        .OfType<PositionedValue>()
        .Select(v => doc!.LineColumn(v.Start).Line)
        .ToHashSet()
      : [];
    hits.AddRange(
      ToName(index, modFolder, names, variants)
        .Where(h => h.File != entry.FullPath || !own.Contains(h.Line))
    );
    return Ordered(hits);
  }

  /// <summary>Where <paramref name="names"/> are spelled: codes, job ids or lang keys, with or
  /// without their domain.</summary>
  /// <param name="index">The mod.</param>
  /// <param name="modFolder">The mod's folder.</param>
  /// <param name="names">The names.</param>
  /// <param name="variants">Whether a string that continues a name with <c>-</c> names it too,
  /// as a variant of a block or item code does.</param>
  public static IReadOnlyList<AssetHit> ToName(
    AssetIndex index,
    string modFolder,
    IReadOnlyList<string> names,
    bool variants = false
  ) {
    var search = new LangEdit.Search(modFolder, index.ModId, names, variants);
    return Ordered(
      search
        .Code()
        .Concat(search.Data())
        .Select(d => new AssetHit(d.File, d.Line, d.Text, true))
        .Concat(
          search
            .Prefixes()
            .Concat(search.Wiki())
            .Select(d => new AssetHit(d.File, d.Line, d.Text, false))
        )
    );
  }

  private static AssetHit At(AssetIndex index, AssetEntry from, string pointer) {
    var doc = index.Document(from)!;
    return Line(from.FullPath, doc, doc.Find(pointer)!, true);
  }

  private static AssetHit Line(
    string file,
    PositionedJson doc,
    PositionedValue value,
    bool certain
  ) {
    int line = doc.LineColumn(value.Start).Line;
    return new(file, line, doc.Text.Split('\n')[line - 1].Trim(), certain);
  }

  private static void Strings(
    PositionedValue value,
    Action<PositionedValue> found
  ) {
    if (value.Kind == JsonKind.String)
      found(value);
    foreach (var m in value.Members)
      Strings(m.Value, found);
    foreach (var item in value.Items)
      Strings(item, found);
  }

  private static IReadOnlyList<AssetHit> Ordered(IEnumerable<AssetHit> hits) =>
    [
      .. hits.Distinct()
        .OrderByDescending(h => h.Certain)
        .ThenBy(h => h.File, StringComparer.Ordinal)
        .ThenBy(h => h.Line),
    ];
}

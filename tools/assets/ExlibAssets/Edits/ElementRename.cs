using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Assets;

/// <summary>One element to rename or reparent, in one shape.</summary>
/// <param name="Shape">The shape, a file of the index.</param>
/// <param name="Element">The element of that shape.</param>
/// <param name="Parent">The new parent for <see cref="ElementRename.Reparent"/>, null for the
/// root; not read by <see cref="ElementRename.Rename"/>.</param>
public sealed record ElementMove(
  AssetEntry Shape,
  ShapeElement Element,
  ShapeElement? Parent = null
);

/// <summary>What a rename or a reparent does.</summary>
/// <param name="Changes">The changed values, each with its file's full path.</param>
/// <param name="Built">Made files that name the element: they are not written, and each says what
/// makes it.</param>
/// <param name="Code">C# literals that name what is taken away.</param>
/// <param name="See">Lines a person has to judge.</param>
/// <param name="Refusals">Why nothing may be written, each with a file's full path. When there
/// are any, the pending texts are not to be written.</param>
public sealed record ElementRenameResult(
  IReadOnlyList<(string File, ShapeChange Change)> Changes,
  IReadOnlyList<(string File, string Why)> Built,
  IReadOnlyList<AssetHit> Code,
  IReadOnlyList<AssetHit> See,
  IReadOnlyList<(string File, string Message)> Refusals
);

/// <summary>Renames or reparents an element and carries the references to it: the element paths of
/// layouts, surfaces, <c>selectiveElements</c> and <c>ignoreElements</c>, and for a rename the
/// keyframe keys of the shape's own clips. C# is searched, never written.</summary>
public static class ElementRename {
  /// <summary>Gives the element of each of <paramref name="moves"/> the name
  /// <paramref name="name"/>. The changes are put into <paramref name="edits"/>; nothing is
  /// written.</summary>
  /// <param name="edits">Where the pending texts go.</param>
  /// <param name="index">The mod.</param>
  /// <param name="modFolder">The mod's folder.</param>
  /// <param name="moves">At least one; all name the same element path.</param>
  /// <param name="name">The new leaf name.</param>
  /// <exception cref="ArgumentException">A clip already has a key of that name.</exception>
  public static ElementRenameResult Rename(
    EditSet edits,
    AssetIndex index,
    string modFolder,
    IReadOnlyList<ElementMove> moves,
    string name
  ) {
    var run = new Run(edits, index, modFolder, moves);
    foreach (ElementMove move in moves)
      run.Rename(move, name);
    string path = moves[0].Element.Path;
    return run.Carry(path[..(path.LastIndexOf('/') + 1)] + name, true);
  }

  /// <summary>Makes the element of each of <paramref name="moves"/> a child of its new parent,
  /// where it stood. The changes are put into <paramref name="edits"/>; nothing is
  /// written.</summary>
  /// <param name="edits">Where the pending texts go.</param>
  /// <param name="index">The mod.</param>
  /// <param name="modFolder">The mod's folder.</param>
  /// <param name="moves">At least one; all name the same element path and parent path.</param>
  /// <exception cref="ArgumentException">A shape refuses the move, as
  /// <see cref="ShapeEdit.Reparent"/> says.</exception>
  public static ElementRenameResult Reparent(
    EditSet edits,
    AssetIndex index,
    string modFolder,
    IReadOnlyList<ElementMove> moves
  ) {
    var run = new Run(edits, index, modFolder, moves);
    ShapeElement element = moves[0].Element;
    string now = moves[0].Parent is { } parent
      ? parent.Path + "/" + element.Name
      : element.Name;
    if (now == element.Path)
      return run.Nothing();
    foreach (ElementMove move in moves)
      run.Reparent(move);
    return run.Carry(now, false);
  }

  private sealed class Run(
    EditSet edits,
    AssetIndex index,
    string modFolder,
    IReadOnlyList<ElementMove> moves
  ) {
    private readonly List<(string File, ShapeChange Change)> _changes = [];
    private readonly List<(string File, string Why)> _built = [];
    private readonly List<(string File, string Message)> _refusals = [];
    private readonly Dictionary<string, IReadOnlyList<string>> _before = [];

    private readonly string _path = moves[0].Element.Path;
    private readonly string _leaf = moves[0].Element.Name;

    public ElementRenameResult Nothing() => new([], [], [], [], []);

    public void Rename(ElementMove move, string name) {
      var (shape, element, _) = move;
      if (name == element.Name)
        return;
      string file = shape.FullPath;
      PositionedJson doc = edits.Document(file);
      IReadOnlyList<ShapeElement> elements = ShapeElements.Of(doc);
      _before[file] = [.. elements.Select(e => e.Path)];
      string parent = element.Pointer[..element.Pointer.LastIndexOf('/')];
      if (
        elements.Any(e =>
          e.Name == name && e.Pointer[..e.Pointer.LastIndexOf('/')] == parent
        )
      ) {
        _refusals.Add((file, $"a sibling is already named {name}"));
        return;
      }
      var others = elements
        .Where(e =>
          e.Pointer != element.Pointer
          && (e.Name == element.Name || e.Name == name)
        )
        .ToList();
      if (
        others.Count > 0
        && ShapeEdit
          .ClipsNaming(doc, new HashSet<string> { element.Name, name })
          .Count > 0
      ) {
        _refusals.Add(
          (
            file,
            "a clip names an element by its leaf, and these share one: "
              + string.Join(
                ", ",
                others.Select(e => e.Path).Prepend(element.Path)
              )
          )
        );
        return;
      }

      PositionedJson now = JsonEdit.SetValue(
        doc,
        element.Pointer + "/name",
        new JValue(name)
      );
      _changes.Add((file, new(element.Pointer + "/name", element.Name, name)));
      var clips = now.Root.Get("animations")?.Items ?? [];
      List<string> keys = [];
      for (int a = 0; a < clips.Count; a++) {
        var frames = clips[a].Get("keyframes")?.Items ?? [];
        for (int k = 0; k < frames.Count; k++)
          if (frames[k].Get("elements")?.Get(element.Name) != null)
            keys.Add(
              JsonEdit.Pointer(
                $"/animations/{a}/keyframes/{k}/elements",
                element.Name
              )
            );
      }
      foreach (string key in keys) {
        now = JsonEdit.RenameKey(now, key, name);
        _changes.Add((file, new(key, element.Name, name)));
      }
      edits.Put(file, now);
    }

    public void Reparent(ElementMove move) {
      string file = move.Shape.FullPath;
      PositionedJson doc = edits.Document(file);
      _before[file] = [.. ShapeElements.Of(doc).Select(e => e.Path)];
      ShapeResult result = ShapeEdit.Reparent(doc, move.Element, move.Parent);
      edits.Put(file, result.Document);
      _changes.AddRange(result.Changes.Select(c => (file, c)));
    }

    public ElementRenameResult Carry(string newPath, bool rename) {
      if (_refusals.Count > 0)
        return new([], [], [], [], _refusals);
      if (newPath == _path)
        return Nothing();
      References(newPath, rename);
      var (code, see) = Literals();
      return new(_changes, _built, code, see, _refusals);
    }

    private string Full(string address) =>
      address.Contains(':') ? address : index.ModId + ":" + address;

    private bool Renamed(string address) =>
      moves.Any(m => m.Shape.Location == address);

    private void References(string newPath, bool rename) {
      var made = new MadeFiles(modFolder, index);
      var files = index
        .References.Where(r => r.Kind == ReferenceKind.Element)
        .GroupBy(r => r.From);
      foreach (var file in files) {
        AssetEntry from = file.Key;
        PositionedJson doc = index.Document(from)!;
        var rewrites = new List<(string Pointer, string Old, string New)>();
        var holders = new HashSet<string>();
        foreach (var at in file.GroupBy(r => r.Pointer)) {
          List<string> holding =
          [
            .. at.Where(r => r.Resolution == Resolution.Resolved)
              .Select(r => Full(r.Target[..r.Target.IndexOf('#')])),
          ];
          string text = doc.Find(at.Key)!.Text!;
          foreach (
            ElementMove move in moves.Where(m =>
              holding.Contains(m.Shape.Location)
            )
          ) {
            string? now = Rewritten(move.Shape, text, newPath, rename);
            if (now == null) {
              _refusals.Add(
                (
                  from.FullPath,
                  $"{at.Key}  {text} cannot be rewritten to name what it names now"
                )
              );
              break;
            }
            if (now != text) {
              rewrites.Add((at.Key, text, now));
              holders.UnionWith(holding);
              break;
            }
          }
        }
        if (rewrites.Count == 0)
          continue;

        if (from.Kind is AssetKind.Layout or AssetKind.Surface) {
          holders.UnionWith(
            file.Where(r => r.Resolution == Resolution.Resolved)
              .Select(r => Full(r.Target[..r.Target.IndexOf('#')]))
          );
          holders.UnionWith(
            from.Kind == AssetKind.Layout
              ? index.ShapesOf(from).Select(s => s.Location)
            : index.ShapeOf(from) is { } shape ? [shape.Location]
            : []
          );
        }
        foreach (string other in holders.Where(h => !Renamed(h)).Order()) {
          int colon = other.IndexOf(':');
          if (
            index
              .ElementPaths(other[..colon], other[(colon + 1)..])
              .Contains(_path)
          )
            _refusals.Add(
              (
                from.FullPath,
                $"also draws on {other}, which has {_path}; rename it too with --with"
              )
            );
        }

        if (made.Why(from, true) is { } why) {
          _built.Add((from.FullPath, why));
          continue;
        }
        PositionedJson next = edits.Document(from.FullPath);
        foreach (var (pointer, old, now) in rewrites) {
          next = JsonEdit.SetValue(next, pointer, new JValue(now));
          _changes.Add((from.FullPath, new(pointer, old, now)));
        }
        edits.Put(from.FullPath, next);
      }
    }

    // The reference text after the move in one shape: the same text when it does not go through
    // the element or still names the same elements, null when no text would.
    private string? Rewritten(
      AssetEntry shape,
      string text,
      string newPath,
      bool rename
    ) {
      var (sign, inner, tail) = Split(text);
      string[] parts = inner.Split('/'),
        old = _path.Split('/');
      if (
        parts.Length < old.Length
        || old.Where((name, i) => !AssetIndex.ElementMatch(parts[i])(name))
          .Any()
      )
        return text;

      string next = inner;
      if (parts.Take(old.Length).SequenceEqual(old))
        next = string.Join('/', parts.Skip(old.Length).Prepend(newPath));
      else {
        int last = old.Length - 1;
        if (rename && parts[last] == old[last])
          parts[last] = newPath[(newPath.LastIndexOf('/') + 1)..];
        next = string.Join('/', parts);
        // A wildcard has to name the same elements after the move.
        string Moved(string path) =>
          path == _path
          || path.StartsWith(_path + "/", StringComparison.Ordinal)
            ? newPath + path[_path.Length..]
            : path;
        var had = _before[shape.FullPath]
          .Where(AssetIndex.ElementMatch(inner))
          .Select(Moved)
          .ToHashSet();
        if (
          !had.SetEquals(
            _before[shape.FullPath]
              .Select(Moved)
              .Where(AssetIndex.ElementMatch(next))
          )
        )
          return null;
      }
      return sign + next + tail;
    }

    private static (string Sign, string Path, string Tail) Split(string text) {
      string sign = text.StartsWith('-') ? "-" : "";
      string path = text[sign.Length..];
      return path.EndsWith("/*", StringComparison.Ordinal)
        ? (sign, path[..^2], "/*")
        : (sign, path, "");
    }

    private (List<AssetHit> Code, List<AssetHit> See) Literals() {
      List<AssetHit> code = [],
        see = [];
      bool shared = SharedLeaf();
      foreach (SourceLiteral l in SourceLiterals.Read(modFolder)) {
        var hit = new AssetHit(l.File, l.Line, l.Source, false);
        string path = Split(l.Value).Path;
        if (l.Value == _leaf)
          (shared ? see : code).Add(hit);
        else if (
          path == _path
          || path.StartsWith(_path + "/", StringComparison.Ordinal)
        )
          code.Add(hit);
      }
      // Job and catalogue strings that spell the leaf.
      see.AddRange(
        moves
          .SelectMany(m =>
            AssetRefs.ToElement(index, modFolder, m.Shape, _path)
          )
          .Where(h =>
            !h.Certain && !h.File.EndsWith(".cs", StringComparison.Ordinal)
          )
      );
      return ([.. code.Distinct()], [.. see.Distinct()]);
    }

    // Whether more than one shape of the mod has an element of the leaf name.
    private bool SharedLeaf() {
      string quoted = Newtonsoft.Json.JsonConvert.ToString(_leaf);
      return index
          .OfKind(AssetKind.Shape)
          .Where(e =>
            File.ReadAllText(e.FullPath)
              .Contains(quoted, StringComparison.Ordinal)
            && index.Document(e) is { } doc
            && ShapeElements.Of(doc).Any(el => el.Name == _leaf)
          )
          .Take(2)
          .Count() > 1;
    }
  }
}

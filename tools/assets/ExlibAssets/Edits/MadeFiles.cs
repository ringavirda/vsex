using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ExpandedLib.Assets;

/// <summary>The files of a mod that something else makes, and so are not edited by hand: a shape
/// with a row in <c>castings/runtime-provenance.jsonl</c>, a file a <c>defs/</c> file expands to,
/// and, where the mod's project sets <c>ExpandProviderDefinitions</c>, every other file under
/// <c>blocktypes</c>, <c>itemtypes</c> and <c>recipes</c>.</summary>
public sealed partial class MadeFiles {
  private readonly string _mod;
  private readonly AssetIndex _index;
  private readonly Lazy<HashSet<string>> _cast;
  private readonly Lazy<Dictionary<string, AssetEntry>> _defs;
  private readonly Lazy<bool> _provided;
  private readonly Lazy<List<SourceLiteral>> _literals;

  /// <summary>The made files of the mod in <paramref name="modFolder"/>, indexed by
  /// <paramref name="index"/>.</summary>
  public MadeFiles(string modFolder, AssetIndex index) {
    _mod = Path.GetFullPath(modFolder);
    _index = index;
    _cast = new(ReadProvenance);
    _defs = new(ReadDefs);
    _provided = new(() =>
      new[] { _mod, Path.Combine(_mod, "src") }
        .Where(Directory.Exists)
        .SelectMany(d => Directory.GetFiles(d, "*.csproj"))
        .Any(p => ProvidesDefinitions().IsMatch(File.ReadAllText(p)))
    );
    _literals = new(() => [.. SourceLiterals.Read(_mod)]);
  }

  /// <summary>What makes <paramref name="entry"/> and how to change it, or null for a file that
  /// is edited by hand.</summary>
  /// <param name="entry">A file of the index.</param>
  /// <param name="withSources">Whether a file built from C# definitions also names the files of
  /// <c>src/</c> that spell its code.</param>
  public string? Why(AssetEntry entry, bool withSources = false) {
    if (entry.Domain != _index.ModId)
      return null;
    if (entry.Kind == AssetKind.Shape)
      return _cast.Value.Contains(entry.Path)
        ? "made by the casting generator: change its record, then `exmod shapetool gen`"
        : null;
    string? folder = Folder(entry.Kind);
    if (folder == null)
      return null;
    if (_defs.Value.TryGetValue(folder + "/" + entry.Path, out var def))
      return "made by defs/" + def.Path;
    if (!_provided.Value)
      return null;
    const string built = "written by the build from the mod's C# definitions";
    if (
      !withSources
      || _index.Document(entry)?.Root.Get("code")?.Text is not { } code
    )
      return built;
    string source = Path.Combine(_mod, "src") + Path.DirectorySeparatorChar;
    List<string> files =
    [
      .. _literals
        .Value.Where(l =>
          l.File.StartsWith(source, StringComparison.Ordinal)
          && (l.Value == code || l.Value == _index.ModId + ":" + code)
        )
        .Select(l => Path.GetRelativePath(_mod, l.File).Replace('\\', '/'))
        .Distinct(),
    ];
    return files.Count == 0 ? built : built + ": " + string.Join(", ", files);
  }

  /// <summary>The files a <c>defs/</c> file expands to, below the mod folder.</summary>
  public IEnumerable<string> BuiltFrom(AssetEntry def) =>
    _defs
      .Value.Where(p => p.Value.FullPath == def.FullPath)
      .Select(p => "assets/" + _index.ModId + "/" + p.Key);

  private static string? Folder(AssetKind kind) =>
    kind switch {
      AssetKind.BlockType => "blocktypes",
      AssetKind.ItemType => "itemtypes",
      AssetKind.Recipe => "recipes",
      _ => null,
    };

  private HashSet<string> ReadProvenance() {
    string file = Path.Combine(_mod, "castings", "runtime-provenance.jsonl");
    return File.Exists(file)
      ?
      [
        .. File.ReadLines(file)
          .Where(l => l.Trim().Length > 0)
          .Select(l => PositionedJson.Parse(l).Root.Get("path")?.Text)
          .OfType<string>(),
      ]
      : [];
  }

  // Output path below the domain folder -> the def that expands to it.
  private Dictionary<string, AssetEntry> ReadDefs() {
    var made = new Dictionary<string, AssetEntry>();
    foreach (var def in _index.OfKind(AssetKind.CompactDefinition)) {
      if (def.Path.StartsWith("archetypes/", StringComparison.Ordinal))
        continue;
      if (_index.Document(def)?.Root.Get("kind")?.Text is not { } kind)
        continue;
      AssetKind built = kind switch {
        "block" => AssetKind.BlockType,
        "item" => AssetKind.ItemType,
        _ => AssetKind.Recipe,
      };
      made[Folder(built) + "/" + def.Path] = def;
    }
    return made;
  }

  [GeneratedRegex(@"<ExpandProviderDefinitions>\s*true\s*</")]
  private static partial Regex ProvidesDefinitions();
}

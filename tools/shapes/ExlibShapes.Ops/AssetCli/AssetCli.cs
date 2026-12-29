using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary>The asset commands, <c>exlib-shapes asset</c>.</summary>
public static class AssetCli {
  /// <summary>Runs one command. Exit 0 is done, or nothing to change; 1 is refused, nothing
  /// written; 2 is wrong usage, or an address that names nothing or several things.</summary>
  /// <param name="args">The verb and its arguments, without <c>asset</c>.</param>
  /// <param name="output">Where results go.</param>
  /// <param name="error">Where the reasons of a refusal go, one a line.</param>
  /// <param name="input">What <c>--from -</c> reads; the console's input when null.</param>
  /// <param name="folder">The folder relative paths start at; the working folder when
  /// null.</param>
  public static int Run(
    string[] args,
    TextWriter output,
    TextWriter error,
    TextReader? input = null,
    string? folder = null
  ) {
    folder = Path.GetFullPath(folder ?? Directory.GetCurrentDirectory());
    try {
      return args switch {
        ["lang", .. var rest] => LangVerb.Run(
          rest,
          output,
          error,
          input ?? Console.In,
          folder
        ),
        ["list", .. var rest] => ListVerb.Run(rest, output, folder),
        ["read", .. var rest] => ReadVerb.Run(rest, output, folder),
        ["refs", .. var rest] => RefsVerb.Run(rest, output, folder),
        ["check", .. var rest] => CheckVerb.Run(rest, output, error, folder),
        ["set", .. var rest] => SetVerb.Run(rest, output, error, folder),
        ["box", .. var rest] => BoxVerb.Run(rest, output, error, folder),
        ["element", .. var rest] => ElementVerb.Run(
          rest,
          output,
          error,
          folder
        ),
        ["texture", .. var rest] => TextureVerb.Run(
          rest,
          output,
          error,
          folder
        ),
        _ => throw new CliUsageException(
          "usage: asset {lang,list,read,refs,check,set,box,element,texture}"
        ),
      };
    } catch (CliUsageException e) {
      error.WriteLine(e.Message);
      return 2;
    } catch (AssetChangedException e) {
      error.WriteLine(e.Message);
      return 1;
    } catch (Exception e)
        when (e
            is IOException
              or UnauthorizedAccessException
              or FormatException
              or InvalidDataException
        ) {
      error.WriteLine(e.Message);
      return 1;
    }
  }

  // The path as the commands print it.
  internal static string Shown(string folder, string path) =>
    Path.GetRelativePath(folder, path).Replace('\\', '/');

  // --mod, else the first folder upward from the working folder that is a mod with assets.
  internal static (string Folder, AssetIndex Index) Mod(
    string? named,
    string folder
  ) {
    if (named != null) {
      string full = Path.GetFullPath(named, folder);
      try {
        return (full, AssetIndex.Open(full));
      } catch (Exception e)
          when (e is FileNotFoundException or InvalidDataException) {
        throw new CliUsageException(e.Message);
      }
    }
    return FindMod(folder)
      ?? throw new CliUsageException(
        $"no mod at or above {folder}; say --mod DIR"
      );
  }

  /// <summary>The nearest mod at or above <paramref name="folder"/>: a folder holding <c>assets/</c> and a
  /// <c>modinfo.json</c>; null when none.</summary>
  internal static (string Folder, AssetIndex Index)? FindMod(string folder) {
    for (var at = new DirectoryInfo(folder); at != null; at = at.Parent) {
      if (!Directory.Exists(Path.Combine(at.FullName, "assets")))
        continue;
      try {
        return (at.FullName, AssetIndex.Open(at.FullName));
      } catch (InvalidDataException) { }
    }
    return null;
  }

  /// <summary>The kind as <c>list</c> prints it and <c>kind:domain:path</c> spells
  /// it.</summary>
  internal static string KindName(AssetKind kind) =>
    kind == AssetKind.CompactDefinition
      ? "def"
      : kind.ToString().ToLowerInvariant();

  internal static AssetKind Kind(string name) =>
    Enum.GetValues<AssetKind>().Where(k => KindName(k) == name).ToArray()
      is [var kind]
      ? kind
      : throw new CliUsageException($"no kind {name}");

  // A file named by path, or by kind:domain:path without the extension. The mod is --mod, else the
  // one above the file, else the one above the working folder; the entry is null for a file that
  // is in none.
  internal static Target File(string spec, string? named, string folder) {
    string[] parts = spec.Split(':');
    if (parts.Length == 3) {
      var (at, index) = Mod(named, folder);
      AssetKind kind = Kind(parts[0]);
      var found = index
        .OfKind(kind)
        .Where(e =>
          e.Domain == parts[1]
          && (e.Location == parts[1] + ":" + parts[2] || e.Path == parts[2])
        )
        .ToList();
      return found.Count == 1
        ? new(found[0].FullPath, at, index, found[0])
        : throw new CliUsageException(
          found.Count == 0
            ? $"{spec}: no such file"
            : $"{spec}: names "
              + string.Join(", ", found.Select(e => Shown(folder, e.FullPath)))
        );
    }
    string full = Path.GetFullPath(spec, folder);
    if (!System.IO.File.Exists(full))
      throw new CliUsageException($"{spec}: no such file");
    (string Folder, AssetIndex Index) mod;
    try {
      mod = Mod(named, named == null ? Path.GetDirectoryName(full)! : folder);
    } catch (CliUsageException) when (named == null) {
      try {
        mod = Mod(null, folder);
      } catch (CliUsageException) {
        return new(full, null, null, null);
      }
    }
    return mod.Index.Entry(full) is { } entry
      ? new(full, mod.Folder, mod.Index, entry)
      : new(full, null, null, null);
  }

  // --schemas, else lib/build/schemas of the checkout above the mod or the working folder.
  internal static string? Schemas(string? named, string mod, string folder) {
    if (named != null) {
      string full = Path.GetFullPath(named, folder);
      return Directory.Exists(full)
        ? full
        : throw new CliUsageException($"{named}: no such folder");
    }
    foreach (string start in new[] { mod, folder })
      for (var at = new DirectoryInfo(start); at != null; at = at.Parent) {
        string found = Path.Combine(at.FullName, "lib", "build", "schemas");
        if (Directory.Exists(found))
          return found;
      }
    return null;
  }

  internal static string Line(string folder, CheckFinding f) =>
    $"{Shown(folder, f.File.FullPath)}{(f.Line > 0 ? ":" + f.Line : "")}  "
    + $"{f.Pointer}  {f.Message}";

  // The C# lines that name what an edit takes out of a file, added to see. False when there are
  // some and seen is not set; they are then on error.
  internal static bool CodeSeen(
    Target target,
    IReadOnlySet<string> gone,
    bool seen,
    string folder,
    TextWriter error,
    List<string> see
  ) {
    if (gone.Count == 0)
      return true;
    var names = gone.Concat(
        gone.Where(n => !n.Contains(':'))
          .Select(n => target.Entry!.Domain + ":" + n)
      )
      .ToHashSet();
    var literals = SourceLiterals
      .Read(target.Folder!)
      .Where(l => names.Contains(l.Value))
      .ToList();
    see.AddRange(
      literals.Select(l => $"see  {Shown(folder, l.File)}:{l.Line}  {l.Source}")
    );
    if (literals.Count == 0 || seen)
      return true;
    foreach (var l in literals)
      error.WriteLine(
        $"{Shown(folder, l.File)}:{l.Line}: C# names {l.Value}: {l.Source}"
      );
    error.WriteLine(
      $"{Shown(folder, target.Path)}: C# names what this takes away; --code-seen goes ahead"
    );
    return false;
  }

  // The lines of the dependents print: at most 40 unless all.
  internal static void Dependents(
    IReadOnlyList<string> lines,
    bool all,
    TextWriter output
  ) {
    int shown = all ? lines.Count : Math.Min(lines.Count, 40);
    for (int i = 0; i < shown; i++)
      output.WriteLine(lines[i]);
    if (shown < lines.Count)
      output.WriteLine($"{lines.Count - shown} more lines left out (--all)");
  }
}

// A file a verb works on; Folder, Index and Entry are null together for one in no mod.
internal sealed record Target(
  string Path,
  string? Folder,
  AssetIndex? Index,
  AssetEntry? Entry
);

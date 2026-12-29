using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ExpandedLib.Assets;

/// <summary>One place a file breaks its schema, does not parse or names nothing.</summary>
/// <param name="File">The file.</param>
/// <param name="Pointer">JSON pointer to the value, empty for the whole file.</param>
/// <param name="Line">1-based line, 0 when there is none to name.</param>
/// <param name="Message">What is wrong there.</param>
public sealed record CheckFinding(
  AssetEntry File,
  string Pointer,
  int Line,
  string Message
);

/// <summary>What <see cref="AssetCheck.Run"/> found.</summary>
/// <param name="Findings">The faults, in file order.</param>
/// <param name="Unchecked">Elements of files that have no shape to look them up in.</param>
/// <param name="WithoutSchema">JSON files checked for parsing and references only.</param>
public sealed record CheckReport(
  IReadOnlyList<CheckFinding> Findings,
  IReadOnlyList<CheckFinding> Unchecked,
  int WithoutSchema
);

/// <summary>Schema and reference checks of the files of an <see cref="AssetIndex"/>.</summary>
public static partial class AssetCheck {
  /// <summary>The schema file name of a kind, or null for a kind without one.</summary>
  public static string? SchemaName(AssetKind kind) =>
    kind switch {
      AssetKind.Layout => "layout.1.json",
      AssetKind.Surface => "surfaces.1.json",
      AssetKind.Job => "jobs.1.json",
      AssetKind.JobMachine => "jobmachines.1.json",
      AssetKind.CompactDefinition => "def.1.json",
      _ => null,
    };

  /// <summary>Checks <paramref name="files"/>: each parses, matches the schema of its kind where
  /// <paramref name="schemaFolder"/> has one, and names nothing that does not exist.</summary>
  /// <param name="index">The mod.</param>
  /// <param name="files">The files of the index to check; other than JSON ones are passed
  /// over.</param>
  /// <param name="schemaFolder">The folder of the schema files.</param>
  /// <param name="schemaOf">Which files are also checked against a schema; all when null.</param>
  public static CheckReport Run(
    AssetIndex index,
    IEnumerable<AssetEntry> files,
    string? schemaFolder,
    Func<AssetEntry, bool>? schemaOf = null
  ) {
    var findings = new List<CheckFinding>();
    var notChecked = new List<CheckFinding>();
    var schemas = new Dictionary<string, SchemaCheck>();
    int without = 0;
    foreach (var file in files) {
      if (!file.FullPath.EndsWith(".json", StringComparison.Ordinal))
        continue;
      // The shapes of a whole mod are too big to hold at once.
      bool held = index.Holds(file);
      if (index.Document(file) is not { } doc) {
        string message = index
          .Problems.First(p => p.Entry.FullPath == file.FullPath)
          .Message;
        var at = LineNumber().Match(message);
        findings.Add(
          new(file, "", at.Success ? int.Parse(at.Groups[1].Value) : 0, message)
        );
        continue;
      }
      if (schemaOf == null || schemaOf(file)) {
        string? name = SchemaName(file.Kind);
        string? path =
          name == null || schemaFolder == null
            ? null
            : Path.Combine(schemaFolder, name);
        if (path == null || !File.Exists(path))
          without++;
        else {
          if (!schemas.TryGetValue(path, out var schema))
            schemas[path] = schema = SchemaCheck.FromText(
              File.ReadAllText(path)
            );
          findings.AddRange(
            schema
              .Check(doc)
              .Select(f => new CheckFinding(file, f.Pointer, f.Line, f.Message))
          );
        }
      }
      foreach (var reference in index.ReferencesFrom(file)) {
        if (
          reference.Resolution
          is not (Resolution.Missing or Resolution.Unchecked)
        )
          continue;
        int line = doc.Find(reference.Pointer) is { } value
          ? doc.LineColumn(value.Start).Line
          : 0;
        if (reference.Resolution == Resolution.Unchecked)
          notChecked.Add(
            new(file, reference.Pointer, line, reference.Target.Split('#')[1])
          );
        else
          findings.Add(
            new(
              file,
              reference.Pointer,
              line,
              "no "
                + reference.Kind switch {
                  ReferenceKind.Layout => "layout ",
                  ReferenceKind.Code => "block or item ",
                  ReferenceKind.Job => "job ",
                  _ => "element ",
                }
                + reference.Target
            )
          );
      }
      if (!held)
        index.Release(file);
    }
    return new(findings, notChecked, without);
  }

  /// <summary>The findings of <paramref name="after"/> that <paramref name="before"/> does not
  /// have. Findings are matched by file, message and pointer with its array indices left out, so
  /// one that only moved is not new.</summary>
  public static IReadOnlyList<CheckFinding> New(
    IReadOnlyList<CheckFinding> before,
    IReadOnlyList<CheckFinding> after
  ) {
    static string Key(CheckFinding f) =>
      f.File.FullPath
      + "\n"
      + ArrayIndex().Replace(f.Pointer, "/#")
      + "\n"
      + f.Message;
    var had = before.GroupBy(Key).ToDictionary(g => g.Key, g => g.Count());
    var found = new List<CheckFinding>();
    foreach (var finding in after) {
      string key = Key(finding);
      if (had.GetValueOrDefault(key) > 0)
        had[key]--;
      else
        found.Add(finding);
    }
    return found;
  }

  [GeneratedRegex(@"line (\d+)")]
  private static partial Regex LineNumber();

  [GeneratedRegex(@"/\d+(?=/|$)")]
  private static partial Regex ArrayIndex();
}

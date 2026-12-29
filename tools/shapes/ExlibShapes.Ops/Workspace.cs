using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Generators;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops;

/// <summary>Where the commands find their files.</summary>
internal static class Workspace {
  /// <summary>The first <paramref name="names"/> file found in <paramref name="startDir"/> or an ancestor; null when none.</summary>
  public static string? FindUp(string startDir, params string[] names) {
    for (
      string? d = Path.GetFullPath(startDir);
      d != null;
      d = Path.GetDirectoryName(d)
    )
      foreach (string name in names) {
        string path = Path.Combine(d, name);
        if (File.Exists(path))
          return path;
      }
    return null;
  }

  /// <summary>Whether <paramref name="dir"/> lies in a tree of ours: the nearest <c>exmod.json</c> at or above it
  /// has <c>"provenance": true</c>.</summary>
  /// <exception cref="Newtonsoft.Json.JsonReaderException">That file is not a JSON object.</exception>
  public static bool InTree(string dir) =>
    FindUp(dir, "exmod.json") is { } manifest
    && (bool?)JObject.Parse(File.ReadAllText(manifest))["provenance"] == true;

  /// <summary>The settings named by <paramref name="option"/>, else <c>shapetool.json</c> of
  /// <paramref name="startDir"/> or an ancestor.</summary>
  /// <exception cref="CliUsageException">None is named or found.</exception>
  public static Settings LoadSettings(string? option, string startDir) {
    string path =
      option
      ?? FindUp(startDir, "shapetool.json")
      ?? throw new CliUsageException(
        "no settings: pass --settings FILE or keep shapetool.json above the input"
      );
    return Settings.ReadFile(path);
  }

  /// <summary>Runs CastGen on the spec file as <c>gen</c> does and returns its result without writing anything.</summary>
  /// <param name="specPath">The blank file or machine file; its <c>blanks</c> folder holds the blank files it names.</param>
  /// <param name="shapes">The folder the spec's drawings are read from.</param>
  /// <param name="settings">The settings the outputs are made with.</param>
  public static GenResult RunGen(
    string specPath,
    string shapes,
    Settings settings
  ) {
    string specDir = Path.GetDirectoryName(specPath)!;
    var sources = new FileSources(shapes);
    var ctx = new GenContext(
      settings,
      (shape, _) => sources.Resolve(shape),
      null,
      null,
      code => {
        string path = Path.Combine(specDir, "blanks", code + ".json");
        return File.Exists(path)
          ? JObject.Parse(File.ReadAllText(path))
          : throw new CastGenException(
            $"blank \"{code}\": no {Relative(specDir, path)} beside the spec"
          );
      }
    );
    return new CastGen().Run(ctx, JObject.Parse(File.ReadAllText(specPath)));
  }

  /// <summary>The shape path of a shape file or its record path.</summary>
  public static string ShapeFileOf(string path) =>
    path.EndsWith(".part.json", StringComparison.Ordinal)
      ? path[..^".part.json".Length] + ".json"
      : path;

  /// <summary>The record path beside the shape file <paramref name="shapePath"/>.</summary>
  public static string RecordFileOf(string shapePath) =>
    ShapeFileOf(shapePath)[..^".json".Length] + ".part.json";

  /// <summary><paramref name="path"/> relative to <paramref name="dir"/>, with forward slashes.</summary>
  public static string Relative(string dir, string path) =>
    Path.GetRelativePath(dir, Path.GetFullPath(path)).Replace('\\', '/');
}

/// <summary>Reads drawings and the records beside them as they lie under <paramref name="dir"/>.</summary>
/// <param name="dir">The directory the spec's shape paths are relative to.</param>
internal sealed class FileSources(string dir) {
  private readonly Dictionary<string, ResolvedSource> cache = [];

  /// <summary>The drawing <paramref name="shape"/> with its record.</summary>
  /// <exception cref="InvalidOperationException">No file is at <paramref name="shape"/>.</exception>
  /// <exception cref="ReconcileException">The record is for another drawing than the file's bytes.</exception>
  public ResolvedSource Resolve(string shape) {
    if (cache.TryGetValue(shape, out ResolvedSource? hit))
      return hit;
    string path = Path.Combine(dir, shape);
    if (!File.Exists(path))
      throw new InvalidOperationException(
        $"cannot read {shape}: no file at {path}"
      );
    byte[] bytes = File.ReadAllBytes(path);
    string shapeSha = Provenance.Sha256Of(bytes);
    Shape drawing = Reader.Read(new UTF8Encoding(false).GetString(bytes));
    string recordPath = Path.Combine(dir, Workspace.RecordFileOf(shape));
    PartRecord record;
    if (File.Exists(recordPath)) {
      record = PartRecord.ReadFile(recordPath);
      if (!Reconcile.Check(record, drawing, shapeSha))
        throw new ReconcileException(
          $"{shape}: its record is for another drawing (shapeSha {record.ShapeSha}); the file's bytes are {shapeSha}",
          [],
          []
        );
    } else
      record = new PartRecord { Shape = shape, ShapeSha = shapeSha };
    return cache[shape] = new ResolvedSource(drawing, record, shapeSha, shape);
  }
}

/// <summary>One open question of a <c>gen</c> run, kept in <c>questions.json</c> under the output root until answered.</summary>
internal sealed record StoredQuestion(
  string Spec,
  string Part,
  string Feature,
  string Text,
  IReadOnlyList<string> Options,
  string Suggested,
  string FeatureSha
);

/// <summary>The <c>questions.json</c> file of an output root.</summary>
internal static class QuestionStore {
  public const string FileName = "questions.json";

  public static List<StoredQuestion> Load(string path) {
    if (!File.Exists(path))
      return [];
    return
    [
      .. JArray
        .Parse(File.ReadAllText(path))
        .Select(t => new StoredQuestion(
          (string)t["spec"]!,
          (string)t["part"]!,
          (string)t["feature"]!,
          (string)t["text"]!,
          [.. t["options"]!.Select(o => (string)o!)],
          (string)t["suggested"]!,
          (string)t["featureSha"]!
        )),
    ];
  }

  public static void Save(string path, IEnumerable<StoredQuestion> questions) =>
    AtomicFile.WriteAllText(
      path,
      new JArray(
        questions.Select(q => new JObject {
          ["spec"] = q.Spec,
          ["part"] = q.Part,
          ["feature"] = q.Feature,
          ["text"] = q.Text,
          ["options"] = new JArray(q.Options),
          ["suggested"] = q.Suggested,
          ["featureSha"] = q.FeatureSha,
        })
      ).ToString(Newtonsoft.Json.Formatting.Indented) + "\n"
    );
}

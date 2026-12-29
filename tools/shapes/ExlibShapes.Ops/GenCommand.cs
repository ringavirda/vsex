using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Generators;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops;

/// <summary><c>gen SPEC --root DIR</c>: runs CastGen on a blank file or machine file and writes its outputs.
/// A station the settings do not declare is read from the casting machines of the spec's mod and of
/// <c>--with DIR</c>. <c>provenance.jsonl</c> and <c>questions.json</c> are written only for a spec inside a tree of ours.
/// Each record keeps the spec, the drawings' folder and the <c>--with</c> folder, relative to the output root.</summary>
internal static class GenCommand {
  public static readonly string[] Values =
  [
    "--root",
    "--runtime",
    "--shapes",
    "--settings",
    "--domain",
    "--with",
  ];

  public static Outcome Run(Args a, TextWriter output) {
    string specPath = Path.GetFullPath(a.Required(0, "SPEC"));
    a.AtMost(1);
    string root = Path.GetFullPath(
      a.Option("--root") ?? throw new CliUsageException("gen needs --root DIR")
    );
    string shapes = Path.GetFullPath(a.Option("--shapes") ?? root);
    string? runtime = a.Option("--runtime");
    string specDir = Path.GetDirectoryName(specPath)!;
    Settings settings = Workspace.LoadSettings(a.Option("--settings"), specDir);
    string? domain =
      runtime == null ? null : a.Option("--domain") ?? DomainOf(specDir);
    bool ours = Workspace.InTree(specDir);
    string? with = a.Option("--with") is { } w ? Path.GetFullPath(w) : null;
    settings = StationKinds.Add(settings, specPath, with);
    var gen = new CastGen();
    GenResult result = Workspace.RunGen(specPath, shapes, settings);

    var provenance = new Provenance(Path.Combine(root, "provenance.jsonl"));
    foreach (GenOutput o in result.Outputs) {
      string shapePath = Path.Combine(root, "items", o.Name + "-proposed.json");
      if (ours)
        Ownership.Guard(provenance, shapePath);
      else
        GuardByRecord(shapePath);
      CanonicalWriter.WriteFile(o.Shape, shapePath);
      byte[] bytes = File.ReadAllBytes(shapePath);
      string sha = Provenance.Sha256Of(bytes);
      o.Record.Shape = o.Name + "-proposed.json";
      o.Record.ShapeSha = sha;
      o.Record.Carried["gen"] = new JObject {
        ["spec"] = Workspace.Relative(root, specPath),
        ["shapes"] = Workspace.Relative(root, shapes),
      };
      if (with != null)
        o.Record.Carried["gen"]!["with"] = Workspace.Relative(root, with);
      o.Record.WriteFile(Workspace.RecordFileOf(shapePath));
      var row = new ProvenanceRow(
        Workspace.Relative(root, shapePath),
        sha,
        gen.Id,
        gen.Version,
        o.InputHash
      );
      if (ours && provenance.Find(shapePath) != row)
        provenance.Append(row);
      if (runtime != null)
        RuntimeWriter.WriteFile(
          Path.Combine(runtime, o.Name + ".json"),
          o.Shape,
          settings,
          domain!
        );
      output.WriteLine(
        $"{o.Name} [{string.Join(", ", o.Kinds)}] {Workspace.Relative(root, shapePath)}"
      );
    }
    foreach (GenInput input in result.Inputs) {
      string inputPath = Path.Combine(root, "inputs", input.Name + ".json");
      CanonicalWriter.WriteFile(input.Shape, inputPath);
      input.Record.ShapeSha = Provenance.Sha256Of(File.ReadAllBytes(inputPath));
      input.Record.WriteFile(Workspace.RecordFileOf(inputPath));
    }
    foreach (string redraw in result.Redraws)
      output.WriteLine($"redraw: {redraw}");

    string specName = Workspace.Relative(root, specPath);
    string storePath = Path.Combine(root, QuestionStore.FileName);
    List<StoredQuestion> kept =
    [
      .. QuestionStore.Load(storePath).Where(q => q.Spec != specName),
      .. result.Questions.Select(q => new StoredQuestion(
        specName,
        q.Part,
        q.Feature,
        q.Text,
        q.Options,
        q.Suggested,
        q.FeatureSha
      )),
    ];
    if (ours && (kept.Count > 0 || File.Exists(storePath)))
      QuestionStore.Save(storePath, kept);
    foreach (Question q in result.Questions)
      output.WriteLine(
        $"Question: {q.Feature}: {q.Text} [options: {string.Join(", ", q.Options)}; suggested: {q.Suggested}]"
      );
    return new Outcome(
      result.Questions.Count > 0 ? 3 : 0,
      new Dictionary<string, int> { ["outputs"] = result.Outputs.Count }
    );
  }

  private static string DomainOf(string specDir) =>
    Assets.AssetCli.FindMod(specDir)?.Index.ModId
    ?? throw new CliUsageException(
      $"no mod at or above {specDir}: pass --domain MOD"
    );

  // Stands in for the provenance log: a shape is rewritten only while its record says gen wrote these bytes.
  private static void GuardByRecord(string shapePath) {
    if (!File.Exists(shapePath))
      return;
    string recordPath = Workspace.RecordFileOf(shapePath);
    PartRecord? record = File.Exists(recordPath)
      ? PartRecord.ReadFile(recordPath)
      : null;
    if (
      record?.Carried["gen"] == null
      || record.ShapeSha != Provenance.Sha256Of(File.ReadAllBytes(shapePath))
    )
      throw new ShapeWriteException(
        $"{shapePath} is not generated (no record matches its bytes); it is owned and not written"
      );
  }
}

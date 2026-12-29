using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Generators;

namespace ExpandedLib.Shapes.Ops;

/// <summary><c>answer PART FEATURE OPTION</c>: stores the answer to an open question in the part's record. The
/// question is read from <c>questions.json</c> under the output root, or with <c>--spec</c> asked again of that spec
/// as <c>gen</c> would with the same <c>--settings</c> and <c>--with</c>.</summary>
internal static class AnswerCommand {
  public static readonly string[] Values =
  [
    "--root",
    "--shapes",
    "--by",
    "--spec",
    "--settings",
    "--with",
  ];

  public static Outcome Run(Args a, TextWriter output) {
    string part = a.Required(0, "PART");
    string feature = a.Required(1, "FEATURE");
    string option = a.Required(2, "OPTION");
    a.AtMost(3);
    string root = Path.GetFullPath(
      a.Option("--root")
        ?? Path.GetDirectoryName(
          Workspace.FindUp(
            Path.GetDirectoryName(Path.GetFullPath(part))!,
            QuestionStore.FileName
          ) ?? throw new CliUsageException("answer needs --root DIR")
        )!
    );
    string shapes = Path.GetFullPath(a.Option("--shapes") ?? root);
    string storePath = Path.Combine(root, QuestionStore.FileName);
    string partName = Workspace.Relative(
      shapes,
      Workspace.ShapeFileOf(
        Path.IsPathRooted(part) ? part : Path.Combine(shapes, part)
      )
    );
    List<StoredQuestion> stored = QuestionStore.Load(storePath);
    string? spec = a.Option("--spec");
    bool Asked(StoredQuestion x) => x.Part == partName && x.Feature == feature;
    StoredQuestion q =
      (
        spec == null ? stored : AskedBy(a, Path.GetFullPath(spec), shapes)
      ).FirstOrDefault(Asked)
      ?? throw new InvalidOperationException(
        spec == null
          ? $"no stored question \"{feature}\" for {partName}: pass --spec SPEC to ask it again"
          : $"{spec} asks no question \"{feature}\" for {partName}"
      );
    if (!q.Options.Contains(option))
      throw new CliUsageException(
        $"\"{option}\" is not one of: {string.Join(", ", q.Options)}"
      );
    string recordPath = Path.Combine(shapes, Workspace.RecordFileOf(partName));
    PartRecord record = PartRecord.ReadFile(recordPath);
    record.Answers.RemoveAll(x => x.Feature == feature);
    record.Answers.Add(
      new Answer {
        Feature = feature,
        Question = q.Text,
        Text = option,
        By = a.Option("--by") ?? "fallen",
        Date = DateTime.UtcNow.ToString("yyyy-MM-dd"),
        FeatureSha = q.FeatureSha,
      }
    );
    record.WriteFile(recordPath);
    if (stored.RemoveAll(Asked) > 0)
      QuestionStore.Save(storePath, stored);
    output.WriteLine($"answered {feature} for {partName}: {option}");
    return new Outcome(0, new Dictionary<string, int>());
  }

  private static IEnumerable<StoredQuestion> AskedBy(
    Args a,
    string specPath,
    string shapes
  ) {
    Settings settings = StationKinds.Add(
      Workspace.LoadSettings(
        a.Option("--settings"),
        Path.GetDirectoryName(specPath)!
      ),
      specPath,
      a.Option("--with") is { } with ? Path.GetFullPath(with) : null
    );
    return Workspace
      .RunGen(specPath, shapes, settings)
      .Questions.Select(q => new StoredQuestion(
        specPath,
        q.Part,
        q.Feature,
        q.Text,
        q.Options,
        q.Suggested,
        q.FeatureSha
      ));
  }
}

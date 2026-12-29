using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Json.Schema;

namespace ExpandedLib.Shapes.Checks;

/// <summary>exlib's <c>build/schemas/layout.1.json</c>, embedded as it stands there.</summary>
internal static class LayoutSchema {
  internal const string Resource = "layout.1.json";

  private static readonly Lazy<JsonSchema> Schema = new(() =>
    JsonSchema.FromText(
      Text(),
      new BuildOptions {
        Dialect = Dialect.Draft202012,
        SchemaRegistry = new SchemaRegistry(),
      }
    )
  );

  internal static string Text() {
    using var reader = new StreamReader(
      typeof(LayoutSchema).Assembly.GetManifestResourceStream(Resource)!
    );
    return reader.ReadToEnd();
  }

  /// <summary>The deepest place <paramref name="json"/> breaks the schema, or null when it does not.</summary>
  /// <returns>The JSON path of the value, as Newtonsoft writes one, and what is wrong there.</returns>
  internal static (string Field, string Problem)? Broken(string json) {
    using JsonDocument document = JsonDocument.Parse(json);
    EvaluationResults result = Schema.Value.Evaluate(
      document.RootElement,
      new EvaluationOptions { OutputFormat = OutputFormat.List }
    );
    if (result.IsValid)
      return null;
    // A keyword over a subschema fails with it, so the longest location holds the cause.
    EvaluationResults cause = (result.Details ?? [])
      .Where(d => d.Errors is { Count: > 0 })
      .MaxBy(d => d.InstanceLocation.ToString().Count(c => c == '/'))!;
    return (
      Field(cause.InstanceLocation.ToString()),
      string.Join("; ", cause.Errors!.Select(e => e.Value))
    );
  }

  private static string Field(string pointer) =>
    Regex
      .Replace(pointer, @"/(\d+)(?=/|$)", "[$1]")
      .Replace('/', '.')
      .TrimStart('.');
}

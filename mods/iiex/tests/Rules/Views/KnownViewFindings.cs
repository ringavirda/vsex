using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json;

namespace IronIndustryExpanded.Tests;

/// <summary>The view-gate findings of iiex collectibles that <c>known-view-findings.json</c> lists.</summary>
internal static class KnownViewFindings {
  /// <summary>The file's rows: a finding's key, <c>&lt;view&gt; [&lt;kind&gt;] &lt;gate&gt; &lt;name&gt;</c>, to
  /// <c>&lt;task&gt;: &lt;defect in words&gt;</c>, the task being <c>IGf2</c> or <c>IGf3</c>.</summary>
  /// <exception cref="InvalidOperationException">A row names no task.</exception>
  internal static Dictionary<string, string> Load() =>
    Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "tests",
          "Rules",
          "Lists",
          "known-view-findings.json"
        )
      )
    );

  /// <summary>The rows of <paramref name="json"/>, as <see cref="Load"/> reads them.</summary>
  /// <exception cref="InvalidOperationException">A row names no task.</exception>
  internal static Dictionary<string, string> Parse(string json) {
    Dictionary<string, string> rows = JsonConvert.DeserializeObject<
      Dictionary<string, string>
    >(json)!;
    string[] untasked = rows.Where(r => !Regex.IsMatch(r.Value, @"^IGf[234]: "))
      .Select(r => r.Key)
      .ToArray();
    if (untasked.Length > 0)
      throw new InvalidOperationException(
        "known-view-findings.json rows without a task: "
          + string.Join("; ", untasked)
      );
    return rows;
  }

  /// <summary>Whether the file lists <paramref name="gate"/> <paramref name="name"/> for <paramref name="view"/>, the
  /// code that leads its group.</summary>
  internal static bool Lists(string view, string gate, string name) =>
    Load()
      .Keys.Any(k => k.StartsWith(view + " ") && k.EndsWith($" {gate} {name}"));
}

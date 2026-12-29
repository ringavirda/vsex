using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lang keys the process text sources print for iiex's machines, read from the shipped data
/// and the exlib-prefixed keys iiex's own lang supplies.</summary>
public class ProcessTextLangTests {
  private static readonly string[] Locales = ["en", "ru", "uk"];

  private static string Config(params string[] parts) =>
    Path.Combine([RepoPaths.Assets("iiex"), "config", .. parts]);

  private static IEnumerable<JsonElement> Roots(string folder) =>
    Directory
      .EnumerateFiles(Config(folder), "*.json")
      .Select(f => JsonDocument.Parse(File.ReadAllText(f)).RootElement);

  private static string Bare(string code) => code[(code.IndexOf(':') + 1)..];

  private static List<string> EmittedKeys() {
    var keys = new List<string>();
    foreach (JsonElement root in Roots("craftsequences"))
      keys.Add(
        "exlib:processtext-machine-"
          + Bare(root.GetProperty("machine").GetString()!)
      );
    foreach (JsonElement root in Roots("jobmachines")) {
      // The casting and padwork jobs print and bill nothing, so no source words their machine.
      if (
        !root.TryGetProperty("line", out _)
        && root.GetProperty("work").GetString()
          is not (CastingWork.SchemaId or PadworkSchema.SchemaId)
      )
        keys.Add(
          "exlib:processtext-machine-"
            + Bare(root.GetProperty("machine").GetString()!)
        );
      foreach (string field in new[] { "name", "action", "line" })
        if (root.TryGetProperty(field, out JsonElement key))
          keys.Add(Bare(key.GetString()!));
    }
    return keys;
  }

  private static Dictionary<string, string> Read(string locale) =>
    JsonSerializer.Deserialize<Dictionary<string, string>>(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", locale + ".json")
      )
    )!;

  // Fails when a machine or job key a source emits is dropped from a locale of iiex's lang.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void Every_emitted_process_text_key_has_a_line(string locale) {
    List<string> keys = EmittedKeys();
    Dictionary<string, string> lang = Read(locale);

    string[] missing =
    [
      .. keys.Where(k =>
        !(
          lang.TryGetValue(k, out string? v)
          || lang.TryGetValue("iiex:" + k, out v)
        ) || string.IsNullOrWhiteSpace(v)
      ),
    ];

    Assert.True(
      missing.Length == 0,
      $"{locale}: no line for " + string.Join(", ", missing)
    );
  }

  // Fails when the scan reads no machines from the data, so the law above would pass over nothing.
  [Fact]
  public void The_scan_reaches_the_shipped_machines() {
    List<string> keys = EmittedKeys();

    Assert.Contains("jobmachine-shear-line", keys);
    Assert.Contains("exlib:processtext-machine-workbench-vice", keys);
    Assert.Contains("exlib:processtext-machine-lathe", keys);
    Assert.Equal(3, Locales.Count(l => Read(l).Count > 0));
  }
}

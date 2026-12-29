using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.DevTools;

/// <summary>The hashes of a setup file's text a checkpoint is matched by; <c>Get-ScenarioFileHashes</c> of
/// exmod computes the same.</summary>
internal sealed class ScenarioFileHashes {
  // Read only once the steps are over, or by no step's outcome.
  private static readonly string[] Late =
  [
    "$schema",
    "steps",
    "description",
    "seconds",
    "steady",
    "during",
    "record",
    "checks",
    "variants",
    "tickOrders",
    "aim",
    "clock",
    "live",
    "timeout",
    "settle",
    "allowErrors",
  ];

  /// <summary>The hash of what the file says beside its steps that a step's outcome rests on.</summary>
  public string Head { get; }

  /// <summary>The hash of each top-level step, in order.</summary>
  public IReadOnlyList<string> Steps { get; }

  /// <param name="text">The setup file's text.</param>
  public ScenarioFileHashes(string text) {
    using var reader = new JsonTextReader(new StringReader(text)) {
      DateParseHandling = DateParseHandling.None,
    };
    JObject root = JObject.Load(reader);
    Steps = [.. (root["steps"] as JArray ?? []).Select(Of)];
    foreach (string key in Late)
      root.Remove(key);
    (root["pack"] as JObject)?.Remove("ends");
    Head = Of(root);
  }

  private static string Of(JToken token) =>
    Convert.ToHexString(
      SHA256.HashData(Encoding.UTF8.GetBytes(token.ToString(Formatting.None)))
    );
}

/// <summary>A checkpoint a run goes on from: its state file, read.</summary>
internal sealed class ScenarioFrom(JObject state, bool keep = false) {
  /// <summary>Names the state file of the checkpoint the server's world was copied from.</summary>
  public const string Switch = "EXMOD_SCENARIO_FROM";

  /// <summary>Set to 1, leaves the plot of a run from a checkpoint standing.</summary>
  public const string KeepSwitch = "EXMOD_SCENARIO_KEEP";

  public string Setup => (string)state["setup"]!;

  /// <summary>The first step to run, from 1; one past the last for the sampled run alone.</summary>
  public int Step => (int)state["step"]!;

  /// <summary>When the world was saved, UTC.</summary>
  public DateTime Written =>
    DateTime.Parse(
      (string)state["written"]!,
      CultureInfo.InvariantCulture,
      DateTimeStyles.RoundtripKind
    );

  /// <summary>Seconds of the case played when the world was saved.</summary>
  public double Second => (double)state["second"]!;

  public bool Keep => keep;

  public PlotBox Box {
    get {
      int[] b = [.. state["box"]!.Select(v => (int)v)];
      return new PlotBox(b[0], b[1], b[2], b[3], b[4], b[5]);
    }
  }

  public BlockPos Origin => HeldState.Cell(state["origin"]!);

  public JObject Held => (JObject)state["held"]!;

  /// <summary>The checkpoint <see cref="Switch"/> names, or null when it is unset.</summary>
  public static ScenarioFrom? Asked() =>
    Environment.GetEnvironmentVariable(Switch) is { Length: > 0 } path
      ? new ScenarioFrom(
        Parse(File.ReadAllText(path)),
        Environment.GetEnvironmentVariable(KeepSwitch) == "1"
      )
      : null;

  internal static JObject Parse(string text) {
    using var reader = new JsonTextReader(new StringReader(text)) {
      DateParseHandling = DateParseHandling.None,
    };
    return JObject.Load(reader);
  }

  /// <summary>The state file's content for a checkpoint before <paramref name="step"/>.</summary>
  /// <exception cref="CheckpointRefusal">Something held cannot be written down.</exception>
  public static JObject State(
    string setup,
    int step,
    ScenarioFileHashes file,
    JObject mods,
    ScenarioPlot plot,
    ScenarioContext ctx
  ) =>
    new() {
      ["setup"] = setup,
      ["step"] = step,
      ["written"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
      ["head"] = file.Head,
      ["steps"] = new JArray(file.Steps.Take(step - 1)),
      ["mods"] = mods,
      ["box"] = new JArray(
        plot.Box.MinColumnX,
        plot.Box.MinColumnZ,
        plot.Box.MaxColumnX,
        plot.Box.MaxColumnZ,
        plot.Box.CenterX,
        plot.Box.CenterZ
      ),
      ["origin"] = HeldState.Cell(plot.Origin),
      ["held"] = HeldState.Write(ctx),
    };

  /// <summary>Refuses a setup file whose text before the step is not the one the checkpoint was made
  /// with.</summary>
  /// <exception cref="InvalidOperationException">It differs.</exception>
  public void Check(string text) {
    var file = new ScenarioFileHashes(text);
    if (
      file.Head != (string?)state["head"]
      || !file
        .Steps.Take(Step - 1)
        .SequenceEqual(state["steps"]!.Select(s => (string)s!))
    )
      throw new InvalidOperationException(
        $"the setup's text before step {Step} changed since the checkpoint."
      );
  }

  /// <summary>The ids of <paramref name="mods"/> whose files are not the ones the checkpoint was made
  /// with.</summary>
  public IReadOnlyList<string> BuiltSince(JObject mods) =>
    [
      .. mods.Properties()
        .Where(m => (string?)state["mods"]![m.Name] != (string?)m.Value)
        .Select(m => m.Name),
    ];
}

/// <summary>Reads the files of the loaded mods.</summary>
internal static class CheckpointFiles {
  /// <summary>One hash over every file of each mod, by mod id.</summary>
  public static JObject Mods(IEnumerable<Mod> mods) {
    var hashes = new JObject();
    foreach (Mod mod in mods)
      if (mod.Info?.ModID is { } id && mod.SourcePath is { } path)
        hashes[id] = Hash(path);
    return hashes;
  }

  internal static string Hash(string path) {
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    string[] files =
      Directory.Exists(path)
        ?
        [
          .. Directory
            .GetFiles(path, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal),
        ]
      : File.Exists(path) ? [path]
      : [];
    foreach (string file in files) {
      hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(path, file)));
      hash.AppendData(File.ReadAllBytes(file));
    }
    return Convert.ToHexString(hash.GetHashAndReset());
  }
}

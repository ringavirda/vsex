using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Core;
using ExpandedLib.Shapes.Generators;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops;

/// <summary>Stations read from the casting machines of mods (<c>config/jobmachines</c>, work <c>casting</c>), for the
/// names a spec gives and the settings do not declare. A station's code is its machine's key less the domain. The sand
/// volume and floor are the bounds of the machine's <c>sand.base</c> shape; a machine that takes a closed mould is
/// parted at the top of its <c>sand.half</c> shape. The cuts are those of <see cref="Cut"/>.</summary>
internal static class StationKinds {
  /// <summary><paramref name="settings"/> with a station for each undeclared name of the spec that a casting machine
  /// of the spec's mod, else of <paramref name="with"/>, answers to: its code, or its code less a trailing
  /// <c>flask</c>. Within a mod the machine of the exact code is taken first.</summary>
  /// <param name="settings">The settings of the run; a declared station is kept as it is.</param>
  /// <param name="specPath">The blank file or machine file.</param>
  /// <param name="with">The folder of another mod, null for none.</param>
  /// <exception cref="CliUsageException"><paramref name="with"/> is not a mod folder.</exception>
  /// <exception cref="CastGenException">A matching machine's sand shape is not in its mod.</exception>
  public static Settings Add(Settings settings, string specPath, string? with) {
    List<string> names =
    [
      .. Names(JObject.Parse(File.ReadAllText(specPath)))
        .Distinct()
        .Where(n => !settings.Stations.ContainsKey(n)),
    ];
    var mods = new List<string>();
    if (Assets.AssetCli.FindMod(Path.GetDirectoryName(specPath)!) is { } own)
      mods.Add(own.Folder);
    if (with != null)
      mods.Add(
        Directory.Exists(Path.Combine(with, "assets"))
          ? with
          : throw new CliUsageException($"--with {with}: no assets folder")
      );
    var stations = new Dictionary<string, Station>(settings.Stations);
    foreach (string name in names)
      if (Find(mods, name) is { } found)
        stations[name] = Read(found.Mod, found.Code, found.Data);
    return new Settings {
      Textures = settings.Textures,
      Roles = settings.Roles,
      Stations = stations,
      LintProfile = settings.LintProfile,
      Steps = settings.Steps,
    };
  }

  private static IEnumerable<string> Names(JObject spec) =>
    spec.DescendantsAndSelf()
      .OfType<JProperty>()
      .Where(p => p.Name == "station" && p.Value.Type == JTokenType.String)
      .Select(p => (string)p.Value!);

  private static (string Mod, string Code, JObject Data)? Find(
    List<string> mods,
    string name
  ) {
    foreach (string mod in mods) {
      List<(string Code, JObject Data)> stations = [.. Stations(mod)];
      foreach (string code in new[] { name, name + "flask" })
        foreach (var station in stations)
          if (station.Code == code)
            return (mod, code, station.Data);
    }
    return null;
  }

  private static IEnumerable<(string Code, JObject Data)> Stations(string mod) {
    foreach (
      string domain in Directory
        .GetDirectories(Path.Combine(mod, "assets"))
        .Order(StringComparer.Ordinal)
    ) {
      string folder = Path.Combine(domain, "config", "jobmachines");
      if (!Directory.Exists(folder))
        continue;
      foreach (
        string file in Directory
          .GetFiles(folder, "*.json", SearchOption.AllDirectories)
          .Order(StringComparer.Ordinal)
      ) {
        JObject machine = JObject.Parse(File.ReadAllText(file));
        if (
          (string?)machine["work"] == "casting"
          && (string?)machine["machine"] is { } key
        )
          yield return (
            key[(key.IndexOf(':') + 1)..],
            machine["data"] as JObject ?? []
          );
      }
    }
  }

  private static Station Read(string mod, string code, JObject data) {
    (double[] from, double[] to) = Sand(mod, code, data, "base");
    bool parted =
      data["moulds"] is JArray moulds
      && moulds.Any(m => (string?)m == "closed");
    return Cut(
      code,
      from,
      to,
      parted ? Sand(mod, code, data, "half").To[1] : null
    );
  }

  // Voxels, but ladleUnits; the taps are 2 by 2 at the middle of the principal cell, against the sand's south and
  // north ends, the sprue 2 by 2, 4 short of the south end, and a head only on an open flask sunk below its cell.
  private static Station Cut(
    string code,
    double[] from,
    double[] to,
    double? parting
  ) =>
    new() {
      Flask = code,
      SandFrom = from,
      SandTo = to,
      Floor = from[1],
      Parting = parting,
      Margin = 1,
      RunnerDepth = 1,
      GateAcross = 1,
      Tap = [7, to[2] - 2, 9, to[2]],
      Tap2 = [7, from[2], 9, from[2] + 2],
      TapDepth = 2,
      HeadHeight = parting == null && from[1] < 0 ? 1.5 : null,
      Sprue = [7, to[2] - 6, 9, to[2] - 4],
      Risers = new Dictionary<string, double[]>(),
      LadleUnits = 2.5,
    };

  private static (double[] From, double[] To) Sand(
    string mod,
    string code,
    JObject data,
    string which
  ) {
    string shape =
      (string?)data["sand"]?[which]
      ?? throw new CastGenException($"station {code}: no sand.{which} shape");
    string[] at = shape.Split(':', 2);
    string path = Path.Combine(
      mod,
      "assets",
      at.Length == 2 ? at[0] : "game",
      "shapes",
      at[^1] + ".json"
    );
    if (!File.Exists(path))
      throw new CastGenException(
        $"station {code}: sand.{which} \"{shape}\" is not at {path}"
      );
    double[] lo = [double.MaxValue, double.MaxValue, double.MaxValue];
    double[] hi = [double.MinValue, double.MinValue, double.MinValue];
    Bound(Reader.ReadFile(path).Elements, [0, 0, 0], lo, hi);
    return (lo, hi);
  }

  // A child's corners are relative to its parent's from; a box with no volume only places its children.
  private static void Bound(
    IEnumerable<Element>? elements,
    double[] origin,
    double[] lo,
    double[] hi
  ) {
    foreach (Element e in elements ?? []) {
      double[] from = [.. origin.Select((o, a) => o + (e.From?[a] ?? 0))];
      double[] to = [.. origin.Select((o, a) => o + (e.To?[a] ?? 0))];
      if (from.Zip(to).All(c => c.Second > c.First))
        for (int a = 0; a < 3; a++) {
          lo[a] = Math.Min(lo[a], from[a]);
          hi[a] = Math.Max(hi[a], to[a]);
        }
      Bound(e.Children, from, lo, hi);
    }
  }
}

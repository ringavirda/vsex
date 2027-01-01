using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.Common;
using Vintagestory.Server;

namespace ExpandedLib.Registries;

/// <summary>The published mods whose releases built against exlib 0.7 cannot load beside this
/// version.</summary>
internal static class IncompatibleMods {
  /// <summary>Mod id to the name players know the mod by, the first release that loads beside this
  /// version, and the first release of the line just below it, whose owners keep exlib 0.8.3.</summary>
  internal static readonly IReadOnlyDictionary<
    string,
    (string Name, string MinVersion, string PriorLine)
  > Known = new Dictionary<string, (string, string, string)> {
    ["smex"] = ("Steelmaking Expanded", "0.10.1", "0.10.0"),
    ["ppex"] = ("Pipes and Power Expanded", "0.7.1", "0.7.0"),
  };

  private const string ExlibId = "exlib";

  /// <summary>The known mods present below their <see cref="Known"/> version, or <c>null</c> when there
  /// is none.</summary>
  internal static Finding? Find(ICoreAPI api, string exlibVersion) =>
    Find(
      api.ModLoader,
      exlibVersion,
      ModRoots(api.ModLoader),
      DisabledMods(api)
    );

  /// <summary>Overload against an explicit <paramref name="modRoots"/> set. An enabled mod is judged by its
  /// loaded version, a failed one by its newest copy in the roots that is not in
  /// <paramref name="disabled"/> (a mod id or <c>id@version</c>). The exlib to keep is 0.8.3 when every
  /// outdated mod is on the line just below its <see cref="Known"/> version, 0.7.2 otherwise, and none
  /// when an installed mod depends on a newer one.</summary>
  internal static Finding? Find(
    IModLoader loader,
    string exlibVersion,
    IEnumerable<string> modRoots,
    IReadOnlyCollection<string> disabled
  ) {
    List<ModCopy> installed = Installed(loader, modRoots, disabled);
    var mods = new List<OutdatedMod>();
    bool priorLine = true;
    foreach (var (modId, known) in Known) {
      string?[] versions =
      [
        .. installed.Where(m => m.ModId == modId).Select(m => m.Version),
      ];
      if (versions.Length == 0)
        continue;
      string? newest = versions.Aggregate(
        (a, b) => string.IsNullOrEmpty(a) || IsAtLeast(b, a) ? b : a
      );
      if (IsAtLeast(newest, known.MinVersion))
        continue;
      priorLine &= IsAtLeast(newest, known.PriorLine);
      mods.Add(new OutdatedMod(known.Name, newest, known.MinVersion));
    }
    if (mods.Count == 0)
      return null;
    string kept = priorLine ? "0.8.3" : "0.7.2";
    bool runsOnKept = installed.All(m =>
      m.NeededExlib is null or "" or "*" || IsAtLeast(kept, m.NeededExlib)
    );
    return new Finding(exlibVersion, runsOnKept ? kept : null, mods);
  }

  /// <summary>A mod below the first release that loads beside this version.</summary>
  /// <param name="Name">The name players know the mod by.</param>
  /// <param name="Installed">The installed version; null or empty when its modinfo gives none.</param>
  /// <param name="MinVersion">The first release that loads beside this version.</param>
  internal sealed record OutdatedMod(
    string Name,
    string? Installed,
    string MinVersion
  );

  /// <summary>The outdated mods of one load.</summary>
  /// <param name="ExlibVersion">The version of exlib that runs.</param>
  /// <param name="KeptExlib">The newest exlib the installed versions run on; null when an installed mod
  /// needs a newer one.</param>
  /// <param name="Mods">At least one mod.</param>
  internal sealed record Finding(
    string ExlibVersion,
    string? KeptExlib,
    IReadOnlyList<OutdatedMod> Mods
  ) {
    /// <summary>One line in <paramref name="langCode"/> for a game that goes on. Before the game has
    /// loaded the mods' languages it holds bare keys: a client has them from <c>AssetsLoaded</c>
    /// on.</summary>
    internal string Text(string langCode) =>
      Line(
        langCode,
        Sentences(langCode)
          .Append(Lang.GetL(langCode, ExlibLang.IncompatibleModsRemedy))
      );

    /// <summary>One line in <paramref name="langCode"/> for a server that stops before it opens the
    /// world. A server has the mods' languages from <c>Start</c> on; before that it holds bare
    /// keys.</summary>
    internal string Refusal(string langCode) {
      List<string> sentences = [.. Sentences(langCode)];
      // Ahead of the version needed, which names no mod and so follows its own mod when there are more.
      sentences.Insert(
        Mods.Count == 1 ? 1 : sentences.Count,
        Lang.GetL(langCode, ExlibLang.IncompatibleModsNotOpened)
      );
      return Line(langCode, sentences);
    }

    // Two for each mod: that it does not work, then the version of it that is needed.
    private IEnumerable<string> Sentences(string langCode) =>
      Mods.SelectMany(m =>
        new[]
        {
          Lang.GetL(
            langCode,
            ExlibLang.IncompatibleMod,
            $"{m.Name} {m.Installed}".TrimEnd(),
            ExlibVersion
          ),
          Lang.GetL(langCode, ExlibLang.IncompatibleModNeed, m.MinVersion),
        }
      );

    private string Line(string langCode, IEnumerable<string> sentences) =>
      string.Join(
        " ",
        sentences.Concat(
          KeptExlib == null
            ? []
            : [Lang.GetL(langCode, ExlibLang.IncompatibleModsKeep, KeptExlib)]
        )
      );
  }

  // Every folder the game reads mods from: those of its config and of --addModPath.
  private static IEnumerable<string> ModRoots(IModLoader loader) =>
    loader is ModLoader game ? game.ModSearchPaths : [];

  // The game disables what the client's settings or the server's config list, and keeps no trace of it
  // in the loader. A singleplayer server is handed the client's list.
  private static IReadOnlyCollection<string> DisabledMods(ICoreAPI api) {
    if (api is ICoreClientAPI capi)
      return capi.Settings?.Strings?.Get("disabledMods") ?? [];
    return
      (api as ICoreServerAPI)?.Server?.Config
        is ServerConfig { WorldConfig: { } world }
      && AccessTools
        .Field(typeof(StartServerArgs), "DisabledMods")
        ?.GetValue(world)
        is List<string> disabled
      ? disabled
      : [];
  }

  // Every enabled mod as loaded, then every copy on disk of a mod that is not loaded and not disabled: a
  // failed mod is absent from IModLoader.Mods.
  private static List<ModCopy> Installed(
    IModLoader loader,
    IEnumerable<string> modRoots,
    IReadOnlyCollection<string> disabled
  ) =>
    [
      .. loader.Mods.Select(mod => new ModCopy(
        mod.Info?.ModID,
        mod.Info?.Version,
        mod.Info?.Dependencies?.FirstOrDefault(d => d.ModID == ExlibId)?.Version
      )),
      .. modRoots
        .SelectMany(DiskModInfos)
        .Where(copy =>
          copy.ModId != null
          && !loader.IsModEnabled(copy.ModId)
          && !disabled.Contains(copy.ModId)
          && !disabled.Contains($"{copy.ModId}@{copy.Version}")
        ),
    ];

  // A missing version counts as below the minimum; GameVersion reads an unparsable part as 0.
  private static bool IsAtLeast(string? version, string minVersion) =>
    !string.IsNullOrEmpty(version)
    && GameVersion.IsAtLeastVersion(version, minVersion);

  private sealed record ModCopy(
    string? ModId,
    string? Version,
    string? NeededExlib
  );

  private static IEnumerable<ModCopy> DiskModInfos(string modRoot) {
    if (!Directory.Exists(modRoot))
      yield break;
    foreach (string entry in Directory.EnumerateFileSystemEntries(modRoot)) {
      JObject? info = ModInfoOf(entry);
      if (info != null)
        yield return new ModCopy(
          Text(info, "modid"),
          Text(info, "version"),
          Text(Value(info, "dependencies") as JObject, ExlibId)
        );
    }
  }

  // The game reads the keys of a modinfo in any case.
  private static JToken? Value(JObject? json, string key) =>
    json?.GetValue(key, StringComparison.OrdinalIgnoreCase);

  private static string? Text(JObject? json, string key) =>
    (Value(json, key) as JValue)?.Value?.ToString();

  // The modinfo a folder or zip mod declares; null for anything else.
  private static JObject? ModInfoOf(string entry) {
    try {
      string? json = Directory.Exists(entry)
        ? ReadFolderModInfo(entry)
        : ReadZipModInfo(entry);
      return json == null ? null : JObject.Parse(json);
    } catch {
      return null;
    }
  }

  private static string? ReadFolderModInfo(string folder) {
    string path = Path.Combine(folder, "modinfo.json");
    return File.Exists(path) ? File.ReadAllText(path) : null;
  }

  private static string? ReadZipModInfo(string zipPath) {
    if (!zipPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
      return null;
    using ZipArchive zip = ZipFile.OpenRead(zipPath);
    ZipArchiveEntry? entry = zip.GetEntry("modinfo.json");
    if (entry == null)
      return null;
    using StreamReader reader = new(entry.Open());
    return reader.ReadToEnd();
  }
}

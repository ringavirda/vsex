using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace ExpandedLib.Testing;

/// <summary>
/// Repo-relative path resolution for the tree's layout (<c>mods/&lt;mod&gt;</c>, <c>wiki/pages/&lt;mod&gt;</c>).
/// Every repo path a test or guard needs is resolved here.
/// </summary>
public static class RepoPaths {
  /// <summary>The repository root, resolved as <see cref="DefinitionGoldens.RepoRoot"/> does: up to the
  /// nearest <c>.sln</c>/<c>.slnx</c>/<c>.git</c>, or an override outside a checkout.</summary>
  public static string Root => DefinitionGoldens.RepoRoot();

  // Maps each domain to its owning mod folder, built once from RepoManifest.
  private static readonly Dictionary<string, string> DomainToMod =
    BuildDomainToMod();

  private static Dictionary<string, string> BuildDomainToMod() {
    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (string modId in RepoManifest.Mods.Keys)
      map[modId] = modId;
    foreach ((string domain, string owner) in RepoManifest.Overlays)
      map[domain] = owner;
    return map;
  }

  /// <summary>Registers a domain's owning mod folder; a second call for the same domain replaces
  /// the first.</summary>
  public static void Register(string domain, string modFolder) =>
    DomainToMod[domain] = modFolder;

  /// <summary>The absolute path to a mod's or a sample's folder root, resolved through
  /// <see cref="RepoManifest"/>: <see cref="RepoManifest.Mods"/>, then
  /// <see cref="RepoManifest.Samples"/>, else <c>mods/&lt;id&gt;</c>.</summary>
  public static string Mod(string id) {
    if (RepoManifest.Mods.TryGetValue(id, out string? modPath))
      return modPath;
    if (
      RepoManifest.Samples.TryGetValue(id, out RepoManifest.SampleEntry sample)
    )
      return sample.Path;
    return Path.Combine(Root, "mods", id);
  }

  /// <summary>The folder of an exlib mod for a repository that holds none: <c>exlib</c> in the test output, which the
  /// ExpandedLib.Testing package copies there, else the <c>lib/src/ExpandedLib</c> of the checkout this harness was
  /// built beside, which a Release build does not name; null when neither holds exlib's assets.</summary>
  internal static string? ExlibSource =>
    ExlibFolder(
      AppContext.BaseDirectory,
      typeof(RepoPaths)
        .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "ExlibSource")
        ?.Value
    );

  // The first of <output>/exlib and builtBeside that holds assets/exlib; null when neither does.
  internal static string? ExlibFolder(string output, string? builtBeside) =>
    new[] { Path.Combine(output, "exlib"), builtBeside }
      .Where(f => !string.IsNullOrEmpty(f))
      .Select(f => Path.GetFullPath(f!))
      .FirstOrDefault(f =>
        Directory.Exists(Path.Combine(f, "assets", "exlib"))
      );

  /// <summary>The asset folder of the exlib mod: the one <paramref name="assetsOf"/> finds when it exists, else that of
  /// <see cref="ExlibSource"/>. With neither it is the first, which need not exist.</summary>
  /// <param name="assetsOf">A domain's asset folder; null for <see cref="Assets"/>.</param>
  internal static string ExlibAssets(Func<string, string>? assetsOf = null) {
    string assets = (assetsOf ?? Assets)("exlib");
    return !Directory.Exists(assets) && ExlibSource is { } source
      ? Path.Combine(source, "assets", "exlib")
      : assets;
  }

  /// <summary>The absolute path to a domain's packaged asset tree,
  /// <c>&lt;mod or sample path&gt;/assets/&lt;domain&gt;</c>. An unknown domain falls back to
  /// <c>mods/&lt;domain&gt;</c>, not an exception.</summary>
  public static string Assets(string domain) =>
    Path.Combine(Mod(Owner(domain)), "assets", domain);

  // The id of the mod or sample that ships domain.
  internal static string Owner(string domain) =>
    DomainToMod.TryGetValue(domain, out string? registered)
      ? registered
      : domain;

  /// <summary>The absolute path to a mod's wiki pages, <c>&lt;Root&gt;/wiki/pages/&lt;modId&gt;</c>; the
  /// library's own are under <c>exlib</c>. The folder need not exist.</summary>
  public static string Wiki(string modId) =>
    Path.Combine(Root, "wiki", "pages", modId);

  /// <summary>The absolute path to a mod's English handbook folder,
  /// <c>&lt;Assets(modId)&gt;/handbook/en</c>. The folder need not exist.</summary>
  public static string Handbook(string modId) =>
    Path.Combine(Assets(modId), "handbook", "en");

  /// <summary>The absolute path to <paramref name="id"/>'s source folder: <c>&lt;mod path&gt;/src</c> when
  /// that directory exists, else the mod path itself.</summary>
  public static string Src(string id) {
    string modPath = Mod(id);
    string srcPath = Path.Combine(modPath, "src");
    return Directory.Exists(srcPath) ? srcPath : modPath;
  }

  // The folder of a tests folder's data, such as goldens: <tests>/Data/<name> when it exists, else <tests>/<name>,
  // which need not exist.
  internal static string TestData(string tests, string name) {
    string data = Path.Combine(tests, "Data", name);
    return Directory.Exists(data) ? data : Path.Combine(tests, name);
  }

  /// <summary>Every packaged asset-domain directory under any mod or sample:
  /// <c>mods/*/assets/*</c> and <c>samples/*/assets/*</c>.</summary>
  public static IReadOnlyList<string> AllAssetTrees() {
    IEnumerable<string> roots = RepoManifest.Mods.Values.Concat(
      RepoManifest.Samples.Values.Select(s => s.Path)
    );

    return roots
      .Select(root => Path.Combine(root, "assets"))
      .Where(Directory.Exists)
      .SelectMany(Directory.EnumerateDirectories)
      .OrderBy(p => p, StringComparer.Ordinal)
      .ToList();
  }
}

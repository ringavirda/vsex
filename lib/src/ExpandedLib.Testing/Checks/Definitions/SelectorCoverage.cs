using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Util;

namespace ExpandedLib.Testing;

/// <summary>The two selector families anchored on an emitted block code: <c>shapeByType</c> and the
/// handbook's <c>groupBy</c>.</summary>
public static class SelectorCoverage {
  /// <summary>Checks one golden blocktype against both selector rules, qualifying a domainless
  /// selector with the golden's own before matching. A plain <c>shape</c> beside the map draws every variant no
  /// pattern matches, so such a blocktype has none to report.</summary>
  public static (
    IReadOnlyList<string> shapeByType,
    IReadOnlyList<string> groupBy
  ) Check(string goldenBlocktypePath) {
    var shapeByType = new List<string>();
    var groupBy = new List<string>();

    using JsonDocument doc = Parse(goldenBlocktypePath);
    JsonElement root = doc.RootElement;
    if (root.ValueKind != JsonValueKind.Object)
      return (shapeByType, groupBy);

    JsonElement shapes = ShapeByType(root);
    if (
      shapes.ValueKind == JsonValueKind.Object
      && !root.TryGetProperty("shape", out _)
    ) {
      var patterns = shapes.EnumerateObject().Select(p => p.Name).ToList();
      var unmatched = BlockCodes(root)
        .Where(code => !patterns.Any(pat => WildcardUtil.Match(pat, code)))
        .ToList();
      if (unmatched.Count > 0)
        shapeByType.Add(
          $"{goldenBlocktypePath}: {unmatched.Count} variant(s) match no shape pattern "
            + $"[{string.Join(", ", patterns)}]: {string.Join(", ", unmatched.Take(6))}"
        );
    }

    var selectors = HandbookGroups(root);
    if (selectors.Count > 0) {
      string domain = DomainOf(goldenBlocktypePath);
      IReadOnlyList<string> corpus = QualifiedCodes(domain);
      var unmatched = selectors
        .Where(sel => {
          string qualified = sel.Contains(':') ? sel : $"{domain}:{sel}";
          return !corpus.Any(code => WildcardUtil.Match(qualified, code));
        })
        .ToList();
      if (unmatched.Count > 0)
        groupBy.Add(
          $"{goldenBlocktypePath}: {unmatched.Count} handbook groupBy selector(s) match no shipped "
            + $"block code (resolved against domain {domain}): {string.Join(", ", unmatched)}"
        );
    }

    return (shapeByType, groupBy);
  }

  /// <summary>Every golden blocktype JSON <paramref name="domain"/> ships, then every blocktype file
  /// of its asset folder, repo-relative and forward-slashed. The goldens are those in the tests folder
  /// (<c>Data/goldens</c>, else <c>goldens</c>) of the mod or sample that ships the domain; where that holds none, those of the manifest's test
  /// projects.</summary>
  [CheckHelper("lists a domain's blocktype files, which Check reads")]
  public static IReadOnlyList<string> GoldenBlocktypes(string domain) {
    string root = RepoPaths.Root;
    return
    [
      .. GoldenFolders(domain)
        .Append(Path.Combine(RepoPaths.Assets(domain), "blocktypes"))
        .Where(Directory.Exists)
        .SelectMany(folder =>
          Directory
            .EnumerateFiles(folder, "*.json", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
        )
        .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')),
    ];
  }

  // Each <domain>/blocktypes folder of goldens read for the domain; a listed folder need not exist.
  private static IEnumerable<string> GoldenFolders(string domain) {
    string Of(string tests) =>
      Path.Combine(RepoPaths.TestData(tests, "goldens"), domain, "blocktypes");
    string owner = RepoPaths.Owner(domain);
    string own = Of(
      RepoManifest.Samples.TryGetValue(
        owner,
        out RepoManifest.SampleEntry sample
      )
        ? sample.Tests
        : Path.Combine(RepoPaths.Mod(owner), "tests")
    );
    return Directory.Exists(own) ? [own] : RepoManifest.Tests.Select(Of);
  }

  // Built once per domain and cached.
  private static readonly ConcurrentDictionary<
    string,
    IReadOnlyList<string>
  > _qualifiedCodesByDomain = new();

  private static IReadOnlyList<string> QualifiedCodes(string domain) =>
    _qualifiedCodesByDomain.GetOrAdd(domain, ComputeQualifiedCodes);

  private static IReadOnlyList<string> ComputeQualifiedCodes(string domain) {
    var codes = new List<string>();
    foreach (string path in GoldenBlocktypes(domain)) {
      using JsonDocument doc = Parse(path);
      foreach (string code in BlockCodes(doc.RootElement))
        codes.Add($"{domain}:{code}");
    }
    return codes;
  }

  /// <summary>The <c>shapeByType</c> map a blocktype declares (either casing), or a default element when
  /// it declares none.</summary>
  private static JsonElement ShapeByType(JsonElement root) {
    foreach (JsonProperty p in root.EnumerateObject())
      if (p.NameEquals("shapebytype") || p.NameEquals("shapeByType"))
        return p.Value;
    return default;
  }

  /// <summary>The <c>attributes.handbook.groupBy</c> selectors a blocktype declares, or empty.</summary>
  private static List<string> HandbookGroups(JsonElement root) {
    if (
      root.ValueKind != JsonValueKind.Object
      || !root.TryGetProperty("attributes", out JsonElement attrs)
      || !attrs.TryGetProperty("handbook", out JsonElement handbook)
      || !handbook.TryGetProperty("groupBy", out JsonElement groups)
      || groups.ValueKind != JsonValueKind.Array
    )
      return [];

    return [.. groups.EnumerateArray().Select(g => g.GetString() ?? "")];
  }

  // goldens/<domain>/blocktypes/... or assets/<domain>/blocktypes/... - the JSON carries the bare code, not the domain.
  private static string DomainOf(string repoRelativePath) {
    string[] parts = repoRelativePath.Split('/');
    int i = Array.FindIndex(parts, p => p is "goldens" or "assets");
    return i >= 0 && i + 1 < parts.Length ? parts[i + 1] : "";
  }

  /// <summary>Every full block code the definition's variant groups produce, less the codes its
  /// <c>skipVariants</c> wildcards match, which the loader never registers.</summary>
  private static IEnumerable<string> BlockCodes(JsonElement root) {
    string code = root.TryGetProperty("code", out JsonElement c)
      ? c.GetString() ?? ""
      : "";
    if (code.Length == 0)
      yield break;

    var axes = new List<string[]>();
    if (root.TryGetProperty("variantgroups", out JsonElement groups))
      foreach (JsonElement g in groups.EnumerateArray()) {
        if (g.TryGetProperty("states", out JsonElement states))
          axes.Add([
            .. states.EnumerateArray().Select(s => s.GetString() ?? ""),
          ]);
        else
          // The only loadFromProperties in use is the horizontal orientation.
          axes.Add(["north", "south", "east", "west"]);
      }

    IEnumerable<string> codes = [code];
    foreach (string[] axis in axes)
      codes = codes.SelectMany(prefix => axis.Select(v => prefix + "-" + v));
    var skips = new List<string>();
    if (
      root.TryGetProperty("skipVariants", out JsonElement skipped)
      && skipped.ValueKind == JsonValueKind.Array
    )
      skips.AddRange(skipped.EnumerateArray().Select(s => s.GetString() ?? ""));
    foreach (string full in codes)
      if (!skips.Any(skip => WildcardUtil.Match(skip, full)))
        yield return full;
  }

  private static JsonDocument Parse(string repoRelativePath) =>
    JsonDocument.Parse(
      File.ReadAllText(Path.Combine(RepoPaths.Root, repoRelativePath)),
      new JsonDocumentOptions {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
      }
    );
}

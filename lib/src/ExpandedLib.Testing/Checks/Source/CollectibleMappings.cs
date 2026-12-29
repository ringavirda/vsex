using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ExpandedLib.Testing;

/// <summary>Guards schematic pastes: a block entity or block entity behaviour that saves an
/// <c>ItemStack</c> overrides both <c>OnStoreCollectibleMappings</c> and
/// <c>OnLoadCollectibleMappings</c>, since a saved stack carries its collectible's runtime id, not its
/// code; and a stack mapped with <c>FixMapping</c> is handed to its collectible's
/// <c>OnLoadCollectibleMappings</c> too, which maps what the stack holds and restarts its clocks.</summary>
public static class CollectibleMappings {
  private static readonly Regex Entity = new(
    @"\bclass\s+(?:(?:BlockEntity|BEBehavior)\w*|\w+(?:<[^>]*>)?(?:\([^)]*\))?\s*:\s*(?:Ex)?BlockEntity(?:Behavior|Container)?\b)",
    RegexOptions.Compiled
  );

  private static readonly Regex Declared = new(
    @"\b(?:class|struct)\s+(\w+)",
    RegexOptions.Compiled
  );

  private static readonly Regex TreeWriter = new(
    @"\bvoid\s+\w+\(\s*ITreeAttribute\b",
    RegexOptions.Compiled
  );

  private static readonly Regex Store = new(
    @"override\s+void\s+OnStoreCollectibleMappings\b",
    RegexOptions.Compiled
  );

  private static readonly Regex Load = new(
    @"override\s+void\s+OnLoadCollectibleMappings\b",
    RegexOptions.Compiled
  );

  private static readonly Regex Fixed = new(
    @"\.FixMapping\s*\(",
    RegexOptions.Compiled
  );

  private static readonly Regex HandedOn = new(
    @"\bCollectible\??\s*\.\s*OnLoadCollectibleMappings\s*\(",
    RegexOptions.Compiled
  );

  // Writers judged by their own write call, or mapped by the base classes that hold them.
  private static readonly string[] NamedByCall =
  [
    "ExBlockState",
    "MoltenCharge",
    "MoltenContents",
    "MoltenHold",
  ];

  /// <summary>The C# sources of each mod folder: <c>src</c> under it when present, else the folder
  /// itself. Build output and generated files are left out.</summary>
  /// <param name="modFolders">Absolute paths of mod folders.</param>
  /// <returns>Each source as its path under <see cref="RepoPaths.Root"/>, with forward slashes, and
  /// its text.</returns>
  /// <exception cref="DirectoryNotFoundException">A folder does not exist.</exception>
  [CheckHelper("reads the sources the check judges")]
  public static IEnumerable<(string Relative, string Text)> Sources(
    IEnumerable<string> modFolders
  ) {
    foreach (string mod in modFolders) {
      string src = Path.Combine(mod, "src");
      foreach (
        string path in Directory.EnumerateFiles(
          Directory.Exists(src) ? src : mod,
          "*.cs",
          SearchOption.AllDirectories
        )
      ) {
        string relative = Path.GetRelativePath(RepoPaths.Root, path)
          .Replace('\\', '/');
        if (
          relative.Contains("/bin/", StringComparison.Ordinal)
          || relative.Contains("/obj/", StringComparison.Ordinal)
          || relative.EndsWith(".g.cs", StringComparison.Ordinal)
        )
          continue;
        yield return (relative, File.ReadAllText(path));
      }
    }
  }

  /// <summary>Each file of <paramref name="files"/> that declares a block entity or behaviour,
  /// saves a stack, and does not override both mapping methods; and each file, of any kind, that
  /// calls <c>FixMapping</c> more times than it calls <c>Collectible.OnLoadCollectibleMappings</c>.</summary>
  /// <remarks>A file saves a stack when it calls <c>SetItemstack</c>, <c>MoltenContents.Write</c>, <c>MoltenHoldKeys.OfStack</c> or
  /// <c>MoltenCharge</c>'s <c>ToTree</c>, builds an <c>ItemstackAttribute</c>, or holds a type of
  /// another file of <paramref name="files"/> that calls <c>SetItemstack</c> and writes to an
  /// <c>ITreeAttribute</c>. Judged by file: an override that leaves one of the file's stacks out is
  /// not seen.</remarks>
  /// <param name="files">Sources as their relative path and text.</param>
  /// <returns>The offenders' relative paths, in input order.</returns>
  public static IReadOnlyList<string> UnmappedStacks(
    IEnumerable<(string Relative, string Text)> files
  ) {
    List<(string Relative, string Text)> read = [.. files];
    Regex[] held =
    [
      .. read.Where(f =>
          !Entity.IsMatch(f.Text)
          && f.Text.Contains("SetItemstack(")
          && TreeWriter.IsMatch(f.Text)
        )
        .SelectMany(f => Declared.Matches(f.Text))
        .Select(m => m.Groups[1].Value)
        .Except(NamedByCall)
        .Select(name => new Regex($@"\bnew\s+{name}\s*\(|\b{name}\??\s+_\w+")),
    ];
    return
    [
      .. read.Where(f =>
          Fixed.Count(f.Text) > HandedOn.Count(f.Text)
          || Entity.IsMatch(f.Text)
            && (StoresAStack(f.Text) || held.Any(h => h.IsMatch(f.Text)))
            && !(Store.IsMatch(f.Text) && Load.IsMatch(f.Text))
        )
        .Select(f => f.Relative),
    ];
  }

  private static bool StoresAStack(string text) =>
    text.Contains("SetItemstack(")
    || text.Contains("new ItemstackAttribute(")
    || text.Contains("MoltenContents.Write(")
    || text.Contains("MoltenHoldKeys.OfStack(")
    || (text.Contains("MoltenCharge") && text.Contains(".ToTree("));
}

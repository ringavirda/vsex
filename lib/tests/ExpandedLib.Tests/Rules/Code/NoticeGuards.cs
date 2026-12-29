using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>A tracked PNG that is byte for byte one of the game's textures is named in
/// <c>NOTICE</c>, on a line of its own. A texture edited from one of the game's is not found.
/// </summary>
[Trait("Needs", "checkout")]
public class NoticeGuards {
  /// <summary>The <paramref name="pictures"/> that copy a game texture and that
  /// <paramref name="notice"/> does not name.</summary>
  /// <param name="pictures">Repository-relative paths with forward slashes, and each file's bytes.
  /// </param>
  /// <param name="gameHashes">The <see cref="Hash"/> of every game texture.</param>
  /// <param name="notice">The text of <c>NOTICE</c>.</param>
  /// <returns>The paths in the order given.</returns>
  public static IReadOnlyList<string> Unlisted(
    IEnumerable<(string Path, byte[] Bytes)> pictures,
    IReadOnlySet<string> gameHashes,
    string notice
  ) {
    var named = notice.Split('\n').Select(l => l.Trim()).ToHashSet();
    return
    [
      .. pictures
        .Where(p =>
          gameHashes.Contains(Hash(p.Bytes)) && !named.Contains(p.Path)
        )
        .Select(p => p.Path),
    ];
  }

  /// <summary>The SHA-256 of <paramref name="bytes"/> in upper-case hex.</summary>
  public static string Hash(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes));

  private static IReadOnlyList<string> TrackedPictures() {
    using var git = Process.Start(
      new ProcessStartInfo("git", ["ls-files", "-z", "--", "*.png"]) {
        WorkingDirectory = RepoPaths.Root,
        RedirectStandardOutput = true,
      }
    )!;
    string listed = git.StandardOutput.ReadToEnd();
    git.WaitForExit();
    Assert.Equal(0, git.ExitCode);
    return Premise.NotEmpty(
      listed.Split('\0', StringSplitOptions.RemoveEmptyEntries),
      "tracked pictures"
    );
  }

  // A server install carries no block textures, so there is nothing to compare with.
  [SkippableFact]
  public void Every_copied_game_texture_is_named_in_the_notice() {
    string assets = Path.Combine(
      VsAssemblyResolver.InstallPath
        ?? throw new InvalidOperationException("No game install found."),
      "assets"
    );
    Skip.IfNot(
      Directory.Exists(Path.Combine(assets, "survival", "textures", "block")),
      "the game install has no textures"
    );
    var gameHashes = Directory
      .EnumerateFiles(assets, "*.png", SearchOption.AllDirectories)
      .Select(f => Hash(File.ReadAllBytes(f)))
      .ToHashSet();

    Assert.Empty(
      Unlisted(
        TrackedPictures()
          .Select(p => (p, File.ReadAllBytes(Path.Combine(RepoPaths.Root, p)))),
        gameHashes,
        File.ReadAllText(Path.Combine(RepoPaths.Root, "NOTICE"))
      )
    );
  }

  // Fails when Unlisted passes an unnamed copy, takes a picture of our own for one, or counts a
  // path that only stands inside a longer line as named.
  [Fact]
  [PlantedDefect(typeof(NoticeGuards), nameof(Unlisted))]
  public void A_planted_copy_is_named() {
    (string, byte[])[] pictures =
    [
      ("a/listed.png", [1]),
      ("a/unlisted.png", [1]),
      ("a/ours.png", [2]),
      ("a/mentioned.png", [1]),
    ];

    Assert.Equal(
      ["a/unlisted.png", "a/mentioned.png"],
      Unlisted(
        pictures,
        new HashSet<string> { Hash([1]) },
        "Copies\r\n\r\na/listed.png\r\nnot a/mentioned.png\r\n"
      )
    );
  }
}

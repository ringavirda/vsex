using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A mod ships <c>assets/&lt;domain&gt;/lang</c> only under its own domain or <c>game</c>: a mod's file at
/// another domain's path replaces that mod's lang file at asset load, so keys for exlib go into its own lang under the
/// <c>exlib:</c> prefix. <c>game</c> holds vanilla name overrides, which the game's translation service merges.</summary>
public class ForeignLangFolderGuards {
  // Fails when a mod under mods/ ships assets/<d>/lang for a d that is not its folder name or game (mutation: an
  // assets/exlib/lang or assets/siex/lang folder in iiex).
  [Fact]
  public void No_mod_ships_another_mods_lang_folder() {
    string[] modDirs = Directory.GetDirectories(
      Path.Combine(RepoPaths.Root, "mods")
    );
    string[] shipped =
    [
      .. modDirs.SelectMany(m =>
        Directory
          .GetDirectories(Path.Combine(m, "assets"))
          .Where(d =>
            Path.GetFileName(d) != Path.GetFileName(m)
            && Path.GetFileName(d) != "game"
          )
          .Select(d => Path.Combine(d, "lang"))
          .Where(Directory.Exists)
      ),
    ];

    Assert.NotEmpty(modDirs);
    Assert.True(
      shipped.Length == 0,
      "ships a foreign lang folder: " + string.Join(", ", shipped)
    );
  }
}

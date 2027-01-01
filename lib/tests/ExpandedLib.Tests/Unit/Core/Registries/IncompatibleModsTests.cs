using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Registries;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.Common;
using Vintagestory.Server;
using Xunit;

namespace ExpandedLib.Tests.Registries;

public class IncompatibleModsTests {
  private static IModLoader LoaderWith(
    params (string Id, string Version)[] loaded
  ) => LoaderNeeding([.. loaded.Select(m => (m.Id, m.Version, ""))]);

  // Each mod with the exlib it depends on; none when it is empty.
  private static IModLoader LoaderNeeding(
    params (string Id, string Version, string Exlib)[] loaded
  ) {
    var loader = Substitute.For<IModLoader>();
    loader
      .IsModEnabled(Arg.Any<string>())
      .Returns(call => loaded.Any(m => m.Id == call.Arg<string>()));
    var mods = new List<Mod>();
    foreach (var (id, version, exlib) in loaded) {
      var mod = Substitute.For<Mod>();
      typeof(Mod)
        .GetProperty("Info")!
        .SetValue(
          mod,
          new ModInfo {
            ModID = id,
            Version = version,
            Dependencies =
              exlib.Length > 0 ? [new ModDependency("exlib", exlib)] : [],
          }
        );
      loader.GetMod(id).Returns(mod);
      mods.Add(mod);
    }
    loader.Mods.Returns(mods);
    return loader;
  }

  // One folder mod, or one zip mod when fileName ends in .zip, declaring modid, version and exlib.
  private static void PutOnDisk(
    string root,
    string fileName,
    string modId,
    string version,
    string exlib = "*"
  ) {
    string json =
      $$"""{"modid":"{{modId}}","version":"{{version}}","Dependencies":{"exlib":"{{exlib}}"} }""";
    string path = Path.Combine(root, fileName);
    if (!fileName.EndsWith(".zip")) {
      Directory.CreateDirectory(path);
      File.WriteAllText(Path.Combine(path, "modinfo.json"), json);
      return;
    }
    using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
    using var writer = new StreamWriter(zip.CreateEntry("modinfo.json").Open());
    writer.Write(json);
  }

  // The finding on one line: each mod's installed version -> the one it needs, then the exlib to keep.
  private static string? Found(
    IModLoader loader,
    string exlibVersion,
    string[] roots,
    params string[] disabled
  ) =>
    IncompatibleMods.Find(loader, exlibVersion, roots, disabled) is { } found
      ? $"exlib {found.ExlibVersion}: "
        + string.Join(
          ", ",
          found.Mods.Select(m =>
            $"{m.Name} {m.Installed} -> {m.Name} {m.MinVersion}"
          )
        )
        + $"; keep exlib {found.KeptExlib ?? "none"}"
      : null;

  // The loader's constructor asks for the game's whole Lib folder, to compile source mods.
  private static void Set(ModLoader loader, string field, object value) =>
    typeof(ModLoader)
      .GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!
      .SetValue(loader, value);

  private static string TempRoot() =>
    Directory.CreateTempSubdirectory("exlib-incompatible-mods-test-").FullName;

  [Fact]
  public void Nothing_enabled_means_no_message() =>
    Assert.Null(Found(LoaderWith(("iiex", "0.1.0")), "0.8.0", []));

  [Fact]
  public void Both_old_mods_are_named_with_the_versions_to_install() {
    string? msg = Found(
      LoaderWith(("smex", "0.9.8"), ("ppex", "0.6.8")),
      "0.8.0",
      []
    );
    Assert.NotNull(msg);
    Assert.StartsWith("exlib 0.8.0:", msg);
    Assert.Contains("Steelmaking Expanded 0.9.8 ->", msg);
    Assert.Contains("-> Steelmaking Expanded 0.10.1", msg);
    Assert.Contains("-> Pipes and Power Expanded 0.7.1", msg);
    Assert.Contains("exlib 0.7.2", msg);
  }

  // Fails when the ppex floor stays at 0.7.0: the posted 0.7.0 build is accepted.
  [Fact]
  public void The_posted_ppex_and_smex_are_named_and_told_to_keep_exlib_0_8_3() {
    string? msg = Found(
      LoaderWith(("ppex", "0.7.0"), ("smex", "0.10.0")),
      "0.8.4",
      []
    );
    Assert.NotNull(msg);
    Assert.Contains("-> Pipes and Power Expanded 0.7.1", msg);
    Assert.Contains("-> Steelmaking Expanded 0.10.1", msg);
    Assert.Contains("keep exlib 0.8.3", msg);
  }

  // Fails when the smex floor stays at 0.10.0, with ppex current.
  [Fact]
  public void The_posted_smex_alone_is_named() {
    string? msg = Found(
      LoaderWith(("ppex", "0.7.1"), ("smex", "0.10.0")),
      "0.8.4",
      []
    );
    Assert.Contains("-> Steelmaking Expanded 0.10.1", msg);
    Assert.DoesNotContain("Pipes", msg);
  }

  // Fails when the kept version is not chosen per line: ppex 0.6.9 is told 0.8.3.
  [Fact]
  public void A_mod_from_the_older_line_is_told_to_keep_exlib_0_7_2() {
    string? msg = Found(LoaderWith(("ppex", "0.6.9")), "0.8.4", []);
    Assert.Contains("keep exlib 0.7.2", msg);
  }

  // Fails when one mod on the prior line decides for all: smex 0.9.8 needs 0.7.2 beside ppex 0.7.0.
  [Fact]
  public void One_mod_from_the_older_line_among_posted_ones_keeps_exlib_0_7_2() {
    string? msg = Found(
      LoaderWith(("ppex", "0.7.0"), ("smex", "0.9.8")),
      "0.8.4",
      []
    );
    Assert.Contains("keep exlib 0.7.2", msg);
  }

  // Fails when the disk copy's version is not read for the kept version: a zip of 0.7.0 is told 0.7.2.
  [Fact]
  public void The_posted_ppex_on_disk_only_is_told_to_keep_exlib_0_8_3() {
    string root = TempRoot();
    try {
      PutOnDisk(root, "ppex_0.7.0.zip", "ppex", "0.7.0");

      string? msg = Found(LoaderWith(), "0.8.4", [root]);
      Assert.Contains("keep exlib 0.8.3", msg);
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  [Fact]
  public void One_old_mod_is_named_alone() {
    string? msg = Found(
      LoaderWith(("ppex", "0.6.8"), ("smex", "0.10.1")),
      "0.8.0",
      []
    );
    Assert.Contains("Pipes and Power Expanded", msg);
    Assert.DoesNotContain("Steelmaking", msg);
  }

  // Fails when the version is ignored: every loaded ppex or smex is refused.
  [Theory]
  [InlineData("ppex", "0.7.1")]
  [InlineData("smex", "0.10.1")]
  public void A_ported_version_loaded_is_accepted(
    string modId,
    string version
  ) => Assert.Null(Found(LoaderWith((modId, version)), "0.8.0", []));

  // A failed load is absent from the loader; its copy on disk still names the version to install.
  [Theory]
  [InlineData("ppex", "ppex", "0.6.8", "-> Pipes and Power Expanded 0.7.1")]
  [InlineData("smex", "smex", "0.9.8", "-> Steelmaking Expanded 0.10.1")]
  [InlineData(
    "ppex",
    "ppex_0.6.8.zip",
    "0.6.8",
    "-> Pipes and Power Expanded 0.7.1"
  )]
  [InlineData(
    "smex",
    "smex_0.9.8.zip",
    "0.9.8",
    "-> Steelmaking Expanded 0.10.1"
  )]
  public void An_old_version_on_disk_only_is_refused(
    string modId,
    string fileName,
    string version,
    string named
  ) {
    string root = TempRoot();
    try {
      PutOnDisk(root, fileName, modId, version);

      string? msg = Found(LoaderWith(), "0.8.0", [root]);
      Assert.NotNull(msg);
      Assert.Contains(named, msg);
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when the disk is read before the loaded version: the old zip would refuse the mod.
  [Theory]
  [InlineData("ppex", "0.6.8", "0.7.1")]
  [InlineData("smex", "0.9.8", "0.10.1")]
  public void An_old_zip_beside_a_loaded_ported_version_is_accepted(
    string modId,
    string oldVersion,
    string loadedVersion
  ) {
    string root = TempRoot();
    try {
      PutOnDisk(root, $"{modId}_{oldVersion}.zip", modId, oldVersion);

      Assert.Null(Found(LoaderWith((modId, loadedVersion)), "0.8.0", [root]));
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when any old copy on disk refuses the mod rather than the newest.
  [Fact]
  public void A_ported_copy_on_disk_beside_an_old_one_is_accepted() {
    string root = TempRoot();
    try {
      PutOnDisk(root, "ppex_0.6.8.zip", "ppex", "0.6.8");
      PutOnDisk(root, "ppex_0.7.1.zip", "ppex", "0.7.1");

      Assert.Null(Found(LoaderWith(), "0.8.0", [root]));
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when the first copy found on disk is named in place of the newest.
  [Fact]
  public void The_newest_of_the_old_copies_on_disk_is_the_installed_version() {
    string root = TempRoot();
    try {
      PutOnDisk(root, "a.zip", "ppex", "0.6.8");
      PutOnDisk(root, "b.zip", "ppex", "0.7.0");
      PutOnDisk(root, "c.zip", "ppex", "0.6.9");

      string? msg = Found(LoaderWith(), "0.8.4", [root]);
      Assert.Contains("Pipes and Power Expanded 0.7.0 ->", msg);
      Assert.Contains("keep exlib 0.8.3", msg);
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when a copy without a version reaches GameVersion beside another copy.
  [Fact]
  public void A_copy_without_a_version_gives_way_to_one_that_has_it() {
    string root = TempRoot();
    try {
      PutOnDisk(root, "a.zip", "ppex", "");
      PutOnDisk(root, "b", "ppex", "0.7.0");
      PutOnDisk(root, "c.zip", "ppex", "");

      Assert.Contains(
        "Pipes and Power Expanded 0.7.0 ->",
        Found(LoaderWith(), "0.8.4", [root])
      );
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when only the two standard Mods folders are read: a server may name others.
  [Fact]
  public void A_failed_mod_is_found_in_every_folder_the_game_reads_mods_from() {
    string root = TempRoot();
    try {
      PutOnDisk(root, "ppex_0.6.8.zip", "ppex", "0.6.8");
      var loader = (ModLoader)
        RuntimeHelpers.GetUninitializedObject(typeof(ModLoader));
      Set(loader, "<ModSearchPaths>k__BackingField", new[] { root });
      Set(loader, "loadedMods", new Dictionary<string, ModContainer>());

      var api = Substitute.For<ICoreAPI>();
      api.ModLoader.Returns(loader);

      Assert.Equal(
        "0.6.8",
        Assert.Single(IncompatibleMods.Find(api, "0.10.0")!.Mods).Installed
      );
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when a missing version reaches GameVersion, which throws on an empty string.
  [Fact]
  public void A_loaded_mod_without_a_version_is_refused() =>
    Assert.NotNull(Found(LoaderWith(("ppex", "")), "0.8.0", []));

  [Fact]
  public void An_unrelated_mod_folder_is_ignored() {
    string root = TempRoot();
    try {
      PutOnDisk(root, "iiex", "iiex", "0.1.0");

      Assert.Null(Found(LoaderWith(), "0.8.0", [root]));
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when the exlib another mod depends on is not read, or is compared against the wrong side.
  [Theory]
  [InlineData("0.7.0", "0.9.0", "none")]
  [InlineData("0.7.0", "0.10.0-dev.1", "none")]
  [InlineData("0.7.0", "0.8.3", "0.8.3")]
  [InlineData("0.6.8", "0.8.3", "none")]
  [InlineData("0.7.0", "*", "0.8.3")]
  [InlineData("0.7.0", "", "0.8.3")]
  public void No_older_exlib_is_advised_when_a_loaded_mod_needs_a_newer_one(
    string ppex,
    string neededExlib,
    string kept
  ) =>
    Assert.EndsWith(
      $"keep exlib {kept}",
      Found(
        LoaderNeeding(("ppex", ppex, "0.7.2"), ("iiex", "0.8.0", neededExlib)),
        "0.10.0",
        []
      )
    );

  // Fails when only the loaded mods are asked: the game has already refused this one.
  [Fact]
  public void A_mod_the_game_refused_still_needs_its_exlib() {
    string root = TempRoot();
    try {
      PutOnDisk(root, "ppex.zip", "ppex", "0.7.0", "0.8.3");
      PutOnDisk(root, "bbm.zip", "bbm", "1.0.0", "0.11.0");

      Assert.EndsWith("exlib none", Found(LoaderWith(), "0.10.0", [root]));
      Assert.EndsWith(
        "exlib 0.8.3",
        Found(LoaderWith(), "0.10.0", [root], "bbm")
      );
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when a disabled copy is named, by its id or by its id and version.
  [Fact]
  public void A_disabled_mod_is_not_named() {
    string root = TempRoot();
    try {
      PutOnDisk(root, "ppex.zip", "ppex", "0.6.8");
      PutOnDisk(root, "smex.zip", "smex", "0.10.0");

      Assert.Null(Found(LoaderWith(), "0.10.0", [root], "ppex", "smex@0.10.0"));
      string? msg = Found(
        LoaderWith(),
        "0.10.0",
        [root],
        "ppex@0.6.8",
        "smex@0.9.8"
      );
      Assert.Contains("Steelmaking Expanded 0.10.0", msg);
      Assert.DoesNotContain("Pipes", msg);
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  // Fails when either side's own list of disabled mods is not read.
  [Theory]
  [InlineData(EnumAppSide.Server)]
  [InlineData(EnumAppSide.Client)]
  public void The_games_own_list_of_disabled_mods_is_read(EnumAppSide side) {
    string root = TempRoot();
    try {
      PutOnDisk(root, "ppex.zip", "ppex", "0.6.8");
      var loader = (ModLoader)
        RuntimeHelpers.GetUninitializedObject(typeof(ModLoader));
      Set(loader, "<ModSearchPaths>k__BackingField", new[] { root });
      Set(loader, "loadedMods", new Dictionary<string, ModContainer>());
      var disabled = new List<string>();

      Assert.NotNull(
        IncompatibleMods.Find(ApiOf(side, loader, disabled), "0.10.0")
      );
      disabled.Add("ppex@0.6.8");
      Assert.Null(
        IncompatibleMods.Find(ApiOf(side, loader, disabled), "0.10.0")
      );
    } finally {
      Directory.Delete(root, recursive: true);
    }
  }

  private static ICoreAPI ApiOf(
    EnumAppSide side,
    IModLoader loader,
    List<string> disabled
  ) {
    ICoreAPI api;
    if (side == EnumAppSide.Client) {
      var client = Substitute.For<ICoreClientAPI>();
      client
        .Settings.Strings.Get("disabledMods", Arg.Any<List<string>>())
        .Returns(disabled);
      api = client;
    } else {
      var world = new StartServerArgs();
      typeof(StartServerArgs)
        .GetField(
          "DisabledMods",
          BindingFlags.NonPublic | BindingFlags.Instance
        )!
        .SetValue(world, disabled);
      var config = new ServerConfig { WorldConfig = world };
      var server = Substitute.For<ICoreServerAPI>();
      server.Server.Config.Returns(config);
      api = server;
    }
    api.ModLoader.Returns(loader);
    return api;
  }
}

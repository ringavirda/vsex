using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.Common;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The harness loads and records files in one order, whatever order the file system lists them
/// in.</summary>
[Collection("ItemViews")]
public class LoadOrderTests {
  private sealed class ReversedOrigin(IAssetOrigin inner) : IAssetOrigin {
    public string OriginPath => inner.OriginPath;

    public void LoadAsset(IAsset asset) => inner.LoadAsset(asset);

    public bool TryLoadAsset(IAsset asset) => inner.TryLoadAsset(asset);

    public List<IAsset> GetAssets(
      AssetCategory category,
      bool shouldLoad = true
    ) => Enumerable.Reverse(inner.GetAssets(category, shouldLoad)).ToList();

    public List<IAsset> GetAssets(
      AssetLocation baseLocation,
      bool shouldLoad = true
    ) => Enumerable.Reverse(inner.GetAssets(baseLocation, shouldLoad)).ToList();

    public bool IsAllowedToAffectGameplay() =>
      inner.IsAllowedToAffectGameplay();
  }

  private sealed record Loaded(
    string[] Assets,
    string[] Blocks,
    string[] GridRecipes
  );

  private static Loaded Load(System.Func<IAssetOrigin, IAssetOrigin> listing) {
    using var world = new TestWorld { Listing = listing };
    world.LoadAsGame([RepoPaths.Mod("burdenmaker")]);
    world.LoadRecipes();
    return new Loaded(
      [
        .. ((ICoreAPI)world.Api).Assets.AllAssets.Keys.Select(k =>
          k.ToString()
        ),
      ],
      [
        .. world
          .World.Blocks.Where(b => b?.Code != null)
          .Select(b => b.Code.ToString()),
      ],
      [.. world.World.GridRecipes.Select(r => r.Name.ToString())]
    );
  }

  // Fails when FixedOrder.Assets takes the files as the origin hands them.
  [Fact]
  public void Files_handed_in_reverse_load_in_the_same_order() {
    Loaded listed = Load(o => o);
    Loaded reversed = Load(o => new ReversedOrigin(o));

    Assert.NotEmpty(listed.GridRecipes);
    Assert.Equal(listed.Assets, reversed.Assets);
    Assert.Equal(listed.Blocks, reversed.Blocks);
    Assert.Equal(listed.GridRecipes, reversed.GridRecipes);
  }

  // Fails when a load leaves the manager's own files as InitAndLoadBaseAssets listed them, for the whole
  // dictionary or the lists by category: the mod load, the vanilla types' load and the client shapes'.
  [Fact]
  public void The_game_folders_own_files_are_in_ordinal_order() {
    using var world = new TestWorld();
    world.LoadAssets(RepoPaths.Mod("burdenmaker"));
    using var vanilla = new TestWorld();
    vanilla.RegisterVanillaClasses();
    vanilla.LoadVanilla(["axle"], []);
    using var client = new TestWorld();

    AssertGameFilesOrdinal((AssetManager)((ICoreAPI)world.Api).Assets);
    AssertGameFilesOrdinal(vanilla.VanillaAssets!);
    AssertGameFilesOrdinal(
      (AssetManager)ReflectionHelpers.Invoke(client, "NewClientShapeManager")!
    );
  }

  private static void AssertGameFilesOrdinal(AssetManager assets) {
    string[] all =
    [
      .. assets
        .AllAssets.Values.Where(a => a.Origin is GameOrigin)
        .Select(a => a.Location.ToString()),
    ];
    string[] lang =
    [
      .. assets
        .GetMany(AssetCategory.lang, loadAsset: false)
        .Where(a => a.Origin is GameOrigin)
        .Select(a => a.Location.ToString()),
    ];

    Assert.True(lang.Length > 1);
    Assert.Equal(all.Order(StringComparer.Ordinal), all);
    Assert.Equal(lang.Order(StringComparer.Ordinal), lang);
  }

  // Fails when FixedOrder lists a folder as the file system does.
  [Fact]
  public void A_folder_lists_its_files_and_folders_in_ordinal_order() {
    DirectoryInfo folder = Directory.CreateTempSubdirectory("exlib-order");
    try {
      string[] names = ["b", "a-b", "a", "B", "aa", "10", "9", "z", "_", "m"];
      foreach (string name in names) {
        File.WriteAllText(Path.Combine(folder.FullName, name + ".json"), "");
        folder.CreateSubdirectory("d" + name);
      }
      Assert.Equal(
        [
          "10.json",
          "9.json",
          "B.json",
          "_.json",
          "a-b.json",
          "a.json",
          "aa.json",
          "b.json",
          "m.json",
          "z.json",
        ],
        FixedOrder.Files(folder.FullName, "*.json").Select(Path.GetFileName)
      );
      Assert.Equal(
        ["d10", "d9", "dB", "d_", "da", "da-b", "daa", "db", "dm", "dz"],
        FixedOrder.Folders(folder.FullName).Select(Path.GetFileName)
      );
    } finally {
      folder.Delete(recursive: true);
    }
  }
}

using System.IO;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public class TestDataTests {
  // Each row fails when its folder is not looked in; the last when tests/goldens is looked in first.
  [Theory]
  [InlineData("tests/Data/goldens", "tests/Data/goldens")]
  [InlineData("tests/goldens", "tests/goldens")]
  [InlineData("tests/Data/goldens", "tests/goldens", "tests/Data/goldens")]
  public void The_data_folder_is_read_first(
    string expected,
    params string[] folders
  ) {
    using var mod = new TempMod();
    foreach (string folder in folders)
      mod.Add(folder + "/a.json", "{}");

    Assert.Equal(
      Path.Combine(mod.Root, expected),
      TestData.Folder(Path.Combine(mod.Root, "tests"), "goldens")
    );
  }

  // Fails when a folder that does not exist is returned.
  [Fact]
  public void A_tree_without_the_folder_gives_none() {
    using var mod = new TempMod();
    mod.Add("tests/Data/boxsheets/a.json", "{}");

    Assert.Null(TestData.Folder(Path.Combine(mod.Root, "tests"), "goldens"));
  }
}

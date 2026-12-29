using System;
using System.IO;
using ExpandedLib.Testing;
using Xunit;

namespace ExpandedLib.Tests;

public class WindowFontDirsTests {
  private static readonly string Absent = Path.Combine(
    Path.GetTempPath(),
    "exlib-no-fonts-" + Guid.NewGuid()
  );

  [Fact]
  public void No_font_folder_on_Linux_fails_naming_each_folder_and_the_package() {
    var error = Assert.Throws<InvalidOperationException>(() =>
      CairoNative.FontDirEntries([Absent + "-a", Absent + "-b"], linux: true)
    );
    Assert.Contains(Absent + "-a, " + Absent + "-b", error.Message);
    Assert.Contains("fonts-liberation", error.Message);
    Assert.Contains("copy Arial into " + Absent + "-a", error.Message);
  }

  [Fact]
  public void The_folders_that_exist_are_listed_and_the_others_left_out() {
    string there = AppContext.BaseDirectory;
    Assert.Equal(
      $"<dir>{there}</dir>",
      CairoNative.FontDirEntries([Absent, there], linux: true)
    );
  }

  [Fact]
  public void No_font_folder_off_Linux_lists_nothing() =>
    Assert.Equal("", CairoNative.FontDirEntries([Absent], linux: false));
}

using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Assets.Tests;

public sealed class EditSetTests : IDisposable {
  private readonly TempMod _mod = new();
  private readonly string[] _paths;

  public EditSetTests() {
    _paths =
    [
      .. new[] { "a.json", "b.json", "c.json" }.Select(n =>
        _mod.Add(n, "{\"k\": 1}")
      ),
    ];
  }

  public void Dispose() => _mod.Dispose();

  private EditSet Edited() {
    var edits = new EditSet();
    foreach (string path in _paths)
      edits.Put(
        path,
        JsonEdit.SetValue(edits.Document(path), "/k", new JValue(2))
      );
    return edits;
  }

  // Fails when a changed file is only found at its own write: the first is then written and put
  // back, which moves its write time.
  [Fact]
  public void A_file_changed_under_the_set_is_found_before_the_first_write() {
    var edits = Edited();
    var old = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    File.SetLastWriteTimeUtc(_paths[0], old);
    File.WriteAllText(_paths[1], "{\"k\": 9}");

    Assert.Throws<AssetChangedException>(edits.Write);

    Assert.Equal("{\"k\": 1}", File.ReadAllText(_paths[0]));
    Assert.Equal(old, File.GetLastWriteTimeUtc(_paths[0]));
    Assert.Equal("{\"k\": 9}", File.ReadAllText(_paths[1]));
    Assert.Equal("{\"k\": 1}", File.ReadAllText(_paths[2]));
  }

  // Fails when a write that fails midway leaves the earlier files changed.
  [Fact]
  public void A_write_that_fails_puts_the_written_files_back() {
    var edits = Edited();
    File.SetAttributes(_paths[1], FileAttributes.ReadOnly);

    var e = Assert.Throws<EditFailedException>(edits.Write);
    File.SetAttributes(_paths[1], FileAttributes.Normal);

    Assert.StartsWith(_paths[1], e.Message);
    Assert.All(_paths, p => Assert.Equal("{\"k\": 1}", File.ReadAllText(p)));
  }

  // Fails when a byte-order mark is dropped or a final newline added.
  [Fact]
  public void A_written_file_keeps_its_mark_and_its_end() {
    File.WriteAllBytes(_paths[0], [0xEF, 0xBB, 0xBF, .. "{\"k\": 1}"u8]);
    var edits = new EditSet();
    edits.Put(
      _paths[0],
      JsonEdit.SetValue(edits.Document(_paths[0]), "/k", new JValue(2))
    );

    edits.Write();

    Assert.Equal(
      [0xEF, 0xBB, 0xBF, .. "{\"k\": 2}"u8],
      File.ReadAllBytes(_paths[0])
    );
  }
}

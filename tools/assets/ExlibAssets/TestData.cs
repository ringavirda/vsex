using System.IO;

namespace ExpandedLib.Assets;

/// <summary>The data folders of a mod's tests, such as its goldens and box sheets: <c>Data/&lt;name&gt;</c> under the
/// tests folder, or <c>&lt;name&gt;</c> directly under it in a tree with no such <c>Data</c> folder.</summary>
public static class TestData {
  /// <summary>The folder that holds the data named <paramref name="name"/>.</summary>
  /// <param name="tests">The tests folder; it need not exist.</param>
  /// <param name="name">The data folder's name, such as <c>goldens</c>.</param>
  /// <returns><c>&lt;tests&gt;/Data/&lt;name&gt;</c> when it exists, else <c>&lt;tests&gt;/&lt;name&gt;</c> when that
  /// exists, else null.</returns>
  public static string? Folder(string tests, string name) {
    string data = Path.Combine(tests, "Data", name);
    if (Directory.Exists(data))
      return data;
    string beside = Path.Combine(tests, name);
    return Directory.Exists(beside) ? beside : null;
  }
}

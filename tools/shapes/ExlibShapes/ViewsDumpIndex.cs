using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes;

/// <summary>The <c>item-views/1</c> dumps of a folder, found by each code a dump lists.</summary>
internal sealed class ViewsDumpIndex {
  private readonly Dictionary<string, ViewsFile> _byCode = new(
    StringComparer.Ordinal
  );

  /// <summary>Reads every <c>*.views.json</c> directly in <paramref name="folder"/>. A file of
  /// another format is skipped; a code listed by two dumps keeps the first in name order.</summary>
  /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
  /// <exception cref="InvalidDataException">A file of format <see cref="ViewsFile.Format"/> is
  /// missing a key the pictures need; the message
  /// names the file.</exception>
  public static ViewsDumpIndex Load(string folder) {
    if (!Directory.Exists(folder))
      throw new DirectoryNotFoundException($"no such folder: {folder}");
    var index = new ViewsDumpIndex();
    string[] files = Directory.GetFiles(folder, "*.views.json");
    Array.Sort(files, StringComparer.Ordinal);
    foreach (string path in files) {
      string text = File.ReadAllText(path);
      try {
        if ((string?)JObject.Parse(text)["format"] != ViewsFile.Format)
          continue;
      } catch (Newtonsoft.Json.JsonException) {
        continue;
      }
      ViewsFile dump;
      try {
        dump = ViewsFile.Parse(text);
      } catch (InvalidDataException e) {
        throw new InvalidDataException($"{path}: {e.Message}", e);
      }
      foreach (string code in dump.Codes)
        index._byCode.TryAdd(code, dump);
    }
    return index;
  }

  /// <summary>The dump listing <paramref name="code"/> (<c>domain:code</c>), or null.</summary>
  public ViewsFile? Find(string code) =>
    _byCode.TryGetValue(code, out ViewsFile? dump) ? dump : null;
}

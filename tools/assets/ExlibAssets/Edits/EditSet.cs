using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ExpandedLib.Assets;

/// <summary>A write of an <see cref="EditSet"/> failed; the files written before it were put back
/// but for those named in the message.</summary>
public sealed class EditFailedException(string message, Exception inner)
  : IOException(message, inner);

/// <summary>Files with their pending text, written all or none.</summary>
public sealed class EditSet {
  private sealed class Entry(AssetFile file) {
    public AssetFile File { get; } = file;
    public PositionedJson Original { get; } = file.Document;
    public PositionedJson Pending { get; set; } = file.Document;
    public bool Changed => Pending.Text != Original.Text;
  }

  private readonly List<Entry> _entries = [];

  /// <summary>The pending document of <paramref name="path"/>, read from disk on first
  /// use.</summary>
  /// <exception cref="FileNotFoundException">The file does not exist.</exception>
  /// <exception cref="FormatException">The file is not JSON; the message starts with its
  /// path.</exception>
  public PositionedJson Document(string path) => Get(path).Pending;

  /// <summary>Makes <paramref name="document"/> the pending text of
  /// <paramref name="path"/>.</summary>
  public void Put(string path, PositionedJson document) =>
    Get(path).Pending = document;

  /// <summary>The paths whose pending text differs from what was read, in the order first
  /// read.</summary>
  public IEnumerable<string> Changed =>
    _entries.Where(e => e.Changed).Select(e => e.File.Path);

  /// <summary>Writes every changed file, or none: all are compared with what was read before the
  /// first write, and a write that fails puts the earlier ones back.</summary>
  /// <exception cref="AssetChangedException">A file changed on disk since it was read; nothing
  /// was written.</exception>
  /// <exception cref="EditFailedException">A write failed.</exception>
  public void Write() {
    List<Entry> changed = [.. _entries.Where(e => e.Changed)];
    foreach (Entry e in changed)
      if (!AssetWriter.Unchanged(e.File))
        throw new AssetChangedException(e.File.Path);
    var written = new List<Entry>();
    foreach (Entry e in changed)
      try {
        AssetWriter.Write(e.File, e.Pending);
        written.Add(e);
      } catch (Exception failure)
          when (failure is IOException or UnauthorizedAccessException) {
        List<string> left = [];
        foreach (Entry w in written)
          try {
            AssetWriter.Write(w.File, w.Original);
          } catch (Exception again)
              when (again is IOException or UnauthorizedAccessException) {
            left.Add(w.File.Path);
          }
        throw new EditFailedException(
          $"{e.File.Path}: not written: {failure.Message}"
            + (
              left.Count == 0
                ? ""
                : "; could not put back " + string.Join(", ", left)
            ),
          failure
        );
      }
  }

  private Entry Get(string path) {
    string full = Path.GetFullPath(path);
    Entry? entry = _entries.FirstOrDefault(e => e.File.Path == full);
    if (entry == null) {
      try {
        entry = new Entry(AssetWriter.Read(full));
      } catch (FormatException e) {
        throw new FormatException($"{full}: {e.Message}", e);
      }
      _entries.Add(entry);
    }
    return entry;
  }
}

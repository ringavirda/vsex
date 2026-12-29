using System;

namespace ExpandedLib.Shapes.Checks;

/// <summary>A layout file a block definition names is missing, breaks its schema, or disagrees with the
/// definition.</summary>
public sealed class LayoutFileException : Exception {
  /// <summary>The layout file, or the reference itself when it names no file.</summary>
  public string File { get; }

  /// <summary>The JSON path of the failing value, empty for the file as a whole; one that starts with
  /// <c>attributes</c> or <c>entityBehaviors</c> is in the definition.</summary>
  public string Field { get; }

  /// <param name="file">The layout file.</param>
  /// <param name="field">The JSON path of the failing value, empty for the file as a whole.</param>
  /// <param name="problem">What is wrong there.</param>
  public LayoutFileException(string file, string field, string problem)
    : base(
      $"layout '{file}'{(field.Length > 0 ? $", {field}" : "")}: {problem}"
    ) {
    File = file;
    Field = field;
  }
}

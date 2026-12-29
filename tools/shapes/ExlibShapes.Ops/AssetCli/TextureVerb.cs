using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset texture set|faces FILE ...</c>.</summary>
internal static class TextureVerb {
  private static readonly string[] Faces =
  [
    "north",
    "east",
    "south",
    "west",
    "up",
    "down",
  ];

  public static int Run(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) =>
    args switch {
      ["set", .. var rest] => Set(rest, output, error, folder),
      ["faces", .. var rest] => Paint(rest, output, error, folder),
      _ => throw new CliUsageException("usage: asset texture {set,faces}"),
    };

  private static int Set(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    Args a = ElementVerb.Parse(args, ["--size"], []);
    a.AtMost(3);
    ShapeFile file = ShapeFile.Open(a, folder);
    string key = a.Required(1, "KEY");
    string value = a.Required(2, "VALUE");
    (int, int)? size = a.Option("--size") is { } text ? Size(text) : null;
    return file.Finish(
      a,
      output,
      error,
      () => {
        Target target = file.Target;
        int colon = value.IndexOf(':');
        // A texture without a domain is the game's.
        if (
          target.Index is { } index
          && colon > 0
          && value[..colon] == index.ModId
        ) {
          string path = Path.Combine(
            "assets",
            index.ModId,
            "textures",
            value[(colon + 1)..] + ".png"
          );
          if (!File.Exists(Path.Combine(target.Folder!, path)))
            throw new ArgumentException($"no texture {value}");
        }
        return ShapeEdit.SetTexture(file.Document, key, value, size);
      }
    );
  }

  private static int Paint(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    Args a = ElementVerb.Parse(args, ["--key", "--faces"], ["--below"]);
    ShapeFile file = ShapeFile.Open(a, folder);
    string key =
      a.Option("--key") ?? throw new CliUsageException("missing --key");
    HashSet<string>? faces = a.Option("--faces")?.Split(',').ToHashSet();
    if (faces?.FirstOrDefault(f => !Faces.Contains(f)) is { } unknown)
      throw new CliUsageException($"no face {unknown}");
    var elements = file.Elements(a, 1);
    return file.Finish(
      a,
      output,
      error,
      () =>
        ShapeEdit.SetFaces(
          file.Document,
          elements,
          key,
          faces,
          a.Flag("--below")
        )
    );
  }

  private static (int, int) Size(string text) =>
    text.Split('x') is [var w, var h]
    && int.TryParse(w, CultureInfo.InvariantCulture, out int width)
    && int.TryParse(h, CultureInfo.InvariantCulture, out int height)
    && width > 0
    && height > 0
      ? (width, height)
      : throw new CliUsageException($"--size takes WxH, not {text}");
}

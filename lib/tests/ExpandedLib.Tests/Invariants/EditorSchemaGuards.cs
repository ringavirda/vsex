using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Tests.Invariants;

/// <summary>The workspace settings map every schema of <c>lib/build/schemas</c> to the files of its format.</summary>
public class EditorSchemaGuards {
  private static readonly (string Url, Regex[] Globs)[] Mapped =
  [
    .. JObject.Parse(
      File.ReadAllText(Path.Combine(RepoPaths.Root, ".vscode", "settings.json"))
    )["json.schemas"]!.Select(entry =>
      (
        (string)entry["url"]!,
        entry["fileMatch"]!.Select(g => Glob((string)g!)).ToArray()
      )
    ),
  ];

  private static Regex Glob(string glob) =>
    new(
      "^"
        + Regex.Escape(glob).Replace(@"\*\*/", "(.*/)?").Replace(@"\*", "[^/]*")
        + "$"
    );

  // Fails when a schema is added, renamed or dropped and the settings are left behind.
  [Fact]
  public void Every_schema_is_mapped_once() =>
    Assert.Equal(
      Premise
        .NotEmpty(
          Directory.GetFiles(
            Path.Combine(RepoPaths.Root, "lib", "build", "schemas")
          ),
          "shipped schemas"
        )
        .Select(f => "./lib/build/schemas/" + Path.GetFileName(f))
        .Order(StringComparer.Ordinal),
      Mapped.Select(m => m.Url).Order(StringComparer.Ordinal)
    );

  // Fails when a glob misses its format's files, or takes the files of another.
  [Theory]
  [InlineData("assets/iiex/layouts", "layout.1")]
  [InlineData("assets/iiex/surfaces", "surfaces.1")]
  [InlineData("assets/iiex/config/jobmachines", "jobmachines.1")]
  [InlineData("assets/iiex/config/jobs", "jobs.1")]
  [InlineData("assets/iiex/config/stockforms", "stockforms.1")]
  public void A_shipped_file_takes_the_schema_of_its_folder(
    string folder,
    string schema
  ) {
    string[] files = Directory.GetFiles(
      Path.Combine(RepoPaths.Root, "mods", "iiex", folder),
      "*.json",
      SearchOption.AllDirectories
    );
    Assert.NotEmpty(files);

    Assert.All(files, file => Assert.Equal([schema], Schemas(Relative(file))));
  }

  // Fails when a compact definition of a mod or a sample takes no schema.
  [Theory]
  [InlineData("mods/iiex/defs/shaper.json")]
  [InlineData("lib/samples/BaggeBlower/defs/parts/frame.json")]
  public void A_compact_definition_takes_the_definition_schema(string path) =>
    Assert.Equal(["def.1"], Schemas(path));

  private static string Relative(string file) =>
    Path.GetRelativePath(RepoPaths.Root, file).Replace('\\', '/');

  [Fact]
  [PlantedDefect(typeof(EditorSchemaGuards), nameof(Schemas))]
  public void A_file_outside_every_format_folder_takes_no_schema() =>
    Assert.Empty(Schemas("mods/iiex/assets/iiex/config/job/misplaced.json"));

  /// <summary>The schemas whose globs take the repository-relative <paramref name="path"/>.</summary>
  public static IEnumerable<string> Schemas(string path) =>
    Mapped
      .Where(m => m.Globs.Any(g => g.IsMatch(path)))
      .Select(m => Path.GetFileNameWithoutExtension(m.Url));
}

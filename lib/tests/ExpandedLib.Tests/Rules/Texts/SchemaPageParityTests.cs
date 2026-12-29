using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>Every schema of <c>lib/build/schemas</c> and the wiki sections of its format name the same
/// fields. A page names a field as inline code or as a key of a JSON example; a table headed
/// <c>field</c>, the names a list item opens with before its colon and the keys of an example with a
/// <c>schema</c> key hold field names only.</summary>
public class SchemaPageParityTests {
  private sealed record Format(
    string Page,
    string[] Headings,
    params string[] Schemas
  );

  private static readonly Format[] Formats =
  [
    new("Definition-Files.md", ["Definition files"], "def.1"),
    new("Helpers-and-Renderers.md", ["Surface files"], "surfaces.1"),
    new(
      "Multiblock-Structures.md",
      ["Layout files", "Moving parts"],
      "layout.1"
    ),
    new("Production-Machines.md", ["Jobs"], "jobmachines.1", "jobs.1"),
    new("Extending-Processes.md", ["A stock form"], "stockforms.1"),
  ];

  /// <summary>Pages whose sections and schemas differ today, each with the lane that empties its
  /// entry.</summary>
  private static readonly (string Page, string Lane)[] Behind =
  [
    ("Production-Machines.md", "x7job31"),
  ];

  private static readonly Regex Heading = new(
    @"^(?<level>#+) (?<text>.+?)\s*$"
  );

  private static readonly Regex InlineCode = new("`(?<code>[^`]+)`");

  private static readonly Regex Name = new(@"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)*$");

  private static readonly Regex Fence = new(
    "^```.*?^```",
    RegexOptions.Multiline | RegexOptions.Singleline
  );

  private static readonly Regex ListLead = new(
    @"^\s*- (`[^`]*`( \([^)]*\))?(, | and | or )?)+(?=:)"
  );

  private static readonly Regex JsonKey = new("\"(?<key>\\w+)\"\\s*:");

  private static JObject Schema(string name) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Root, "lib", "build", "schemas", name + ".json")
      )
    );

  [Fact]
  public void Every_schema_has_a_format_page() =>
    Assert.Equal(
      Directory
        .GetFiles(Path.Combine(RepoPaths.Root, "lib", "build", "schemas"))
        .Select(Path.GetFileNameWithoutExtension)
        .Order(StringComparer.Ordinal),
      Formats.SelectMany(f => f.Schemas).Order(StringComparer.Ordinal)
    );

  [Fact]
  public void A_format_page_and_its_schema_name_the_same_fields() {
    string[] findings =
    [
      .. Formats
        .Where(f => Behind.All(b => b.Page != f.Page))
        .SelectMany(Findings),
    ];

    Assert.True(findings.Length == 0, string.Join("\n", findings));
  }

  [Fact]
  public void Every_page_listed_as_behind_still_differs() {
    foreach ((string page, string lane) in Behind)
      Assert.True(
        Findings(Assert.Single(Formats, f => f.Page == page)).Any(),
        $"{page} matches its schema - delete its entry ({lane}) from Behind"
      );
  }

  // Fails when the check stops reading a table, a list lead or an example.
  [Theory]
  [InlineData("| field | type |\n|---|---|\n| `seats`, `ghost` | |")]
  [InlineData("- `ghost` (`seats`): a thing.")]
  [InlineData("```json\n{ \"schema\": 1, \"work\": {}, \"ghost\": 1 }\n```")]
  [InlineData(
    "```json\n{ \"schema\": 1, \"dependsOn\": [{ \"ghost\": 1 }] }\n```"
  )]
  public void A_field_the_schema_lacks_is_a_finding(string section) =>
    Assert.Equal(["ghost"], Unknown(section, [Schema("jobmachines.1")]));

  // Fails when a list item of prose is read as a list of fields.
  [Fact]
  public void A_list_item_with_no_colon_after_its_names_names_no_field() =>
    Assert.Empty(
      Unknown(
        "- `seats` are not a `ghost`.\n- `ghost` is one: `seats`.",
        [Schema("jobmachines.1")]
      )
    );

  [Fact]
  public void A_field_the_section_leaves_out_is_a_finding() {
    string[] missing =
    [
      .. Missing(
        "`schema`, `regions.name` and `\"forms\": {}`",
        [Schema("surfaces.1")]
      ),
    ];

    Assert.Contains("elements", missing);
    Assert.DoesNotContain("name", missing);
    Assert.DoesNotContain("regions", missing);
  }

  private static IEnumerable<string> Findings(Format format) {
    string section = Sections(format);
    JObject[] schemas = [.. format.Schemas.Select(Schema)];
    return Missing(section, schemas)
      .Select(f => $"{format.Page}: the schema's '{f}' is not named")
      .Concat(
        Unknown(section, schemas)
          .Select(f => $"{format.Page}: '{f}' is in no schema of the page")
      );
  }

  /// <summary>The named sections of a page, each up to the next heading of its level or
  /// above.</summary>
  private static string Sections(Format format) {
    var taken = new List<string>();
    var found = new List<string>();
    int inside = 0;
    bool fenced = false;
    foreach (
      string line in File.ReadLines(
        Path.Combine(RepoPaths.Wiki("exlib"), format.Page)
      )
    ) {
      if (line.StartsWith("```", StringComparison.Ordinal))
        fenced = !fenced;
      Match heading = fenced ? Match.Empty : Heading.Match(line);
      if (heading.Success) {
        int level = heading.Groups["level"].Length;
        if (level <= inside)
          inside = 0;
        if (format.Headings.Contains(heading.Groups["text"].Value)) {
          found.Add(heading.Groups["text"].Value);
          if (inside == 0)
            inside = level;
        }
      }
      if (inside > 0)
        taken.Add(line);
    }
    Assert.Equal(format.Headings.Order(), found.Order());
    return string.Join('\n', taken);
  }

  private static IEnumerable<string> Missing(string section, JObject[] schemas) {
    var named = new HashSet<string>(
      InlineCode
        .Matches(Fence.Replace(section, ""))
        .Select(m => m.Groups["code"].Value)
        .Where(c => Name.IsMatch(c))
        .SelectMany(c => c.Split('.'))
        .Concat(JsonKey.Matches(section).Select(m => m.Groups["key"].Value)),
      StringComparer.Ordinal
    );
    return schemas
      .SelectMany(Properties)
      .Distinct()
      .Where(p => !named.Contains(p));
  }

  private static IEnumerable<string> Properties(JObject schema) =>
    schema
      .DescendantsAndSelf()
      .OfType<JProperty>()
      .Where(p => p.Name == "properties")
      .SelectMany(p => ((JObject)p.Value).Properties())
      .Select(p => p.Name);

  private static IEnumerable<string> Unknown(string section, JObject[] schemas) {
    var fields = new HashSet<string>(schemas.SelectMany(Properties));
    var unknown = new List<string>();
    var example = new List<string>();
    bool fenced = false;
    bool table = false;
    foreach (string line in section.Split('\n')) {
      if (line.StartsWith("```", StringComparison.Ordinal)) {
        if (fenced)
          unknown.AddRange(UnknownKeys(string.Join('\n', example), schemas));
        fenced = !fenced;
        example.Clear();
        continue;
      }
      if (fenced) {
        example.Add(line);
        continue;
      }
      string lead = "";
      if (line.StartsWith('|')) {
        string first = line.Split('|')[1].Trim();
        if (first == "field")
          table = true;
        else if (table)
          lead = first;
      } else {
        table = false;
        lead = ListLead.Match(line).Value;
      }
      unknown.AddRange(
        InlineCode
          .Matches(lead)
          .Select(m => m.Groups["code"].Value)
          .Where(c => Name.IsMatch(c))
          .SelectMany(c => c.Split('.'))
          .Where(c => !fields.Contains(c))
      );
    }
    return unknown.Distinct();
  }

  /// <summary>The keys of an example no schema allows, for the schema that allows most of them; an
  /// example without a <c>schema</c> key is no file of the format.</summary>
  private static IEnumerable<string> UnknownKeys(string json, JObject[] schemas) {
    JObject example;
    try {
      example = JObject.Parse(json);
    } catch (JsonReaderException) {
      return [];
    }
    if (example["schema"] == null)
      return [];
    return schemas
      .Select(s => Walk(example, [s], s).ToList())
      .MinBy(u => u.Count)!;
  }

  private static IEnumerable<string> Walk(
    JToken value,
    IEnumerable<JObject> nodes,
    JObject root
  ) {
    JObject[] all = [.. nodes.SelectMany(n => Branches(n, root))];
    if (value is JArray array)
      return array.SelectMany(item =>
        Walk(item, all.Select(n => n["items"]).OfType<JObject>(), root)
      );
    if (value is not JObject obj)
      return [];
    return obj.Properties()
      .SelectMany(property => {
        JObject[] declared =
        [
          .. all.Select(n => n["properties"]?[property.Name]).OfType<JObject>(),
        ];
        if (declared.Length == 0)
          declared =
          [
            .. all.Select(n => n["additionalProperties"]).OfType<JObject>(),
          ];
        bool closed = all.Any(n =>
          n["additionalProperties"] is { Type: JTokenType.Boolean } open
          && !(bool)open
        );
        return declared.Length == 0 && closed
          ? [property.Name]
          : Walk(property.Value, declared, root);
      });
  }

  private static IEnumerable<JObject> Branches(JObject node, JObject root) {
    yield return node;
    if ((string?)node["$ref"] is { } reference)
      foreach (
        JObject branch in Branches(
          (JObject)root["$defs"]![reference.Split('/')[^1]]!,
          root
        )
      )
        yield return branch;
    IEnumerable<JToken?> nested = new[] { "allOf", "anyOf", "oneOf" }
      .SelectMany(k => node[k]?.Children() ?? Enumerable.Empty<JToken>())
      .Concat([node["then"], node["else"]]);
    foreach (JObject child in nested.OfType<JObject>())
      foreach (JObject branch in Branches(child, root))
        yield return branch;
  }
}

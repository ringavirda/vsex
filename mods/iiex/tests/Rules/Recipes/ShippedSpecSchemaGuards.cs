using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Stock;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>
/// Every spec attribute iiex emits declares its <c>schema</c>.
/// </summary>
public class ShippedSpecSchemaGuards {
  /// <summary>Whether <paramref name="spec"/> declares its own <see cref="SpecSchema.Key"/>.
  /// </summary>
  public static bool DeclaresSchema(JToken spec) =>
    spec[SpecSchema.Key] != null;

  /// <summary>Whether <paramref name="spec"/> declares a schema below
  /// <see cref="SpecSchema.First"/>; false when it declares none.</summary>
  public static bool DeclaresUnreadableSchema(JToken spec) =>
    spec[SpecSchema.Key] is { } declared
    && declared.Value<int>() < SpecSchema.First;

  /// <summary>Every (item code, attribute key, attribute node) triple iiex ships a spec under, across
  /// both the plain <c>attributes</c> and per-variant <c>attributesByType</c> routes.</summary>
  private static IEnumerable<(
    string Code,
    string Key,
    JToken Node
  )> ShippedSpecs() {
    string[] keys = [RollSetSpec.AttributeKey];

    IEnumerable<ExItemDef> defs =
    [
      .. RollSetItemDefinitions.Definitions("iiex"),
      .. StockItemDefinitions.Definitions("iiex"),
    ];

    foreach (ExItemDef def in defs) {
      JObject json = def.ToJson();
      string code = json["code"]?.ToString() ?? "?";

      foreach (string key in keys) {
        if (json["attributes"]?[key] is { } plain)
          yield return (code, key, plain);

        if (json["attributesByType"] is not JObject byType)
          continue;
        foreach (JProperty variant in byType.Properties())
          if (variant.Value[key] is { } perType)
            yield return ($"{code} {variant.Name}", key, perType);
      }
    }
  }

  [Fact]
  public void The_corpus_is_not_empty() {
    // Guards the corpus below from scanning nothing silently.
    Premise.NotEmpty(ShippedSpecs(), "shipped specs");
    Assert.Single(ShippedSpecs().Select(s => s.Key).Distinct());
  }

  [Fact]
  public void Every_shipped_stage_catalogue_file_declares_its_schema() {
    // Config assets, scanned from the source tree, not from an emitted def.
    string[] silent =
    [
      .. ProcessRouteSeeds
        .Files()
        .Where(f => !DeclaresSchema(JToken.Parse(f.Json)))
        .Select(f => f.Source),
    ];

    Premise.NotEmpty(ProcessRouteSeeds.Files(), "process route seeds");
    Assert.True(
      silent.Length == 0,
      "These shipped stage catalogues declare no schema:\n    "
        + string.Join("\n    ", silent)
    );
  }

  [Fact]
  public void Every_shipped_spec_declares_its_schema() {
    string[] silent =
    [
      .. ShippedSpecs()
        .Where(s => !DeclaresSchema(s.Node))
        .Select(s => $"{s.Code} '{s.Key}'"),
    ];

    Assert.True(
      silent.Length == 0,
      "These emitted specs declare no schema, so anyone copying them as a template learns to omit it:\n    "
        + string.Join("\n    ", silent)
    );
  }

  [Fact]
  public void No_shipped_spec_declares_a_schema_this_build_cannot_read() {
    // Skips specs with no schema; the sibling guard owns that case.
    foreach ((string code, string key, JToken node) in ShippedSpecs())
      Assert.False(
        DeclaresUnreadableSchema(node),
        $"{code} '{key}' declares a schema below the first form"
      );
  }

  // Fails when DeclaresSchema reads a schema nested below the spec or misses one on it.
  [Fact]
  [PlantedDefect(typeof(ShippedSpecSchemaGuards), nameof(DeclaresSchema))]
  public void A_spec_without_its_own_schema_is_named() {
    Assert.True(
      DeclaresSchema(new JObject { [SpecSchema.Key] = SpecSchema.First })
    );
    Assert.False(
      DeclaresSchema(
        new JObject {
          ["inner"] = new JObject { [SpecSchema.Key] = SpecSchema.First },
        }
      )
    );
  }

  // Fails when DeclaresUnreadableSchema names the first form, misses one below it, or names a
  // spec with no schema.
  [Fact]
  [PlantedDefect(
    typeof(ShippedSpecSchemaGuards),
    nameof(DeclaresUnreadableSchema)
  )]
  public void A_schema_below_the_first_form_is_named() {
    Assert.True(
      DeclaresUnreadableSchema(
        new JObject { [SpecSchema.Key] = SpecSchema.First - 1 }
      )
    );
    Assert.False(
      DeclaresUnreadableSchema(
        new JObject { [SpecSchema.Key] = SpecSchema.First }
      )
    );
    Assert.False(DeclaresUnreadableSchema(new JObject()));
  }
}

using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Casting.CastMold;
using IronIndustryExpanded.Structures.Steam.Engines;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.Tests;

/// <summary>The attributes a fixture's block takes from its shipped definition.</summary>
internal static class ShippedAttributes {
  public static JsonObject EngineWatt =>
    new(Of(BlockEngineWatt.Definitions("iiex").Single()));

  public static JsonObject EngineHorizontal =>
    new(Of(BlockEngineHorizontal.Definitions("iiex").Single()));

  public static JsonObject SandBed =>
    new(Of(BlockSandCastingBed.Definitions("iiex").Single()));

  public static JsonObject IngotMold =>
    new(
      DefinitionLayouts.Resolved(BlockCastMold.Definitions("iiex").Single())[
        "attributesByType"
      ]!["casting-mold-ingot"]!
    );

  /// <summary>The floor flask's <c>structureTurn</c> in degrees, the same at both depths.</summary>
  public static int FloorFlaskTurn =>
    (int)
      Of(BlockSandCastingFloorFlask.Definitions("iiex").Single())[
        "structureTurn"
      ]!;

  /// <summary>The long flask's <c>structureTurn</c> in degrees.</summary>
  public static int LongFlaskTurn =>
    (int)
      Of(BlockSandCastingLongFlask.Definitions("iiex").Single())[
        "structureTurn"
      ]!;

  /// <summary>The attributes of the fastener bench <paramref name="type"/>.</summary>
  public static JsonObject Bench(string type) =>
    new(MpRunSeed.BenchDef(type)["attributes"]!);

  private static JToken Of(ExpandedLib.Definitions.ExBlockDef def) =>
    DefinitionLayouts.Resolved(def)["attributes"]!;
}

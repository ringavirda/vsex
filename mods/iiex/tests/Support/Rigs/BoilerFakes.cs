using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Boiler;
using IronIndustryExpanded.BlockStructures.Boiler.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;
using ModBoiler = IronIndustryExpanded.BlockStructures.Boiler.BlockEntityBoiler;

namespace IronIndustryExpanded.Tests;

/// <summary>Fakes a boiler's right-click construction so its production tick runs headlessly.</summary>
internal static class BoilerFakes {
  /// <summary>The Cornish boiler's shipped definition, the source of its footprint and its bed.</summary>
  public static ExBlockDef CornishDef =>
    BlockBoilerCornish.Definitions("iiex").Single();

  /// <summary>The registered class code the shipped definition names its fuel bed by.</summary>
  private const string FireboxClass = "iiex.BEBehaviorFirebox";

  /// <summary>Attaches <paramref name="def"/>'s shipped attributes to <paramref name="be"/>'s block and marks its construction finished. Call after placement, before use.</summary>
  public static void Commission(TestWorld world, ModBoiler be, ExBlockDef def) {
    JObject json = DefinitionLayouts.Resolved(def);
    Assert.True(
      json["attributes"] is JObject,
      $"Block definition '{def.Code}' ships no attributes, so the fixture would "
        + "stand a boiler with no footprint and no geometry."
    );
    be.Block.Attributes = new JsonObject(json["attributes"]!);

    RaiseFootprint(world, be);
    world.Initialize(be);
    // Must run after Initialize, which clears _rcc.
    ForceConstructed(be);
    HostDeclaredBed(world, be, json);
  }

  /// <summary>Places the boiler's own footprint cells the way <c>OnBlockPlaced</c> does in the world.</summary>
  private static void RaiseFootprint(TestWorld world, ModBoiler be) {
    if (be.Block is not BlockBoiler block)
      return;
    foreach (
      FillerCell cell in StructureFillers.FootprintCells(
        block,
        be.Pos,
        block.StructureAngle
      )
    ) {
      var filler = new BlockEntityStructureFiller {
        Principal = be.Pos.Copy(),
        AllowAttach = cell.AllowAttach,
        CollisionBoxes = cell.CollisionBoxes,
        PortFace = cell.PortFace,
        PortNetworkType = cell.PortNetworkType,
        HostedBehaviors = cell.Behaviors,
      };
      world.Place(cell.Pos, world.Filler, filler);
      world.Initialize(filler);
    }
  }

  /// <summary>Marks <paramref name="be"/>'s right-click construction finished. Call again after any <c>Initialize</c>.</summary>
  public static void ForceConstructed(ModBoiler be) => RccFake.Complete(be);

  /// <summary>Stands up the fuel bed the shipped definition declares, initialised with its declared properties.</summary>
  private static void HostDeclaredBed(
    TestWorld world,
    ModBoiler be,
    JObject json
  ) {
    JObject? declared = (json["entityBehaviors"] as JArray)
      ?.OfType<JObject>()
      .FirstOrDefault(b => (string?)b["name"] == FireboxClass);
    Assert.True(
      declared != null,
      $"Block definition '{json["code"]}' declares no '{FireboxClass}' entity "
        + "behavior, so the shipped boiler has no fuel bed to light."
    );

    var bed = new BEBehaviorFuelBed(be);
    be.Behaviors.Add(bed);
    bed.Initialize(
      world.Api,
      new JsonObject(declared!["properties"] ?? new JObject())
    );
  }
}

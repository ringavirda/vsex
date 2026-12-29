using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The puddling chimney's top: the cast top plate on the flue, with the damper on its lever and link. Three
/// cells: the plate over the flue, the bracket and the lever's eye in front of it. It is thrown from a <see cref="BlockPuddlingPull"/> at the foot.</summary>
[BlockRegister]
public partial class BlockPuddlingTop
  : BlockFilledMegastructure,
    IFillerHost,
    IMegablockPlacement,
    IExBlockDefProvider {
  private const string TooLowCode = "iiex-puddlingtop-low";
  private const string TooHighCode = "iiex-puddlingtop-high";

  /// <summary>Refuses a top set over a puddling hearth under fewer courses than a chimney stands with, or over
  /// more than the lever and chain reach.</summary>
  public string? SiteRefusal(IWorldAccessor world, BlockSelection selection) =>
    PuddlingCourse.CoursesUnder(world.BlockAccessor, selection.Position) switch {
      < PuddlingChimney.MinCourses => TooLowCode,
      > PuddlingChimney.MaxCourses => TooHighCode,
      _ => null,
    };

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/puddlingtop")
        .Class<BlockPuddlingTop>()
        .EntityClass<BlockEntityPuddlingTop>()
        .EntityBehavior("Motion")
        .Material(EnumBlockMaterial.Metal)
        .MaxStackSize(1)
        .HiddenInHand()
        .Behavior("MultiblockStructure")
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .Construction(c =>
          c.Stage("base", _ => { })
            .Stage(
              "bolts",
              s =>
                s.Require(
                    $"{domain}:bolt",
                    BoltBundles.Of(6),
                    $"{domain}:rcc-ingredient-bolt"
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "lever",
              s =>
                s.RequireIronPlate(domain, 1)
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                    1,
                    $"{domain}:rcc-ingredient-lever"
                  )
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.LinkCode}",
                    1,
                    $"{domain}:rcc-ingredient-link"
                  )
                  .Tool(StageTools.Hammer)
            )
        )
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "puddlingtop")
        .SideVariant()
        .Attribute("placed", new { front = "south", worked = true })
        .ShapeByTypePerOrientation("iiex:furnace/puddlingtop", 0)
        .ShapeSelectiveElements("Stage0/*")
        .Views(ItemViewKind.Multicell, new Vec3d(-30, -45, 0))
        .CreativeCommon("*-n")
        .HandbookPage("iiex-puddlingfurnace")
        .Layout("iiex:furnace/puddlingtop")
        .FillerOffsets(
          StructureFootprint.Layout(f =>
            f.Origin(0, 0)
              .Layer(
                0,
                """
                0
                #
                #
                """
              )
          )
        )
        .Replaceable(400)
        .Resistance(6f)
        .LightAbsorption(0)
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/anvil")
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .SolidNonOpaque(),
    ];
}

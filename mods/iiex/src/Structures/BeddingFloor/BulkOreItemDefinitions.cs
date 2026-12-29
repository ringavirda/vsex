using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items;

namespace IronIndustryExpanded.Structures.BeddingFloor;

/// <summary>
/// The bulk ore items of the ironstone seam and the massive hematite flat: the mined lump, the
/// crushed ore and ironstone's roasted ore. Lumps work as vanilla's graded ore chunks, crushed and
/// roasted ore bloom as vanilla's crushed iron does.
/// </summary>
public class BulkOreItemDefinitions : IExItemDefProvider {
  /// <summary>The ironstone seam's ore name, the <c>type</c> state of its blocks and the tail of its item codes.</summary>
  public const string Ironstone = "ironstone";

  /// <summary>The massive hematite flat's ore name as an item root.</summary>
  public const string Hematite = "hematite-massive";

  /// <summary>Metal units in an ironstone lump; six ore units at vanilla's 5 u.</summary>
  public const int IronstoneLumpUnits = 30;

  /// <summary>Metal units in a massive hematite lump; twelve ore units at vanilla's 5 u.</summary>
  public const int HematiteLumpUnits = 60;

  /// <summary>Crushed ore a pulverizer makes from one ironstone lump.</summary>
  public const int IronstoneCrushed = 6;

  /// <summary>Crushed ore a pulverizer makes from one massive hematite lump.</summary>
  public const int HematiteCrushed = 12;

  /// <summary>Stack size of crushed and roasted ore, iiex's crushed stack.</summary>
  public const int CrushedStack = 128;

  /// <summary>The bloomery's melting point for iron ore, vanilla's crushed iron.</summary>
  public const int BloomMeltingPoint = 1482;

  /// <summary>Ore units that make one bloom: 20 at 100 u a bloom is 5 u an ore unit.</summary>
  public const int BloomRatio = 20;

  /// <summary>Ore units in <paramref name="metalUnits"/> of a lump, at the bloomery's 5 u an ore unit.</summary>
  public static int OreUnits(int metalUnits) => metalUnits * BloomRatio / 100;

  /// <summary>The vanilla nugget a lump's pieces strike out as.</summary>
  public static string NuggetOf(string ore) =>
    ore == Ironstone ? "game:nugget-limonite" : "game:nugget-hematite";

  /// <summary>The item code, without domain, of <paramref name="ore"/>'s mined lump.</summary>
  public static string LumpCode(string ore) =>
    ore == Ironstone ? $"ore-{ore}" : $"{ore}-lump";

  /// <summary>The item code, without domain, of <paramref name="ore"/> at <paramref name="stage"/>,
  /// <c>crushed</c> or <c>roasted</c>.</summary>
  public static string StageCode(string ore, string stage) =>
    ore == Ironstone ? $"{stage}-{ore}" : $"{ore}-{stage}";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Lump(
        domain,
        Ironstone,
        IronstoneLumpUnits,
        IronstoneCrushed,
        "rich/limonite",
        "ironstone1"
      ),
      Lump(
        domain,
        Hematite,
        HematiteLumpUnits,
        HematiteCrushed,
        "bountiful/hematite",
        "massivehematite1"
      ),
      Crushed(domain, Ironstone, "roasted"),
    ];

  private static ExItemDef Lump(
    string domain,
    string ore,
    int units,
    int crushed,
    string chunkShape,
    string seamTexture
  ) =>
    ExItemDef
      .Create(domain, LumpCode(ore), $"ore/{LumpCode(ore)}")
      .Class<ItemSeamLump>()
      .MaxStackSize(StackRule.Of(64, 30, units))
      .StorageFlags(5)
      .Shape($"game:item/ore/{chunkShape}")
      .Texture("ore", $"{domain}:block/stone/seam/{seamTexture}")
      .Attribute("metalUnits", units)
      .Attribute("nugget", NuggetOf(ore))
      .RootKey(
        "crushingProps",
        new {
          crushedStack = new {
            type = "item",
            code = $"{domain}:{StageCode(ore, "crushed")}",
          },
          quantity = new { avg = crushed },
          hardnessTier = 3,
        }
      )
      .Behavior(
        "GroundStorable",
        new {
          layout = "Messy12",
          collisionBox = new {
            x1 = 0,
            y1 = 0,
            z1 = 0,
            x2 = 1,
            y2 = 0.125,
            z2 = 1,
          },
        }
      )
      .CreativeCommon("*")
      .GuiTransform(
        new {
          translation = new {
            x = 3,
            y = 2,
            z = 0,
          },
          rotation = new {
            x = 150,
            y = -38,
            z = 0,
          },
          origin = new {
            x = 0.5,
            y = 0.1,
            z = 0.5,
          },
          scale = 3.8,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = -0.93,
            y = -0.19,
            z = -0.77,
          },
          rotation = new {
            x = -48,
            y = -180,
            z = 23,
          },
          origin = new {
            x = 0.5,
            y = 0.12,
            z = 0.5,
          },
          scale = 0.6,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          origin = new {
            x = 0.5,
            y = 0,
            z = 0.5,
          },
          scale = 4.5,
        }
      );

  // The loose heap shape of vanilla's crushed ore; its one texture code is "quartz".
  private static ExItemDef Crushed(string domain, string ore, string stage) =>
    ExItemDef
      .Create(domain, StageCode(ore, stage), $"ore/{StageCode(ore, stage)}")
      .Shape("game:item/resource/crushed/normal")
      .Texture("quartz", $"{domain}:item/resource/{StageCode(ore, stage)}")
      .MaxStackSize(CrushedStack)
      .MaterialDensity(500)
      .CombustibleProps(
        new {
          meltingPoint = BloomMeltingPoint,
          meltingDuration = 30,
          smeltedRatio = BloomRatio,
          smeltedStack = new { type = "item", code = "game:ironbloom" },
        }
      )
      .Behavior(
        "GroundStorable",
        new {
          layout = "Messy12",
          collisionBox = new {
            x1 = 0,
            y1 = 0,
            z1 = 0,
            x2 = 1,
            y2 = 0.125,
            z2 = 1,
          },
        }
      )
      .CreativeCommon("*")
      .GuiTransform(
        new {
          translation = new {
            x = 3,
            y = 1,
            z = -25,
          },
          rotation = new {
            x = 149,
            y = 12,
            z = 0,
          },
          origin = new {
            x = 0.4,
            y = -0.1,
            z = 0.8,
          },
          scale = 2.54,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = -1.67,
            y = -1.1,
            z = -0.7,
          },
          rotation = new {
            x = 19,
            y = 26,
            z = -83,
          },
          scale = 0.48,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0,
            y = 0.46,
            z = 0,
          },
          rotation = new {
            x = 0.1,
            y = 8,
            z = 0,
          },
          scale = 4.5,
        }
      );
}

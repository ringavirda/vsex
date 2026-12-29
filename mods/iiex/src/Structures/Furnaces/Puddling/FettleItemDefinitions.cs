using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.BeddingFloor;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>
/// Puddling fettle: the iron-oxide layer rammed over a puddling furnace's cast-iron bottom plate before
/// a charge goes in. A layer is consumed every heat.
/// </summary>
public class FettleItemDefinitions : IExItemDefProvider {
  /// <summary>The item code the puddling hearth checks when a player offers to fettle it.</summary>
  public const string Code = "puddlingfettle";

  /// <summary>The prepared ore a fettle batch starts from: vanilla's shared crushed-iron.</summary>
  public const string CrushedOre = "game:crushed-iron";

  /// <summary>The tag carried by every material a fettle batch can be made from: mined ore, tap cinder
  /// or mill scale. Unnamespaced, following vanilla's own <c>flux</c> and <c>tool-chisel</c>.</summary>
  public const string StockTag = "fettlestock";

  /// <summary>Fettle one click lays over the whole bed, both rows: a quarter of a pig's mass in oxide
  /// to each of the bed's four pig places, 4 x 18.75 u = 75 u.</summary>
  public const int PerBed = PuddlingHearthLayout.PigCapacity;

  /// <summary>The recovered oxide a puddling heat leaves, named once for the hearth and the recipes.</summary>
  public const string TapCinderCode = "tapcinder";

  internal const string MoltenCinderCode = "iiex:" + TapCinderCode;

  /// <summary>The roll scale and hammer slag the mills shed, a fettle stock.</summary>
  public const string MillScaleCode = "millscale";

  /// <summary>The loose-oxide texture, shared with the hearth's rendered fettle layer. Crushed
  /// hematite, not a nugget: fettle reads as warm red-brown oxide, not one specific ore.</summary>
  public const string Texture = "game:item/resource/crushed/hematite";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Fettle(domain), TapCinder(domain), MillScale(domain)];

  // The two recovered oxides. Neither is craftable; both come only from running the machines.
  private static ExItemDef Recovered(
    string domain,
    string code,
    string texture,
    string shape
  ) =>
    ExItemDef
      .Create(domain, code, $"ore/{code}")
      .Shape(shape)
      .TextureAll(texture)
      .MaxStackSize(BulkOreItemDefinitions.CrushedStack)
      .MaterialDensity(2500)
      .RootKey("tags", new[] { StockTag })
      .CreativeCommon("*");

  /// <summary>Tap cinder: the iron-rich slag of a puddling heat, run at the tap or freed with the last piece
  /// of a set bath.</summary>
  private static ExItemDef TapCinder(string domain) =>
    Recovered(
        domain,
        TapCinderCode,
        SlagItemDefinitions.Texture,
        "game:item/ore/ungraded/coke"
      )
      .CombustibleProps(new { meltingPoint = 720 });

  /// <summary>Mill scale: the oxide skin that flakes off hot stock under the rolls, a by-product of
  /// running the mill, not a modelled mass loss.</summary>
  private static ExItemDef MillScale(string domain) =>
    Recovered(domain, MillScaleCode, Texture, "game:item/food/flour")
      .GuiTransform(HeapGui);

  // The game flour heap's slot view with no push along z: the game's z of -25 sinks part of the heap behind the slot
  // background.
  private static readonly object HeapGui = new {
    translation = new {
      x = 0,
      y = 0,
      z = 0,
    },
    rotation = new {
      x = 171,
      y = 57,
      z = -20,
    },
    origin = new {
      x = 0.46,
      y = 0.08,
      z = 0.48,
    },
    scale = 2.75,
  };

  private static ExItemDef Fettle(string domain) =>
    ExItemDef
      .Create(domain, Code, "ore/puddlingfettle")
      .Shape("game:item/food/flour") // a loose heap of ground oxide
      .TextureAll(Texture)
      .MaxStackSize(BulkOreItemDefinitions.CrushedStack)
      .MaterialDensity(2500)
      .CreativeCommon("*")
      .GuiTransform(HeapGui)
      .TpHandTransform(
        new {
          translation = new {
            x = -1.87,
            y = -1.25,
            z = -0.8,
          },
          rotation = new {
            x = 70,
            y = 11,
            z = -65,
          },
          scale = 0.41,
        }
      )
      .GroundTransform(
        new {
          translation = new {
            x = 0,
            y = 0.45,
            z = 0,
          },
          rotation = new {
            x = 0.1,
            y = 8,
            z = -0.1,
          },
          scale = 4.5,
        }
      );
}

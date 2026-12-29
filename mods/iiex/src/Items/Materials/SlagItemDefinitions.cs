using System.Collections.Generic;
using ExpandedLib.Definitions;
using IronIndustryExpanded.Structures.BeddingFloor;

namespace IronIndustryExpanded.Items.Materials;

/// <summary>
/// Code-first itemtype definitions for iiex's slag by-products: the smeltable and grindable slag lump,
/// powdered slag (a phosphate fertiliser) and the slag brick cast in the sand bed.
/// </summary>
public class SlagItemDefinitions : IExItemDefProvider {
  /// <summary>The code molten slag carries through the canal network and the casting bed's cells (see
  /// <c>assets/iiex/config/metals/slag.json</c>); it is what tells a slag pour from a metal one.</summary>
  public const string MoltenCode = "iiex:slag";

  /// <summary>Slag units in one cast brick. Equal to a pig: both are cast in the same bed impression.</summary>
  public const int SlagBrickUnits = ItemPig.PigUnits;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [Slag(domain), PowderedSlag(domain), SlagBrick(domain)];

  /// <summary>Slag's own texture, not vanilla's phyllite gravel: darker and near-neutral (mean luma
  /// 97 / chroma 5, against the gravel's 124 / 13).</summary>
  public const string Texture = "iiex:block/slag/slag";

  /// <summary>The coursed brick pattern the laid slag bricks wear over <see cref="Texture"/>; the loose brick
  /// item stays plain slag.</summary>
  public const string BrickOverlay = "iiex:block/slag/slagbrick";

  // Shared surface: a crushed-sized stack, the slag texture, and the general and iiex creative tabs.
  private static ExItemDef Common(ExItemDef def) =>
    def.MaxStackSize(BulkOreItemDefinitions.CrushedStack)
      .TextureAll(Texture)
      .CreativeCommon("*");

  private static ExItemDef Slag(string domain) =>
    Common(ExItemDef.Create(domain, "slag", "ore/slag"))
      .Shape("game:item/ore/ungraded/coke")
      .MaterialDensity(800)
      .GrindingProps(
        new { groundStack = new { type = "item", code = "iiex:powderedslag" } }
      )
      .CombustibleProps(new { meltingPoint = 720 })
      .Attribute("shatteredStack", new { type = "item", code = "iiex:slag" })
      .GuiTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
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

  /// <summary>A cast slag brick, poured in the sand bed's brick molds and laid up into <c>slagbricks</c>
  /// masonry. Follows vanilla's <c>stonebrick</c> and <c>burnedbrick</c> surface.</summary>
  private static ExItemDef SlagBrick(string domain) =>
    ExItemDef
      .Create(domain, "slagbrick", "ore/slagbrick")
      .MaxStackSize(64)
      .CreativeCommon("*")
      // Cast slag is stone, not ceramic; takes the stone brick's shape, not the clay one.
      .Shape("game:item/stonebrick")
      .TextureAll(Texture)
      .MaterialDensity(2400)
      .Attribute("materialUnits", SlagBrickUnits)
      // Vanilla's brick behaviours: a thrown brick does damage;
      // loose bricks stack into a ground pile.
      .RootKey(
        "behaviors",
        new object[]
        {
          new
          {
            name = "Throwable",
            properties = new
            {
              damage = 1,
              thrownProjectileCode = "thrownitem",
              damageType = "BluntAttack",
              dropOnImpactChance = 1,
            },
          },
          new
          {
            name = "GroundStorable",
            properties = new
            {
              layout = "Stacking",
              placeRemoveSound = "game:sounds/block/ceramicplace",
              stackingModel = "block/clay/brickpile",
              modelItemsToStackSizeRatio = 1,
              upSolid = true,
              stackingCapacity = 24,
              transferQuantity = 1,
              bulkTransferQuantity = 4,
              collisionBox = new
              {
                x1 = 0,
                y1 = 0,
                z1 = 0,
                x2 = 1,
                y2 = 0.25,
                z2 = 1,
              },
              cbScaleYByLayer = 0.1666666666666667,
            },
          },
        }
      )
      .Attributes(
        new {
          displaycaseable = true,
          shelvable = true,
          displayable = new {
            shelf = new {
              size = new {
                width = 6,
                height = 4.5,
                length = 5,
              },
            },
          },
          onDisplayTransform = new {
            origin = new {
              x = 0.5,
              y = 0,
              z = 0.5,
            },
            scale = 0.7,
          },
        }
      )
      .GuiTransform(
        new {
          translation = new {
            x = 2,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = 149,
            y = -36,
            z = 0,
          },
          origin = new {
            x = 0.5,
            y = 0.256,
            z = 0.5,
          },
          scale = 2.19,
        }
      )
      .TpHandTransform(
        new {
          translation = new {
            x = 0,
            y = 0,
            z = 0,
          },
          rotation = new {
            x = -17,
            y = 8,
            z = -19,
          },
          origin = new {
            x = 0.14,
            y = 0.04,
            z = 0.18,
          },
          scale = 0.46,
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
          scale = 3,
        }
      );

  private static ExItemDef PowderedSlag(string domain) =>
    Common(ExItemDef.Create(domain, "powderedslag", "ore/powderedslag"))
      .Shape("game:item/food/flour")
      .MaterialDensity(500)
      .Attributes(
        new {
          dissolveInWater = true,
          fertilizerProps = new {
            n = 0,
            p = 20,
            k = 5,
            permaboost = new {
              n = 0,
              p = 5,
              k = 0,
              code = "powderedslag",
            },
          },
          fertilizerTextureCode = "potash",
        }
      )
      .GuiTransform(
        new {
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
        }
      )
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

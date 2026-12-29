using System;
using System.Collections.Generic;
using ExpandedLib.Definitions;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The puddler's two long bars: the rabble gathers the stiffening metal into a ball, and the
/// paddle carries the white-hot ball out through the door. Neither is a vanilla tool; the hearth checks
/// which one is held and gates the verb.</summary>
public class PuddlingToolItemDefinitions : IExItemDefProvider {
  /// <summary>The bar the bath is gathered with, one ball per stroke.</summary>
  public const string RabbleCode = "tool-rabble";

  /// <summary>The bar a formed ball is drawn out on.</summary>
  public const string PaddleCode = "tool-paddle";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Tool(domain, RabbleCode, "iiex:item/tool-rabble", 0.8, 48),
      // The paddle's shape file also carries the ball it draws out (`IronBall1`); only the shaft renders here.
      Tool(domain, PaddleCode, "iiex:item/tool-paddle", 0.87, 44)
        .ShapeSelectiveElements("Shaft1/*"),
    ];

  /// <summary>The animation both bars are held with, the vanilla spear's shoulder carry.</summary>
  public const string HeldAnimation = "spearidle";

  /// <summary>Both bars lean against a wall three cells tall, as a vanilla spear does.</summary>
  private const int WallOffY = 3;

  // Fraction of the bar's length from its foot at which the hand holds it: the spear's grip on its shaft.
  private const double GripFraction = 0.3834;

  // Hand-space offset of the grip point from the anchor, in blocks: where the spear's shaft passes the hand.
  private const double GripY = 0.38 / 16;
  private const double GripZ = 0.1 / 16;

  private const double HandScale = 1.0;

  /// <summary>Damage of a hit on a creature, a vanilla iron wrench's.</summary>
  public const double AttackPower = 2.25;

  /// <summary>The strike sound, named with the game's domain: the behaviour resolves a bare path in the item's own.</summary>
  public const string StrikeSound = "game:sounds/player/strike";

  /// <summary>The first-person and third-person hit animation of the vanilla axes, whose frames carry the
  /// strike sound and the damage.</summary>
  public const string HitAnimation = "breaktool";

  // Lays the bar's long axis (model y, from the foot) along the spear's (model x, butt towards the
  // shoulder), pivoting on the grip so the hand holds the bar where it holds the spear.
  private static object HandTransform(int length) {
    double grip = Math.Round(GripFraction * length / 16, 4);
    return new {
      translation = new {
        x = Math.Round(-0.5 / HandScale, 3),
        y = Math.Round((GripY - grip) / HandScale, 3),
        z = Math.Round((GripZ - 0.5) / HandScale, 3),
      },
      rotation = new {
        x = -90,
        y = 0,
        z = -90,
      },
      origin = new {
        x = 0.5,
        y = grip,
        z = 0.5,
      },
      scale = HandScale,
    };
  }

  // The bar leans 16 degrees about its foot at the cell's middle, shrunk so the leaning head (2.4 blocks
  // up) meets the wall cell behind it; the rabble is 48 voxels long and the paddle's shaft 44.
  private static ExItemDef Tool(
    string domain,
    string code,
    string shape,
    double scale,
    int length
  ) =>
    ExItemDef
      .Create(domain, code, $"tools/{code}")
      .Shape(shape)
      .Class<ItemPuddlingTool>()
      .Behavior(
        "GroundStorable",
        new {
          layout = "WallHalves",
          wallOffY = WallOffY,
          ctrlKey = true,
          selectionBox = new {
            x1 = 0,
            y1 = 0,
            z1 = 0,
            x2 = 1,
            y2 = 0.1,
            z2 = 1,
          },
          collisionBox = new {
            x1 = 0,
            y1 = 0,
            z1 = 0,
            x2 = 0,
            y2 = 0,
            z2 = 0,
          },
        }
      )
      .Attribute(
        "groundStorageTransform",
        new {
          translation = new {
            x = 0,
            y = 0.02,
            z = -0.18,
          },
          rotation = new {
            x = 16,
            y = 0,
            z = 0,
          },
          origin = new {
            x = 0.5,
            y = 0,
            z = 0.5,
          },
          scale,
        }
      )
      .Behavior(
        "AnimationAuthoritative",
        new { onlyOnEntity = true, strikeSound = StrikeSound }
      )
      .RootKey("attackpower", AttackPower)
      .RootKey("heldTpHitAnimation", HitAnimation)
      .HeldTpIdleAnimation(HeldAnimation)
      .HeldRightReadyAnimation(HeldAnimation)
      .TpHandTransform(HandTransform(length))
      .TextureAll("game:block/metal/sheet-plain/iron5")
      .MaxStackSize(1)
      .MaterialDensity(7800)
      .Attribute("materialUnits", 200)
      .CreativeCommon("*");
}

using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Storage;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.Stock;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The puddled ball: wrought iron drawn white-hot off the hearth, one per rabbling stroke. Not
/// a stock form; goes straight under the helve to be shingled into a bloom.</summary>
public class WroughtBallItemDefinitions : IExItemDefProvider {
  /// <summary>The item code the helve and the hearth both name.</summary>
  public const string Code = "puddled-ironball";

  /// <summary>Metal in one ball. A heat's pigs at <see cref="ItemPig.PigUnits"/> make
  /// <c>floor(pigs x PigUnits / BallUnits)</c> balls, remainder lost as tap cinder.</summary>
  public const int BallUnits = 50;

  /// <summary>The lump's length along x, width along z and height, in voxels.</summary>
  public const float Length = 5f,
    Width = 3.5f,
    Height = 3.25f;

  private static readonly StorageSpec GroundSpec = ExStorage.Classify(
    new StorageFacts(Length, Width, Height, 0.5, 2)
  );

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    [
      Structures
        .Machines.Stock.StockGround.Lay(
          ExItemDef.Create(domain, Code, "ore/puddled-ironball"),
          GroundSpec
        )
        // The class is what lets a ball go on an anvil and pile onto another one.
        .Class<ItemPuddledBall>()
        .Shape("iiex:item/puddled-ironball")
        .TextureAll("game:item/resource/ironbloom")
        .MaxStackSize(StackRule.Of(64, 100, BallUnits))
        .MaterialDensity(7800)
        .Attribute("materialUnits", BallUnits)
        .Attribute("forgable", true)
        // The lump is 5 x 3.25 x 3.5 vx, flat base at y 0, centred at (8, 1.6, 8); slot and hand turn about that.
        // The hand is the iron bloom's clip and rotation, the lump's centre moved to where the bloom's lies.
        .HeldTpIdleAnimation("holdbothhandslarge")
        // Ends the two-handed carry while the ball is hot and the left hand holds tongs.
        .Behavior("ExTongCarry")
        .GuiTransform(
          new
          {
            translation = new
            {
              x = 0,
              y = 0,
              z = 0,
            },
            rotation = new
            {
              x = -29,
              y = -31,
              z = -180,
            },
            origin = new
            {
              x = 0.5,
              y = 0.1,
              z = 0.5,
            },
            scale = 3,
          }
        )
        .FpHandTransform(
          new
          {
            translation = new
            {
              x = 0,
              y = 0,
              z = 0,
            },
            rotation = new
            {
              x = 1,
              y = 90,
              z = 0,
            },
            scale = 1,
          }
        )
        .TpHandTransform(
          new
          {
            translation = new
            {
              x = -0.71,
              y = -0.05,
              z = -0.29,
            },
            rotation = new
            {
              x = -82,
              y = -170,
              z = 100,
            },
            origin = new
            {
              x = 0.5,
              y = 0.1,
              z = 0.5,
            },
            scale = 1,
          }
        )
        .GroundTransform(
          new
          {
            translation = new
            {
              x = 0,
              y = 0,
              z = 0,
            },
            rotation = new
            {
              x = 0,
              y = 0,
              z = 0,
            },
            origin = new
            {
              x = 0.5,
              y = 0,
              z = 0.5,
            },
            scale = 4.5,
          }
        )
        // The ball comes off the hearth at welding heat and cools in the hand via vanilla's `temperature`.
        .RootKey(
          "combustibleProps",
          new
          {
            meltingPoint = 1500,
            meltingDuration = 30,
            smeltedRatio = 1,
          }
        )
        .CreativeCommon("*"),
      // The ball on the anvil. Its own work item, not vanilla's iron one; see Shingling.WorkItemCode.
      ExItemDef
        .Create(domain, "shingleworkitem", "workitems/shingleworkitem")
        // Its own registered work-item class: vanilla's answers NotWorkable to the helve for a recipe
        // named neither plate nor blistersteel.
        .Class<ItemShingleWorkItem>()
        // The metal variant drives the vanilla voxel render via the ingot-pile "iron" texture.
        .VariantGroup("metal", "iron")
        .TextureAll("game:block/metal/tarnished/iron")
        .MaxStackSize(1)
        .MaterialDensity(7800)
        .Attribute("materialUnits", BallUnits)
        .Attribute("forgable", true)
        .RootKey(
          "combustibleProps",
          new
          {
            meltingPoint = 1500,
            meltingDuration = 30,
            smeltedRatio = 1,
          }
        ),
    ];
}

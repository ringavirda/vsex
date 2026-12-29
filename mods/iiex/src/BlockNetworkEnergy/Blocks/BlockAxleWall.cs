using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;

namespace IronIndustryExpanded.BlockNetworkEnergy.Blocks;

/// <summary>
/// The timber through-wall box: a wall block lined with timber round a wooden bearing, carrying vanilla's wooden
/// axle through a wall on the vanilla mechanical network. Its code begins <c>woodenaxlewall</c>, vanilla's
/// thru-wall axle; it never couples to the <c>mpshaft</c> run.
/// </summary>
[BlockRegister]
public partial class BlockAxleWall : BlockAxle, IExBlockDefProvider {
  #region Code-first definition

  /// <summary>The <c>lang</c> key suffix of the refusal an <c>mpshaft</c> neighbour draws.</summary>
  internal const string MpEnergyRefusal = "iiex-axlewall-mpenergy";

  internal static readonly string[] Bricks =
  [
    "fire",
    "black",
    "brown",
    "cream",
    "gray",
    "orange",
    "red",
    "tan",
    "slag",
  ];

  /// <summary>The woods of vanilla's planks: the pattern woods and the four aged boards.</summary>
  internal static readonly string[] Woods =
  [
    .. PatternItemDefinitions.PatternWoods,
    "aged",
    "veryaged",
    "agedacacia",
    "agedebony",
    "rottenebony",
  ];

  /// <summary>The rocks of the stone box's cobblestone wall: <c>rockwithdeposit</c> less halite, scoria, tuff and
  /// travertine.</summary>
  internal static readonly string[] Rocks = Recipes.RecipeIngredients.Rocks;

  private sealed record Skin(
    string Name,
    string Group,
    string[] States,
    EnumBlockMaterial Material,
    string Sound,
    string? Wall,
    (string Wildcard, string Wall)[] WallByType
  );

  private static readonly Skin[] Skins =
  [
    new(
      "brick",
      "brick",
      Bricks,
      EnumBlockMaterial.Ceramic,
      "game:block/ceramicplace",
      null,
      []
    ),
    new(
      "rock",
      "rock",
      Rocks,
      EnumBlockMaterial.Stone,
      "game:block/loosestone",
      "game:block/stone/cobblestone/{rock}1",
      []
    ),
    new(
      "wood",
      "wood",
      Woods,
      EnumBlockMaterial.Wood,
      "game:block/planks",
      "game:block/wood/planks/{wood}1",
      [
        ("*-aged-*", "game:block/wood/planks/aged/aged1"),
        ("*-veryaged-*", "game:block/wood/planks/aged/veryaged1"),
        ("*-agedacacia-*", "game:block/wood/planks/aged/acacia1"),
        ("*-agedebony-*", "game:block/wood/planks/aged/ebony1"),
        ("*-rottenebony-*", "game:block/wood/planks/rottenebony1"),
      ]
    ),
  ];

  /// <summary>The timber box in each wall material, brick, rock and planks, each its own def under one code: the
  /// wall block's skin on every face, the lining and bearing in vanilla's generic plank.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    Skins.Select(skin => SkinDef(domain, skin));

  private static ExBlockDef SkinDef(string domain, Skin skin) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "woodenaxlewall", $"mpenergy/axlewall/{skin.Name}")
      .Class<BlockAxleWall>()
      .EntityClass<BlockEntityAxleWall>()
      .EntityBehavior<BEBehaviorMPAxleWall>(
        new JObject { ["withStands"] = false }
      )
      .Material(skin.Material)
      .Sound("place", skin.Sound)
      .MaxStackSize(16)
      .Attribute(
        "axleStandLocWest",
        "game:block/wood/mechanics/axle-stand-west"
      )
      .Attribute(
        "axleStandLocEast",
        "game:block/wood/mechanics/axle-stand-east"
      )
      .Handbook("woodenaxlewall-*")
      .VariantGroup(skin.Group, skin.States)
      .VariantGroup("rotation", "ns", "we", "ud")
      .ShapeByType("*-ns", $"{domain}:mpenergy/axlewall", rotateY: 0)
      .ShapeByType("*-we", $"{domain}:mpenergy/axlewall", rotateY: 90)
      .ShapeByType("*-ud", $"{domain}:mpenergy/axlewall-ud");
    if (skin.Wall == null)
      def.LaidBrick("wall", "*-slag-*");
    else
      def.Texture("wall", skin.Wall);
    def.Texture("plank", GenericPlank).Texture("wood", GenericPlank);
    foreach ((string wildcard, string wall) in skin.WallByType)
      def.TextureByType(wildcard, "wall", wall)
        .TextureByType(wildcard, "plank", GenericPlank)
        .TextureByType(wildcard, "wood", GenericPlank);
    return def.CreativeCommon("*-ud")
      .SingleCollisionBox(0f, 0f, 0f, 1f, 1f, 1f)
      .SingleSelectionBox(0f, 0f, 0f, 1f, 1f, 1f)
      .SideSolid(true)
      .RootKeyByType(
        "sideopaqueByType",
        "*-ns",
        new { north = false, south = false }
      )
      .RootKeyByType(
        "sideopaqueByType",
        "*-we",
        new { west = false, east = false }
      )
      .RootKeyByType(
        "sideopaqueByType",
        "*-ud",
        new { up = false, down = false }
      )
      .LightAbsorption(99)
      .Drop("block", $"{domain}:woodenaxlewall-{{{skin.Group}}}-ud");
  }

  private const string GenericPlank = "game:block/wood/planks/generic";

  #endregion

  #region Placement

  public override bool TryPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack itemstack,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    if (!CanPlaceBlock(world, byPlayer, blockSel, ref failureCode))
      return false;

    string rotation =
      NeighbourRotation(world, blockSel.Position)
      ?? FacingRotation(byPlayer, blockSel);
    if (MeetsMpEnergy(world, blockSel.Position, rotation)) {
      failureCode = MpEnergyRefusal;
      return false;
    }

    BlockAxleWall target =
      world.GetBlock(CodeWithVariant("rotation", rotation)) as BlockAxleWall
      ?? this;
    return target.PlaceAsAxle(
      world,
      byPlayer,
      itemstack,
      blockSel,
      ref failureCode
    );
  }

  private bool PlaceAsAxle(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack itemstack,
    BlockSelection blockSel,
    ref string failureCode
  ) =>
    base.TryPlaceBlock(world, byPlayer, itemstack, blockSel, ref failureCode);

  /// <summary>The axis of the first vanilla mechanical neighbour presenting a connector toward <paramref name="pos"/>,
  /// as <c>BlockAxle.TryPlaceBlock</c> snaps an axle; null when none does.</summary>
  private string? NeighbourRotation(IWorldAccessor world, BlockPos pos) {
    foreach (BlockFacing face in BlockFacing.ALLFACES) {
      BlockPos at = pos.AddCopy(face);
      if (
        world.BlockAccessor.GetBlock(at) is IMechanicalPowerBlock neighbour
        && neighbour.HasMechPowerConnectorAt(world, at, face.Opposite, this)
      )
        return AxisOf(face);
    }
    return null;
  }

  /// <summary>The axis from the player's look: <c>ud</c> past 45 degrees up or down, else <c>ns</c> or <c>we</c> from
  /// the horizontal facing.</summary>
  private static string FacingRotation(
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    BlockFacing[] look = SuggestedHVOrientation(byPlayer, blockSel);
    return look[1] != null ? "ud" : AxisOf(look[0]);
  }

  private static string AxisOf(BlockFacing face) =>
    face.Axis switch {
      EnumAxis.Y => "ud",
      EnumAxis.X => "we",
      _ => "ns",
    };

  /// <summary>Whether an <c>mpshaft</c> node presents a connector on either axis face of a box of
  /// <paramref name="rotation"/> at <paramref name="pos"/>.</summary>
  private static bool MeetsMpEnergy(
    IWorldAccessor world,
    BlockPos pos,
    string rotation
  ) =>
    rotation.Any(letter => {
      BlockFacing face = BlockFacing.FromFirstLetter(letter);
      return world.BlockAccessor.GetBlock(pos.AddCopy(face))
          is BlockNetworkNode { NetworkType: "mpshaft" } node
        && node.HasConnectorAt(face.Opposite);
    });

  #endregion
}

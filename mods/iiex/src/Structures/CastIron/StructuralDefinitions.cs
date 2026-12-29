using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.CastIron.Railings;
using IronIndustryExpanded.Structures.CastIron.Stairs;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.CastIron;

/// <summary>
/// Code-first blocktypes of the cast-iron structural set.
/// </summary>
public class StructuralDefinitions : IExBlockDefProvider {
  /// <summary>The brick a floor is built on: fire brick, the seven coloured courses and slag brick.</summary>
  public static readonly string[] Bricks =
  [
    "fire",
    .. RecipeIngredients.Bricks,
    "slag",
  ];

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      Column(domain),
      Floor(domain),
      WallBox(domain),
      Beam(domain),
      Bracket(domain),
      Stairs(domain),
      GratingStairs(domain),
      Grating(domain),
      Railing(domain),
      RakingRailing(domain),
      Binder(domain),
    ];

  /// <summary>A column part, round or square, a base, a shaft or a head, upright only, solid on its underside as a base and on its top as a head. Placed and taken off by hand assembly, one iiex:bolt a placement.</summary>
  private static ExBlockDef Column(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "castiron-column", "structural/column")
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkIron)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(64)
      .StorageFlags(257)
      .Handbook("castiron-column-*")
      .VariantGroup("section", "round", "square")
      .VariantGroup("part", "base", "shaft", "head")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .LightAbsorption(0)
      .EmitSideAo(false)
      .SideOpaque(false)
      .HandAssembly("game:wrench-*", "iiex:bolt", 1)
      .CreativeCommon("*");
    foreach (string section in new[] { "round", "square" })
      foreach (
        (string part, double half, string solid) in new[]
        {
        ("base", 0.3125, "down"),
        ("shaft", 0.28125, ""),
        ("head", 0.3125, "up"),
        }
      ) {
        var faces = new Dictionary<string, bool> { ["all"] = false };
        if (solid != "")
          faces[solid] = true;
        def = def.ShapeByType(
            $"*-{section}-{part}",
            $"{domain}:castiron/column-{section}-{part}"
          )
          .RootKeyByType("sidesolidByType", $"*-{section}-{part}", faces)
          .RootKeyByType(
            "collisionboxByType",
            $"*-{section}-{part}",
            ColumnBox(half)
          )
          .RootKeyByType(
            "selectionboxByType",
            $"*-{section}-{part}",
            ColumnBox(half)
          )
          .AttributeByType(
            "materialUnitsByType",
            $"*-{section}-{part}",
            ColumnUnits(section, part)
          );
      }
    return def;
  }

  /// <summary>The column part's plain casting plus its flanges: a flange on a base's top and a head's bottom, one on each end of a shaft.</summary>
  private static int ColumnUnits(string section, string part) =>
    (section, part) switch {
      ("round", "base") => StructuralCastItemDefinitions.ColumnRoundBaseUnits
        + StructuralCastItemDefinitions.FlangeRoundUnits,
      ("round", "shaft") => StructuralCastItemDefinitions.ColumnRoundShaftUnits
        + 2 * StructuralCastItemDefinitions.FlangeRoundUnits,
      ("round", _) => StructuralCastItemDefinitions.ColumnRoundHeadUnits
        + StructuralCastItemDefinitions.FlangeRoundUnits,
      (_, "base") => StructuralCastItemDefinitions.ColumnSquareBaseUnits
        + StructuralCastItemDefinitions.FlangeSquareUnits,
      (_, "shaft") => StructuralCastItemDefinitions.ColumnSquareShaftUnits
        + 2 * StructuralCastItemDefinitions.FlangeSquareUnits,
      _ => StructuralCastItemDefinitions.ColumnSquareHeadUnits
        + StructuralCastItemDefinitions.FlangeSquareUnits,
    };

  private static object ColumnBox(double half) =>
    new {
      x1 = 0.5 - half,
      y1 = 0,
      z1 = 0.5 - half,
      x2 = 0.5 + half,
      y2 = 1,
      z2 = 0.5 + half,
    };

  /// <summary>A brick block under two chequer plates, solid on every face and opaque on top and bottom.</summary>
  private static ExBlockDef Floor(string domain) =>
    ExBlockDef
      .Create(domain, "castiron-floor", "structural/floor")
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkIron)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(64)
      .Handbook("castiron-floor-*")
      .Attribute(MoltenSpill.FloorAttribute, "cast")
      .VariantGroup("brick", Bricks)
      .Shape($"{domain}:castiron/floor")
      .LaidBrick("fire1", "*-slag")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .TextureByType("*-slag", "cast-iron1", "iiex:block/metal/castiron")
      .SideSolid(true)
      .SideOpaque(
        new {
          all = false,
          up = true,
          down = true,
        }
      )
      .LightAbsorption(99)
      .CreativeCommon("*");

  /// <summary>A brick block with a cast box let into the face turned to the player who placed it, solid on every face and opaque on all but that one.</summary>
  private static ExBlockDef WallBox(string domain) {
    ExBlockDef def = Faced(
        domain,
        "castiron-wallbox",
        "structural/wallbox",
        "castiron/wallbox"
      )
      .SideSolid(true)
      .LightAbsorption(99);
    foreach (
      (string side, string open) in new[]
      {
        ("n", "south"),
        ("e", "west"),
        ("s", "north"),
        ("w", "east"),
      }
    )
      def = def.RootKeyByType(
        "sideopaqueByType",
        $"*-{side}",
        new Dictionary<string, bool> { ["all"] = true, [open] = false }
      );
    return def;
  }

  /// <summary>A cast I-beam lying along one axis, laid on column heads or on other beams, north drawn as south and east as west. Placed and taken off by hand assembly, one iiex:bolt a placement.</summary>
  private static ExBlockDef Beam(string domain) =>
    ExBlockDef
      .Create(domain, "castiron-beam", "structural/beam")
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkIron)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(
        StackRule.Metal(StructuralCastItemDefinitions.BeamAssemblyUnits)
      )
      .StorageFlags(257)
      .Behavior("ExOrientable")
      .Handbook("castiron-beam-*")
      .SideVariant()
      .ShapeSpunPerOrientation($"{domain}:castiron/beam")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Attribute(
        "materialUnits",
        StructuralCastItemDefinitions.BeamAssemblyUnits
      )
      .RootKey("collisionbox", BeamBox())
      .RootKey("selectionbox", BeamBox())
      .NonSolid()
      .LightAbsorption(0)
      .EmitSideAo(false)
      .HandAssembly("game:wrench-*", "iiex:bolt", 1)
      .CreativeCommon("*-n");

  private static object BeamBox() =>
    new {
      x1 = 0.1875,
      y1 = 0,
      z1 = 0,
      x2 = 0.8125,
      y2 = 1,
      z2 = 1,
      rotateYByType = new Dictionary<string, object> {
        ["*-n"] = 0,
        ["*-e"] = 90,
        ["*-s"] = 0,
        ["*-w"] = 90,
      },
    };

  /// <summary>A cast bracket bolted to a wall, its back plate on the wall it was placed against, solid on top and on its back, north drawn with its back plate to the north. Placed and taken off by hand assembly, one iiex:bolt a placement.</summary>
  private static ExBlockDef Bracket(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "castiron-bracket", "structural/bracket")
      .Class<BlockCastIronBracket>()
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkIron)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(StackRule.Metal(StructuralCastItemDefinitions.BracketUnits))
      .StorageFlags(257)
      .Behavior("ExOrientable")
      .Handbook("castiron-bracket-*")
      .SideVariant()
      .ShapeSpunPerOrientation($"{domain}:castiron/bracket")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Attribute("materialUnits", StructuralCastItemDefinitions.BracketUnits)
      .RootKey("collisionbox", BracketBox())
      .RootKey("selectionbox", BracketBox())
      .LightAbsorption(0)
      .EmitSideAo(false)
      .HandAssembly("game:wrench-*", "iiex:bolt", 1)
      .CreativeCommon("*-n");
    foreach (
      (string side, string back) in new[]
      {
        ("n", "north"),
        ("e", "east"),
        ("s", "south"),
        ("w", "west"),
      }
    )
      def = def.RootKeyByType(
        "sidesolidByType",
        $"*-{side}",
        new Dictionary<string, bool> {
          ["all"] = false,
          ["up"] = true,
          [back] = true,
        }
      );
    return def.SideOpaque(false);
  }

  private static object BracketBox() =>
    new {
      x1 = 0.1875,
      y1 = 0,
      z1 = 0,
      x2 = 0.8125,
      y2 = 1,
      z2 = 0.625,
      rotateYByType = new Dictionary<string, object> {
        ["*-n"] = 0,
        ["*-e"] = 270,
        ["*-s"] = 180,
        ["*-w"] = 90,
      },
    };

  /// <summary>A brick stair with a chequer plate on each tread, facing four ways, bare or snow-capped, standing up only, holding its railings and newel posts in a block entity.</summary>
  private static ExBlockDef Stairs(string domain) {
    const string free = "castiron/stairs";
    const string snow = "castiron/stairs-snow";
    ExBlockDef def = ExBlockDef
      .Create(domain, "castiron-stairs", "structural/stairs")
      .Class<BlockCastIronStairs>()
      .EntityClass<BlockEntityCastIronStair>()
      .LightAbsorption(0)
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkIron)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(64)
      .Resistance(2f)
      .Behavior(
        "WrenchOrientable",
        new { baseCode = "castiron-stairs-{brick}-up-*-{cover}" }
      )
      .Handbook("castiron-stairs-*-up-north-free")
      .VariantGroup("brick", Bricks)
      .VariantGroup("updown", "up")
      .VariantGroupFromProperties("game:abstract/horizontalorientation")
      .VariantGroup("cover", "free", "snow")
      .Attribute("noDownVariant", true)
      .Layout($"{domain}:structural/stairs")
      .Attribute("chiselShapeFromCollisionBox", true)
      .Attribute("partialAttachable", true)
      .LaidBrick("fire1", "*-slag-*")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .RootKeyByType("faceCullModeByType", "*-snow-*", "NeverCull")
      .RootKeyByType("faceCullModeByType", "*-free-*", "Stairs")
      .Attribute("drawReach", new { up = 1.375 });
    foreach (
      (
        string side,
        int angle,
        double[] barrier,
        int[] bareView,
        int[] snowView
      ) in new (string, int, double[], int[], int[])[]
      {
        ("north", 0, [1.0, 0.5, 0.5, 0.5], [-30, 140, 0], [-20, 55, 0]),
        ("west", 90, [0.5, 0.5, 0.5, 1.0], [-30, 50, 0], [-20, -35, 0]),
        ("south", 180, [0.5, 0.5, 1.0, 0.5], [-30, 40, 0], [-20, 65, 0]),
        ("east", 270, [0.5, 1.0, 0.5, 0.5], [-30, -50, 0], [-20, 35, 0]),
      }
    )
      def = def.AttributeByType(
          "itemViewsByType",
          $"*-up-{side}-free",
          new { guiRotation = bareView }
        )
        .AttributeByType(
          "itemViewsByType",
          $"*-up-{side}-snow",
          new { guiRotation = snowView }
        )
        .AttributeByType(
          "liquidBarrierOnSidesByType",
          $"*-up-{side}-*",
          barrier
        )
        .ShapeByType($"*-up-{side}-free", $"{domain}:{free}", rotateY: angle)
        .ShapeByType($"*-up-{side}-snow", $"{domain}:{snow}", rotateY: angle)
        .RootKeyByType(
          "sideSolidOpaqueAoByType",
          $"*-up-{side}-*",
          side switch {
            "north" => new {
              all = false,
              down = true,
              north = true,
            },
            "west" => new {
              all = false,
              down = true,
              west = true,
            },
            "south" => new {
              all = false,
              down = true,
              south = true,
            },
            _ => new {
              all = false,
              down = true,
              east = true,
            },
          }
        )
        .RootKeyByType(
          "sideopaqueByType",
          $"*-up-{side}-*",
          new { down = false }
        );
    return def.RootKey("collisionSelectionBoxes", StairBoxes())
      .CreativeCommon("*-up-north-free");
  }

  /// <summary>The stair's two steps; the frame is a stair climbing south, turned to the facing by <c>rotateYByType</c>.</summary>
  private static object[] StairBoxes() =>
    [
      new
      {
        x1 = 0,
        y1 = 0,
        z1 = 0,
        x2 = 1,
        y2 = 0.5,
        z2 = 1,
      },
      new
      {
        x1 = 0,
        y1 = 0.5,
        z1 = 0.5,
        x2 = 1,
        y2 = 1,
        z2 = 1,
        rotateYByType = StairTurn(),
      },
    ];

  /// <summary>The turn, by facing, of a box drawn in the frame of a stair climbing south.</summary>
  private static Dictionary<string, object> StairTurn() =>
    new() {
      ["*-north-*"] = 180,
      ["*-east-*"] = 90,
      ["*-south-*"] = 0,
      ["*-west-*"] = 270,
      ["*-north"] = 180,
      ["*-east"] = 90,
      ["*-south"] = 0,
      ["*-west"] = 270,
    };

  /// <summary>Two grating treads on a pair of raking buckstay strings, with no brick, no solid or opaque face and an open riser, facing four ways, standing up only, holding its railings and newel posts in a block entity.</summary>
  private static ExBlockDef GratingStairs(string domain) {
    const string shape = "castiron/gratestairs";
    ExBlockDef def = ExBlockDef
      .Create(domain, "castiron-gratestairs", "structural/gratestairs")
      .HiddenInHand()
      .Class<BlockCastIronStairs>()
      .EntityClass<BlockEntityCastIronStair>()
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkGrating)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(
        StackRule.Metal(StructuralCastItemDefinitions.GratingStairsUnits)
      )
      .StorageFlags(257)
      .Behavior("WrenchOrientable", new { baseCode = "castiron-gratestairs-*" })
      .Layout($"{domain}:structural/gratestairs")
      .Handbook("castiron-gratestairs-north")
      .VariantGroupFromProperties("game:abstract/horizontalorientation")
      .Attribute(
        "materialUnits",
        StructuralCastItemDefinitions.GratingStairsUnits
      )
      .Attribute("chiselShapeFromCollisionBox", true)
      .Attribute("canChisel", true)
      .Attribute(
        "drawReach",
        new {
          up = 1.375,
          down = 0.19,
          sides = 0.06,
        }
      )
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .NonSolid()
      .LightAbsorption(0)
      .EmitSideAo(false);
    def = def.RootKey("collisionSelectionBoxes", GratingStairBoxes());
    foreach (
      (string side, int angle, int[] view) in new (string, int, int[])[]
      {
        ("north", 0, [-30, 140, 0]),
        ("west", 90, [-30, 50, 0]),
        ("south", 180, [-30, 40, 0]),
        ("east", 270, [-30, -50, 0]),
      }
    ) {
      def = def.AttributeByType(
        "itemViewsByType",
        $"*-{side}",
        new { guiRotation = view }
      );
      def = def.ShapeByType($"*-{side}", $"{domain}:{shape}", rotateY: angle);
    }
    return def.CreativeCommon("*-north");
  }

  /// <summary>The two treads, each 2 voxels thick, in the frame of <see cref="StairBoxes"/>.</summary>
  private static object[] GratingStairBoxes() =>
    [
      new
      {
        x1 = 0,
        y1 = 0.375,
        z1 = 0,
        x2 = 1,
        y2 = 0.5,
        z2 = 0.5,
        rotateYByType = StairTurn(),
      },
      new
      {
        x1 = 0,
        y1 = 0.875,
        z1 = 0.5,
        x2 = 1,
        y2 = 1,
        z2 = 1,
        rotateYByType = StairTurn(),
      },
    ];

  /// <summary>A cast panel level with the floors, solid on top only and open to light. The chisel takes it as its 2-voxel sheet, in survival too, and further panels add their voxels as material.</summary>
  private static ExBlockDef Grating(string domain) =>
    ExBlockDef
      .Create(domain, "castiron-grating", "structural/grating")
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkGrating)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(StackRule.Metal(StructuralCastItemDefinitions.GratingUnits))
      .StorageFlags(257)
      .Handbook("castiron-grating")
      .Views(ItemViewKind.Partial, new Vec3d(-50, 45, 0))
      .Shape($"{domain}:castiron/grating")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Attribute("materialUnits", StructuralCastItemDefinitions.GratingUnits)
      .Attribute("canChisel", true)
      .Attribute("chiselShapeFromCollisionBox", true)
      .RootKey("collisionbox", GratingBox())
      .RootKey("selectionbox", GratingBox())
      .SideSolid(new { all = false, up = true })
      .SideOpaque(false)
      .LightAbsorption(0)
      .EmitSideAo(false)
      .CreativeCommon("*");

  private static object GratingBox() =>
    new {
      x1 = 0,
      y1 = 0.875,
      z1 = 0,
      x2 = 1,
      y2 = 1,
      z2 = 1,
    };

  /// <summary>The railing cell: one block holding straight railings by edge, corner railings and newel posts by corner, drawn and boxed by its block entity, with no solid face, no variants and no creative tab.</summary>
  private static ExBlockDef Railing(string domain) =>
    ExBlockDef
      .Create(domain, "castiron-railing", "structural/railing")
      .Class<BlockCastIronRailing>()
      .EntityClass<BlockEntityCastIronRailing>()
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkIron)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(64)
      .Shape($"{domain}:castiron/railing-straight")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Attribute("ignoreServerReplaceableTest", true)
      .Layout($"{domain}:structural/railing")
      .NonSolid()
      .LightAbsorption(0)
      .EmitSideAo(false);

  /// <summary>A raking railing of one hand or both, facing the four ways a stair climbs, standing in the cell above a stair and drawn and boxed as that stair's own rail is, with no solid or opaque face and no creative tab.</summary>
  private static ExBlockDef RakingRailing(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "castiron-rakingrailing", "structural/rakingrailing")
      .Class<BlockCastIronRakingRailing>()
      .EntityClass<BlockEntityCastIronStair>()
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkIron)
      .Sound("place", "game:block/anvil")
      .HandbookExclude()
      .Layout($"{domain}:structural/rakingrailing")
      .VariantGroup("hand", "left", "right", "both")
      .VariantGroupFromProperties("game:abstract/horizontalorientation")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Attribute("drawReach", new { up = 1.375, down = 0.5 })
      .NonSolid()
      .LightAbsorption(0)
      .EmitSideAo(false);
    foreach (
      (string side, int angle) in new[]
      {
        ("north", 0),
        ("west", 90),
        ("south", 180),
        ("east", 270),
      }
    )
      foreach (string hand in new[] { "left", "right", "both" })
        def = def.ShapeByType(
          $"*-{hand}-{side}",
          $"{domain}:castiron/railing-raking-{hand}",
          rotateY: angle
        );
    return def;
  }

  /// <summary>A wrought tie bar standing against one side of its cell, with no solid face.</summary>
  private static ExBlockDef Binder(string domain) =>
    ExBlockDef
      .Create(domain, "binder", "binder")
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", IiexSounds.WalkIron)
      .Sound("place", "game:block/anvil")
      .MaxStackSize(64)
      .Behavior("ExOrientable")
      .Handbook("binder-*")
      .Views(ItemViewKind.Multicell, new Vec3d(-20, 45, 0))
      .SideVariant()
      .ShapeSpunPerOrientation($"{domain}:binder")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .RootKey("collisionbox", BinderBox())
      .RootKey("selectionbox", BinderBox())
      .NonSolid()
      .LightAbsorption(0)
      .EmitSideAo(false)
      .CreativeCommon("*-n");

  private static object BinderBox() =>
    new {
      x1 = 0.375,
      y1 = 0,
      z1 = 0,
      x2 = 0.625,
      y2 = 1,
      z2 = 0.25,
      rotateYByType = new Dictionary<string, object> {
        ["*-n"] = 0,
        ["*-w"] = 90,
        ["*-s"] = 180,
        ["*-e"] = 270,
      },
    };

  // The slot's own turn plus a half turn: the iron of these sides faces away from the slot's viewer.
  private static readonly double[] IronFaceTurn = [-22.6, 134.7, 0];

  private static ExBlockDef Faced(
    string domain,
    string code,
    string path,
    string shape
  ) =>
    ExBlockDef
      .Create(domain, code, path)
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/anvil")
      .MaxStackSize(64)
      .Behavior("ExOrientable")
      .Handbook($"{code}-*")
      .VariantGroup("brick", Bricks)
      .SideVariant()
      .ShapeSpunPerOrientation($"{domain}:{shape}", 180)
      .LaidBrick("fire1", "*-slag-*")
      .Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .AttributeByType(
        "itemViewsByType",
        "*-n",
        new { guiRotation = IronFaceTurn }
      )
      .AttributeByType(
        "itemViewsByType",
        "*-w",
        new { guiRotation = IronFaceTurn }
      )
      .CreativeCommon("*-n");
}

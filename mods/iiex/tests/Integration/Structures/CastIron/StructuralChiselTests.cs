using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Structural;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The cast-iron grating under the game's own chisel: accepted in survival, opened as its sheet, and the cast-iron texture on every chiselled face of the grating, the stairs and the floor.</summary>
public class StructuralChiselTests {
  private static readonly BlockPos Pos = new(64, 64, 64);

  private static TestWorld Stand(params string[] codes) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass(
      "WrenchOrientable",
      typeof(BlockBehaviorWrenchOrientable)
    );
    foreach (ExBlockDef def in StructuralDefinitions.Definitions("iiex"))
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (codes.Any(c => variant.Code == "iiex:" + c))
          world.DefineBlock(def, variant);
    return world;
  }

  private static Block Grating(TestWorld world) {
    Block grating = world.World.GetBlock(
      new AssetLocation("iiex:castiron-grating")
    );
    // The microblock reads its materials by index into the block list, which the world answers in registration order.
    var byId = new Block[grating.Id + 1];
    byId[0] = world.Air;
    byId[grating.Id] = grating;
    world.World.Blocks.Returns(byId);
    return grating;
  }

  // Fails when the grating loses canChisel: the game's check then refuses it in survival under stonewood, as it does any metal.
  [Fact]
  public void The_grating_is_accepted_as_chisel_material_in_survival_under_stonewood() {
    TestWorld world = Stand("castiron-grating");
    world.Config.Tree.SetString("microblockChiseling", "stonewood");
    TestPlayer player = world.Player();
    player.GameMode = EnumGameMode.Survival;

    Assert.True(
      ItemChisel.IsValidChiselingMaterial(
        world.Api,
        Pos,
        Grating(world),
        player.Player
      )
    );
  }

  // Fails when chiselShapeFromCollisionBox is dropped (the grating then opens as 4096 voxels, a whole cube) or a second grating adds none.
  [Fact]
  public void The_grating_opens_as_its_sheet_and_each_further_grating_adds_a_sheet() {
    TestWorld world = Stand("castiron-grating");
    Block grating = Grating(world);
    var chisel = new BlockEntityChisel { Api = world.Api, Pos = Pos };

    chisel.WasPlaced(grating, null);
    Assert.Equal(512, chisel.AvailMaterialQuantities[0]);

    chisel.AddMaterial(grating, out _, false);
    Assert.Equal(1024, chisel.AvailMaterialQuantities[0]);
    Assert.Single(chisel.BlockIds);
  }

  // Fails when a face of the chiselled block finds no texture the game's lookup reads, or the first texture the lookup falls back to is not the cast iron.
  [Theory]
  [InlineData("castiron-grating")]
  [InlineData("castiron-floor-fire")]
  [InlineData("castiron-floor-slag")]
  [InlineData("castiron-stairs-fire-up-north-free")]
  [InlineData("castiron-stairs-slag-up-north-snow")]
  public void Every_chiselled_face_takes_the_cast_iron_texture(string code) {
    TestWorld world = Stand(code);
    Block block = world.World.GetBlock(new AssetLocation("iiex:" + code));

    IEnumerable<string> faces = BlockFacing.ALLFACES.Select(f => f.Code);
    Assert.DoesNotContain(block.Textures.Keys, faces.Contains);
    Assert.DoesNotContain(
      new[] { "vertical", "horizontal", "all", "material" },
      block.Textures.ContainsKey
    );
    Assert.Equal(
      "iiex:block/metal/castiron",
      block.Textures.First().Value.Base.ToString()
    );
  }
}

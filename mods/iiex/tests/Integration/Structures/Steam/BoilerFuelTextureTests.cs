using System.Collections.Generic;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Boiler.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins <see cref="BlockEntityBoiler.FuelTexturePath"/>, the bed's FuelCode to the charged item's texture path.</summary>
public class BoilerFuelTextureTests {
  private static BlockEntityBoilerCornish Boiler(TestWorld world) {
    var be = new BlockEntityBoilerCornish {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(new Block(), "iiex:boilercornish-n", 1),
    };
    world.Attach(be);
    return be;
  }

  /// <summary>Hosts a bare fuel bed on <paramref name="be"/> by adding it to <c>Behaviors</c> directly.</summary>
  private static BEBehaviorFuelBed Bed(BlockEntityBoilerCornish be) {
    var bed = new BEBehaviorFuelBed(be);
    be.Behaviors.Add(bed);
    return bed;
  }

  [Fact]
  public void A_bed_holding_a_coal_the_boiler_never_declared_resolves_to_its_own_texture() {
    var world = new TestWorld();
    BlockEntityBoilerCornish boiler = Boiler(world);
    BEBehaviorFuelBed bed = Bed(boiler);

    // Lignite has no explicit Texture() declaration on BoilerShell.
    Item lignite = world.RegisterItem("game:ore-lignite");
    var lignitePath = new AssetLocation("game:item/resource/ore/lignite1");
    lignite.Textures = new Dictionary<string, CompositeTexture> {
      ["all"] = new CompositeTexture(lignitePath),
    };
    bed.TryAdd(new ItemStack(lignite, 4), 4);

    Assert.Equal(lignitePath, boiler.FuelTexturePath());
  }

  [Fact]
  public void An_empty_bed_answers_no_path() {
    var world = new TestWorld();
    BlockEntityBoilerCornish boiler = Boiler(world);
    Bed(boiler); // hosted, never charged

    Assert.Null(boiler.FuelTexturePath());
  }

  [Fact]
  public void A_fuel_code_that_no_longer_resolves_answers_no_path() {
    var world = new TestWorld();
    BlockEntityBoilerCornish boiler = Boiler(world);
    BEBehaviorFuelBed bed = Bed(boiler);

    // Never registered with the world.
    var ghost = new Item {
      Code = new AssetLocation("othermod:ghostcoal"),
      ItemId = 999,
      CombustibleProps = new CombustibleProperties { BurnTemperature = 1200 },
    };
    bed.TryAdd(new ItemStack(ghost, 2), 2);

    Assert.Null(boiler.FuelTexturePath());
  }
}

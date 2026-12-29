using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using static IronIndustryExpanded.Tests.FurnaceLayoutRig;

namespace IronIndustryExpanded.Tests;

/// <summary>The charging door's tank takes burden of one grade band as one stack, at the weighted grade.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class ChargeHopperGradeTests {
  private static readonly BlockPos Anchor = new(0, 16, 0);

  /// <summary>A standing cold blast furnace with its real top part, shutter lifted, in the cell its drawing puts one
  /// in.</summary>
  private static (
    BlockEntityBlastFurnaceCold core,
    StructureRig rig,
    BlockEntityTunnelDoor hopper
  ) Standing(string side = "north") {
    var core = new BlockEntityBlastFurnaceCold();
    StructureRig rig = Stand(
      core,
      BlockColdBlastHearth.Definitions("iiex").Single(),
      Anchor,
      "iiex:furnace-coldblasthearth",
      side
    );

    rig.World.RegisterItem("iiex:burden");
    rig.World.RegisterItem("iiex:remeltburden");
    rig.World.RegisterItem("game:coke");
    rig.World.RegisterItem("iiex:chargingbox");
    // The shaft's second fuel.
    rig.World.RegisterItem("game:charcoal");

    // The charge pile and its entity class.
    rig.World.RegisterBlockEntityFactory(
      "iiex.BlockEntityChargePile",
      () => new BlockEntityChargePile()
    );
    Block pile = TestBlocks.Configure(
      new Block(),
      BlockChargePile.PileCode.ToShortString(),
      950,
      ("type", "chargepile")
    );
    pile.EntityClass = "iiex.BlockEntityChargePile";
    rig.World.Register(pile);

    // The hopper cell and the code it wants come off the raised structure.
    var (hopperPos, wanted) = rig.Cells.Single(c =>
      c.Wanted.StartsWith("iiex:furnace-coldblasttop", StringComparison.Ordinal)
    );
    var block = TestBlocks.Configure(
      new BlockColdBlastTop(),
      wanted,
      80,
      ("side", wanted[(wanted.LastIndexOf('-') + 1)..])
    );
    var hopper = new BlockEntityTunnelDoor {
      Pos = hopperPos.Copy(),
      Block = block,
    };
    rig.World.Place(hopperPos, block, hopper);
    rig.World.Attach(hopper);
    hopper.Toggle();

    return (core, rig, hopper);
  }

  private static ItemStack Stamped(StructureRig rig, int size, float flux) {
    var stack = new ItemStack(
      rig.World.World.GetItem(new AssetLocation("iiex:burden")),
      size
    );
    Burden.Write(stack, new BurdenMix(1f - flux, flux, 0f));
    return stack;
  }

  // Fails when a second box of the same band is refused (mutant: IsMergeable compares the stamps for equality) or
  // the tank keeps the first stamp (mutant: BlendTank dropped).
  [Fact]
  public void The_tank_takes_burden_of_its_band_at_the_weighted_grade() {
    var (_, rig, be) = Standing();
    Assert.True(be.TryDeposit(Stamped(rig, 12, 0.034f)));

    Assert.True(be.TryDeposit(Stamped(rig, 12, 0.0434f)));

    Assert.Equal(24, be.TankCount);
    Assert.Equal(0.0387f, Burden.Read(be.TankContents).FluxFrac, 4);
  }

  // Fails when burden of another band joins the tank (mutant: SameGrade true for any two burden stacks).
  [Fact]
  public void The_tank_refuses_burden_of_another_band() {
    var (_, rig, be) = Standing();
    Assert.True(be.TryDeposit(Stamped(rig, 12, 0.05f)));

    Assert.False(be.TryDeposit(Stamped(rig, 12, 0.15f)));
    Assert.Equal(12, be.TankCount);
  }
}

using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkPipe.BlockEntities;
using IronIndustryExpanded.BlockNetworkPipe.Blocks;
using IronIndustryExpanded.BlockStructures.CastAnvil;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.BlockEntities;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A right button held on a control of the alpha: a toggle flips once however long the button is down and
/// again on the next press; a control that repeats by design still repeats.</summary>
[Collection(IiexWorldCollection.Name)]
public class HeldClickTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private const float HoldSeconds = 3f;

  private sealed record Toggle(
    Func<int> Press,
    Func<int> Back,
    Func<object> State,
    IDisposable? Owned = null
  );

  public static TheoryData<string> Toggles =>
    [
      "charging door",
      "puddling main door",
      "puddling small door",
      "damper",
      "hollow fire leaf",
      "hollow fire cock",
      "coupling",
      "helve prop",
      "hand valve",
      "ladle stopper",
      "long flask cope",
      "shear blades",
      "lathe cutter",
    ];

  internal static void Complete(BlockEntity be) {
    var rcc = (ExRightClickConstruction)
      ReflectionHelpers.GetField(
        be.GetBehavior<ExRightClickConstructable>()!,
        "rcc"
      )!;
    rcc.CurrentCompletedStage = rcc.Stages.Length - 1;
  }

  private Toggle Build(string name) {
    switch (name) {
      case "charging door": {
        TestWorld world = shared.World;
        BlockPos pos = shared.Cell(8).AddCopy(4, 0, 4);
        var block = (BlockFilledMegastructure)
          world.World.GetBlock(
            new AssetLocation("iiex:furnace-coldblasttop-n")
          );
        block.OnLoaded(world.Api);
        var door = new BlockEntityTunnelDoor();
        door.CreateBehaviors(block, world.World);
        world.Place(pos, block, door);
        foreach (
          FillerCell cell in StructureFillers.FootprintCells(
            block,
            pos,
            block.StructureAngle
          )
        )
          world.PlaceFiller(cell.Pos, principal: pos);
        world.Initialize(door);
        Complete(door);
        TestPlayer player = world.Player();
        int Press() =>
          player.HoldButton(pos, TunnelDoorVerbs.DoorControl, HoldSeconds);
        return new Toggle(Press, Press, () => door.IsOpen);
      }
      case "puddling main door":
      case "puddling small door": {
        string control =
          name == "puddling main door"
            ? BlockPuddlingHearth.MainDoorControl
            : BlockPuddlingHearth.SmallDoorControl;
        TestWorld world = PlacedPart.Stand(
          BlockPuddlingHearth.Definitions("iiex").Single()
        );
        var furnace = (BlockEntityPuddlingFurnace)
          world.GetBlockEntity(
            PlacedPart.Place(world, "iiex:furnace-puddlinghearth-n", 0, 4)
          )!;
        Complete(furnace);
        TestPlayer player = world.Player();
        int Press() =>
          player.HoldButton(
            new BlockSelection {
              Position = furnace.Pos.UpCopy(1),
              SelectionBoxId = control,
            },
            HoldSeconds
          );
        return new Toggle(
          Press,
          Press,
          () =>
            control == BlockPuddlingHearth.MainDoorControl
              ? furnace.MainDoorOpen
              : furnace.SmallDoorOpen,
          world
        );
      }
      case "damper": {
        TestWorld world = PuddlingPullTests.Stand();
        (BlockEntityPuddlingTop damper, _) = PuddlingPullTests.Chimney(
          world,
          9,
          "n"
        );
        TestPlayer player = world.Player();
        int Press() =>
          player.HoldButton(
            new BlockSelection {
              Position = PuddlingPullTests.At.Copy(),
              SelectionBoxId = BlockPuddlingPull.PullControl,
            },
            HoldSeconds
          );
        return new Toggle(Press, Press, () => damper.IsOpen, world);
      }
      case "hollow fire leaf":
      case "hollow fire cock": {
        string control = name == "hollow fire leaf" ? "doorW" : "cock";
        HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand();
        int Press() =>
          rig.Player.HoldButton(
            new BlockSelection {
              Position = HollowFireBlockTests.Origin.Copy(),
              SelectionBoxId = control,
            },
            HoldSeconds
          );
        return new Toggle(
          Press,
          Press,
          () => control == "cock" ? rig.Fire.CockOpen : rig.Fire.WestLifted,
          rig.World
        );
      }
      case "coupling": {
        var (world, be) = DisengagingCouplingTests.Scene("n", null, null);
        TestPlayer player = world.Player();
        int Press() =>
          player.HoldButton(DisengagingCouplingTests.At, "lever", HoldSeconds);
        return new Toggle(Press, Press, () => be.Thrown, world);
      }
      case "helve prop": {
        var (world, helve) = BellyHelveBlockTests.Scene(6);
        TestPlayer player = world.Player();
        int Press() =>
          player.HoldButton(
            new BlockSelection {
              Position = BellyHelveBlockTests.Principal.Copy(),
              SelectionBoxId = helve.IsPropped
                ? BlockBellyHelve.ProppedControl
                : BlockBellyHelve.PropOutControl,
            },
            HoldSeconds
          );
        return new Toggle(Press, Press, () => helve.IsPropped, world);
      }
      case "hand valve": {
        TestWorld world = FittingControlTests.NewWorld();
        var valve = (BlockEntityValve)
          FittingControlTests.Stand(
            world,
            BlockValve.Definitions("iiex").Single(),
            "cast",
            "valve",
            "ns"
          );
        TestPlayer player = world.Player();
        int Press() =>
          player.HoldButton(FittingControlTests.At, "handwheel", HoldSeconds);
        return new Toggle(Press, Press, () => valve.IsOpen(), world);
      }
      case "ladle stopper": {
        TestWorld world = LadleSupportTests.Stand();
        BlockEntityLadle ladle = LadleSupportTests.Ladle(world);
        TestPlayer player = world.Player();
        int Press() =>
          player.HoldButton(
            LadleSupportTests.LadlePos.EastCopy(),
            "stopper",
            HoldSeconds
          );
        return new Toggle(Press, Press, () => ladle.StopperOpen, world);
      }
      case "long flask cope": {
        LongFlaskCopeTests.Rig rig = LongFlaskCopeTests.PatternBedded();
        LongFlaskCopeTests.Hold(rig);
        int Press() =>
          rig.Player.HoldButton(
            new BlockSelection {
              Position = LongFlaskCopeTests.Cell("n", 1, 1, -1),
              SelectionBoxId = "cope",
            },
            HoldSeconds
          );
        return new Toggle(Press, Press, () => rig.Flask.CopeOpen, rig.World);
      }
      case "shear blades": {
        var (world, shear, pos) = ShearStationTests.Shear();
        shear.TryFitBlades(ShearStationTests.Blades(world, 1), out _);
        TestPlayer player = world.Player();
        var aim = new BlockSelection { Position = pos.Copy() };
        int Take() {
          player.Hold(null);
          return player.HoldButton(aim, HoldSeconds, sneak: true);
        }
        int Fit() {
          player.Hold(ShearStationTests.Blades(world, 1));
          return player.HoldButton(aim, HoldSeconds);
        }
        return new Toggle(Take, Fit, () => shear.HasBlades, world);
      }
      case "lathe cutter": {
        var stations = new LatheStationTests(shared);
        LatheStationTests.Stand s = stations.Stood();
        TestPlayer player = stations.Player();
        BlockSelection aim = LatheStationTests.Aim(s, BlockLathe.CutterControl);
        int Take() {
          player.Hold(null);
          return player.HoldButton(aim, HoldSeconds, sneak: true);
        }
        int Fit() {
          player.Hold(stations.Stack("test:cutter"));
          return player.HoldButton(aim, HoldSeconds);
        }
        return new Toggle(
          Take,
          Fit,
          () =>
            s.Lathe.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack != null
        );
      }
      default:
        throw new ArgumentException(name);
    }
  }

  // Fails when a handler that flips a state leaves out ControlPress.Take: the held button then starts the click again
  // every quarter second and the state flips back and forth.
  [Theory]
  [MemberData(nameof(Toggles))]
  public void A_held_button_flips_a_toggle_once_and_the_next_press_flips_it_back(
    string name
  ) {
    Toggle toggle = Build(name);
    using (toggle.Owned) {
      object before = toggle.State();

      Assert.Equal(1, toggle.Press());
      object flipped = toggle.State();
      Assert.NotEqual(before, flipped);

      Assert.Equal(1, toggle.Back());
      Assert.Equal(before, toggle.State());
    }
  }

  // Fails when a control that is meant to repeat is spent by the press: the held button then adds one coke only.
  [Fact]
  public void A_held_button_still_adds_fuel_again_and_again() {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand();
    using (rig.World) {
      rig.Fire.ToggleWest();
      const int Coke = 8;
      rig.Player.Hold(HollowFireFireTests.Coke(rig, Coke));

      int starts = rig.Player.HoldButton(
        new BlockSelection {
          Position = HollowFireBlockTests.Origin.Copy(),
          SelectionBoxId = BlockEntityHollowFire.FuelControl,
        },
        HoldSeconds
      );

      int left = rig.Player.ActiveSlot.Itemstack?.StackSize ?? 0;
      Assert.True(starts > 1, $"started {starts} times");
      Assert.True(Coke - left > 1, $"{Coke - left} coke added");
    }
  }

  private static ItemStack Stock(HollowFireBlockTests.Rig rig) =>
    HollowFireFireTests.Stock(
      rig,
      "iiex:stock-a",
      HollowFireFireTests.Bloom,
      900f
    );

  // A hit at (0, 22, 10) principal voxels: the hollow's west back place, on the cell above the principal.
  internal static BlockSelection AtMouth() =>
    new() {
      Position = HollowFireBlockTests.Origin.AddCopy(0, 1, 0),
      HitPosition = new Vec3d(0, 6 / 16.0, 10 / 16.0),
    };

  // Fails when the mouth leaves the press unspent after the last piece is laid: the next start comes with an empty
  // hand and takes the piece back.
  [Fact]
  public void The_last_piece_laid_at_the_hollow_fire_stays_down() {
    HollowFireBlockTests.Rig rig = HollowFireBlockTests.Stand();
    using (rig.World) {
      rig.Fire.ToggleWest();
      rig.Player.Hold(Stock(rig));

      int starts = rig.Player.HoldButton(AtMouth(), HoldSeconds);

      Assert.Equal(1, starts);
      Assert.Single(rig.Fire.LayersIn(HollowFireLayout.Place.WestBack));
      Assert.True(rig.Player.ActiveSlot.Empty);
    }
  }

  // Fails when the pad leaves the press unspent after the last pig is laid: the next start takes it off again.
  [Fact]
  public void The_last_pig_laid_on_the_helve_pad_stays_down() {
    var (world, helve) = BellyHelveBlockTests.Scene(6);
    using (world) {
      TestPlayer player = world.Player();
      Item pig = new ItemPig();
      pig.Code = new AssetLocation($"iiex:{ItemPig.Code}");
      pig.ItemId = 9300;
      world.RegisterItem(PigBreaking.WorkItemCode);
      player.Hold(new ItemStack(pig));

      int starts = player.HoldButton(
        new BlockSelection {
          Position = BellyHelveBlockTests.Principal.Copy(),
          SelectionBoxId = BlockBellyHelve.AnvilControl,
        },
        HoldSeconds
      );

      Assert.Equal(1, starts);
      Assert.Equal(PadWork.Break, helve.Pad.Kind);
      Assert.True(player.ActiveSlot.Empty);
    }
  }

  internal static (
    TestWorld World,
    BlockEntityPuddlingFurnace Furnace,
    TestPlayer Player,
    Item Pig
  ) PigBed(bool fettled = true) {
    TestWorld world = PlacedPart.Stand(
      BlockPuddlingHearth.Definitions("iiex").Single()
    );
    var furnace = (BlockEntityPuddlingFurnace)
      world.GetBlockEntity(
        PlacedPart.Place(world, "iiex:furnace-puddlinghearth-n", 0, 4)
      )!;
    Complete(furnace);
    furnace.ToggleMain();
    if (fettled)
      Assert.True(furnace.Hearth.TryFettle());
    Item pig = world.RegisterItem($"iiex:{ItemPig.Code}", 1500f);
    pig.MaxStackSize = 3;
    return (world, furnace, world.Player(), pig);
  }

  internal static BlockSelection AtBed(BlockEntityPuddlingFurnace furnace) =>
    new() {
      Position = furnace.Pos.UpCopy(1),
      SelectionBoxId = BlockPuddlingHearth.BedControl,
    };

  // Fails when the bed leaves the press unspent after the last pig is charged: the next start takes it back.
  [Fact]
  public void The_last_pig_charged_to_the_puddling_bed_stays_down() {
    var (world, furnace, player, pig) = PigBed();
    using (world) {
      player.Hold(new ItemStack(pig));

      int starts = player.HoldButton(AtBed(furnace), HoldSeconds);

      Assert.Equal(1, starts);
      Assert.Equal(1, furnace.Hearth.PigCount);
      Assert.True(player.ActiveSlot.Empty);
    }
  }

  // Fails when a stack of several pigs is spent by its first click: the held button then charges one pig and no more.
  [Fact]
  public void A_stack_of_pigs_goes_on_charging_while_held() {
    var (world, furnace, player, pig) = PigBed();
    using (world) {
      player.Hold(new ItemStack(pig, 3));

      int starts = player.HoldButton(AtBed(furnace), 0.4f);

      Assert.Equal(1, starts);
      Assert.Equal(2, furnace.Hearth.PigCount);
      Assert.Equal(1, player.ActiveSlot.StackSize);
    }
  }

  // Fails when the hold goes on once the hand has emptied (mutant: Turned false for a hold begun with a full hand): a
  // pig comes out and goes back by turns, so the bed is read at both.
  [Theory]
  [InlineData(0.9f)]
  [InlineData(1.15f)]
  public void A_stack_of_pigs_charged_to_the_last_leaves_them_all_on_the_bed(
    float seconds
  ) {
    var (world, furnace, player, pig) = PigBed();
    using (world) {
      player.Hold(new ItemStack(pig, 3));

      Assert.Equal(1, player.HoldButton(AtBed(furnace), seconds));
      Assert.Equal(3, furnace.Hearth.PigCount);
      Assert.True(player.ActiveSlot.Empty);

      Assert.Equal(1, player.HoldButton(AtBed(furnace), 0.1f));
      Assert.Equal(2, furnace.Hearth.PigCount);
    }
  }
}

/// <summary>A right button held while the last item of a stack is put into a fitting: it stays in.</summary>
[Collection(IiexWorldCollection.Name)]
public class HeldClickFittingTests(
  IiexWorld shared,
  WorkbenchSequenceTests.BenchWorld bench
) : IClassFixture<IiexWorld>, IClassFixture<WorkbenchSequenceTests.BenchWorld> {
  private const float HoldSeconds = 3f;

  // Fails when the vice leaves the press unspent after seating the last blank: the next start takes it out.
  [Fact]
  public void The_last_blank_seated_in_the_vice_stays_seated() {
    var vice = new WorkbenchViceTests(bench);
    WorkbenchViceTests.Placed p = vice.Bench();
    p.Bench.SetViceOpen(true);
    p.Player.Hold(vice.Stack("iiex:gearblankspur-drilled"));

    int starts = p.Player.HoldButton(
      new BlockSelection {
        Position = p.Bench.Pos.Copy(),
        SelectionBoxId = BlockWorkbench.ViceControl,
      },
      HoldSeconds
    );

    Assert.Equal(1, starts);
    Assert.True(p.Bench.ViceLoaded);
    Assert.True(p.Player.ActiveSlot.Empty);
  }

  // Fails when the bench top leaves the press unspent after the last piece is laid on it: the next start takes it
  // off again.
  [Fact]
  public void The_last_piece_laid_on_the_bench_top_stays_laid() {
    var vice = new WorkbenchViceTests(bench);
    WorkbenchViceTests.Placed p = vice.Bench();
    p.Player.Hold(vice.Stack("iiex:cast-bellyhelve-standard"));

    int starts = p.Player.HoldButton(
      new BlockSelection { Position = p.Bench.Pos.Copy() },
      HoldSeconds
    );

    Assert.Equal(1, starts);
    Assert.True(p.Bench.TopLaid);
    Assert.True(p.Player.ActiveSlot.Empty);
  }

  // Fails when the anvil leaves the press unspent after seating the last plate: the next start, the sneak still
  // down, takes it back.
  [Fact]
  public void The_last_plate_seated_on_the_cast_anvil_stays_seated() {
    var verbs = new CastAnvilVerbTests(shared);
    using (verbs) {
      BlockEntityCastAnvil anvil = verbs.Place("bare");
      TestPlayer player = shared.World.Player();
      player.Hold(verbs.Plate());

      int starts = player.HoldButton(
        new BlockSelection { Position = anvil.Pos.Copy() },
        HoldSeconds,
        sneak: true
      );

      Assert.Equal(1, starts);
      Assert.NotNull(anvil.Plate);
      Assert.True(player.ActiveSlot.Empty);
    }
  }
}

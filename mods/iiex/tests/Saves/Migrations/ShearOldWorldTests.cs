using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Casting.Beds;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shears of 0.7.0 in a world with the lever shear: each keeps the stages it was paid, an unfinished one is
/// finished with the present bill, a finished one is asked for nothing and gives the present bill when it is
/// wrecked.</summary>
[Collection(ItemViewsCollection.Name)]
public class ShearOldWorldTests : IDisposable {
  private const string ShearClass = "iiex.BlockEntityShear";
  private const string Lever = "iiex:cast-shear-lever";

  private readonly TestWorld _world = new();

  public ShearOldWorldTests() {
    _world.LoadAsShipped([RepoPaths.Mod("iiex")]);
    var power = new MechanicalPowerMod();
    _world.Mods.Register(power);
    power.Start(_world.Api);
  }

  public void Dispose() {
    _world.Dispose();
    ItemViewsCollection.Reseed();
  }

  // Loads the first 0.7.0 save that stands at the stage as the game does: behaviours, tree, then Initialize.
  private (BlockPos Pos, ExRightClickConstructable Build) Load(string stage) {
    AlphaTrees.Saved save = AlphaTrees.All.First(s =>
      s.Class == ShearClass
      && (string?)s.Tree["currentStageName:string"] == stage
    );
    (BlockPos pos, BlockEntity be) = Stand(save, save.Tree);
    return (pos, be.GetBehavior<ExRightClickConstructable>());
  }

  private (BlockPos Pos, BlockEntity Entity) Stand(
    AlphaTrees.Saved save,
    JObject saved
  ) {
    TreeAttribute tree = AlphaTrees.Build(saved, _world.World);
    var pos = new BlockPos(
      tree.GetInt("posx"),
      tree.GetInt("posy"),
      tree.GetInt("posz")
    );
    Block block = _world.World.GetBlock(new AssetLocation(save.Block));
    block.OnLoaded(_world.Api);
    BlockEntity be = _world.Api.ClassRegistry.CreateBlockEntity(
      block.EntityClass
    );
    _world.Place(pos, block, be);
    be.CreateBehaviors(block, _world.World);
    be.FromTreeAttributes(tree, _world.World);
    _world.Initialize(be);
    return (pos, be);
  }

  // A 0.7.0 long flask with its cope down, its mould of one kit filled and set to the units that release asked.
  private BlockEntitySandCastingLongFlask Filled(string pattern, int units) {
    AlphaTrees.Saved save = AlphaTrees.All.First(s =>
      s.Release == "iiex-0.7.0"
      && s.Class == "iiex.BlockEntitySandCastingLongFlask"
      && (string?)s.Tree["currentStageName:string"] == "gear"
      && (bool?)s.Tree["cc_wedged1:bool"] == true
    );
    var saved = (JObject)save.Tree.DeepClone();
    saved["cc_pattern:string"] = pattern;
    saved["cc_cores:int"] = 0;
    saved["mc_patcap:int"] = units;
    saved["mc_amount:int"] = units;
    saved["mc_type:string"] = "iiex:ingot-pigiron";
    saved["mc_temp:float"] = 20f;
    saved["mc_solid:bool"] = true;
    return (BlockEntitySandCastingLongFlask)Stand(save, saved).Entity;
  }

  private ItemStack Stack(string code, int count) =>
    new(_world.World.GetItem(new AssetLocation(code)), count);

  private TestPlayer Builder(params (string Code, int Count)[] pack) {
    TestPlayer player = TestPlayer.Create(_world);
    for (int i = 0; i < pack.Length; i++)
      player.Hotbar[i + 1].Itemstack = Stack(pack[i].Code, pack[i].Count);
    player.Select(0);
    player.Hold(Stack("game:wrench-iron", 1));
    return player;
  }

  private void Click(
    BlockPos pos,
    ExRightClickConstructable build,
    TestPlayer player
  ) {
    EnumHandling handling = EnumHandling.PassThrough;
    build.OnBlockInteractStart(
      _world.World,
      player.Player,
      new BlockSelection { Position = pos, Face = BlockFacing.UP },
      ref handling
    );
  }

  private static Dictionary<string, int> Wreck(
    ExRightClickConstructable build
  ) =>
    build
      .GetWreckDrops(1f, new Random(1))
      .GroupBy(s => s.Collectible.Code.ToString())
      .ToDictionary(g => g.Key, g => g.Sum(s => s.StackSize));

  // Fails when a shear saved with its shafts paid loses that stage, takes its cutter without the lever casting, or cannot be
  // finished (mutations: rename the "shafts" stage; pay the cutter another
  // part than the lever).
  [Fact]
  public void A_shear_saved_at_its_shafts_is_finished_with_the_lever() {
    (BlockPos pos, ExRightClickConstructable build) = Load("shafts");
    Assert.Equal(1, build.CurrentCompletedStage);
    Assert.False(build.IsComplete);

    TestPlayer without = Builder(
      ("iiex:lever", 1),
      ("game:rod-iron", 1),
      ("iiex:bolt", 1)
    );
    Click(pos, build, without);
    Assert.Equal(1, build.CurrentCompletedStage);

    TestPlayer with = Builder(
      (Lever, 1),
      ("iiex:lever", 1),
      ("game:rod-iron", 1),
      ("iiex:bolt", 1)
    );
    Click(pos, build, with);

    Assert.True(build.IsComplete);
    Assert.Null(with.StackInSlot(1));
  }

  // Fails when a finished shear reads as unfinished, or its wreck gives
  // another bill than the present one (mutation: pay the cutter another part than the lever).
  [Fact]
  public void A_shear_saved_finished_stays_finished_and_gives_the_present_bill() {
    (_, ExRightClickConstructable build) = Load("cutter");

    Assert.True(build.IsComplete);
    Assert.Equal(
      new Dictionary<string, int> {
        ["iiex:bearing-plain"] = 7,
        ["iiex:mpenergy-shaft-main-ns"] = 1,
        ["iiex:turnedrod-iron"] = 2,
        ["iiex:spurgear"] = 2,
        ["iiex:pinion"] = 2,
        [Lever] = 1,
        ["iiex:lever"] = 1,
        ["game:rod-iron"] = 1,
        ["iiex:bolt"] = 3,
      },
      Wreck(build)
    );
  }

  // Fails when a mould filled in 0.7.0 gives anything but one casting and the metal over its present units as scrap
  // (mutation: YieldOf counts no scrap for the units over the casting's own).
  [Theory]
  [InlineData("soleplates", 3400, 2220)]
  [InlineData("bladestandard", 3665, 1435)]
  public void A_mould_filled_in_0_7_0_gives_its_casting_and_the_rest_as_scrap(
    string part,
    int filled,
    int cast
  ) {
    BlockEntitySandCastingLongFlask flask = Filled(
      $"iiex:pattern-castshear{part}",
      filled
    );

    Assert.Equal(
      new Dictionary<string, int> {
        [$"iiex:cast-shear-{part}"] = 1,
        ["iiex:metalbit-pigiron"] = (filled - cast) / 5,
      },
      flask
        .BreakHarvest()
        .ToDictionary(s => s.Collectible.Code.ToString(), s => s.StackSize)
    );
  }
}

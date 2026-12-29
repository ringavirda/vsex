using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Testing;
using ExpandedLib.Tests.Casting;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

public class CastIronPartsTests {
  private const string Blank = "iiex:castrollerblank";

  private static ItemStack Part(CupolaRig rig, string code) =>
    new(rig.Stock(code));

  // Fails when Derive stops following the jobs (mutant: `changed` starts false).
  [Fact]
  public void A_machined_part_holds_its_casting_less_what_was_cut_off() {
    int blank = CastIronParts.UnitsOf(Blank);

    Assert.Equal(
      blank - (41 * 25),
      CastIronParts.UnitsOf("iiex:roll-flat-top")
    );
    Assert.Equal(
      CastIronParts.UnitsOf("iiex:castpulley-1") - (6 * 25) - 5,
      CastIronParts.UnitsOf("iiex:pulley-1-main")
    );
  }

  // Fails when Derive takes a casting of any metal (mutant: the metals test dropped).
  [Fact]
  public void Brass_and_wrought_pieces_are_not_parts() {
    Assert.Equal(0, CastIronParts.UnitsOf("iiex:bushblank-brass"));
    Assert.Equal(0, CastIronParts.UnitsOf("iiex:bush-brass"));
    Assert.Equal(0, CastIronParts.UnitsOf("iiex:turnedrod-iron"));
    Assert.Equal(0, CastIronParts.UnitsOf("iiex:feedscrew"));
  }

  // Fails when the fitted pieces are left out (mutant: the fitted loop dropped from Derive).
  [Fact]
  public void Every_fitted_cast_piece_is_still_a_part() {
    foreach (
      string code in new[]
      {
        "iiex:castiron-column-round-base",
        "iiex:castiron-beam-n",
        "iiex:castiron-bracket-n",
        "iiex:castiron-gratestairs-north",
        "iiex:castiron-grating",
        "iiex:cast-wallbox-main",
        "iiex:cast-ladle-standard",
        "iiex:cast-ladlesupport-standard",
        "iiex:castpulley-2-half",
      }
    )
      Assert.True(CastIronParts.UnitsOf(code) > 0, code);
  }

  // Fails when the bolted pulley is left out (mutant: "iiex:castpulley-2" dropped from the fitted seeds).
  [Fact]
  public void The_bolted_pulley_and_what_is_made_of_it_are_parts() {
    int bolted = 2 * CastIronParts.UnitsOf("iiex:castpulley-2-half");

    Assert.Equal(bolted, CastIronParts.UnitsOf("iiex:castpulley-2"));
    Assert.Equal(bolted, CastIronParts.UnitsOf("iiex:bored-pulley-2"));
    Assert.Equal(bolted - 5, CastIronParts.UnitsOf("iiex:pulley-2-main"));
  }

  // Fails when a loaded world's bolted pulley is not asked for (mutant: "iiex:castpulley-2" dropped from Fitted).
  [Fact]
  public void The_world_reading_takes_the_bolted_pulley_at_its_material_units() {
    var item = new Item {
      Code = new AssetLocation("iiex:castpulley-2"),
      Attributes = JsonObject.FromJson("{\"materialUnits\": 2058}"),
    };
    var world = Substitute.For<IWorldAccessor>();
    world.Collectibles.Returns([item]);

    Assert.Equal(2058, CastIronParts.ReadFrom(world)["iiex:castpulley-2"]);
  }

  // Fails when a cut declared only as a job file adds no part (mutant: the machine-tool steps read from
  // TestCuts).
  [Fact]
  public void A_cut_declared_as_a_job_file_makes_a_part_of_its_output() {
    var jobs = new JobRegistry();
    jobs.DefineSchema(new MachiningWork());
    Assert.Empty(
      JobLoader.Load(
        [
          (
            "test:config/jobmachines/saw.json",
            """
            { "schema": 1, "machine": "test:saw", "name": "test:saw", "action": "test:saw-action",
              "blocks": ["test:saw"], "work": "machining",
              "data": { "ratedSpeed": 1, "steps": { "cut": { "motion": "rotary", "power": 1, "tooling": "saw" } } } }
            """
          ),
        ],
        [
          (
            "test:config/jobs/saw/half.json",
            """
            { "schema": 1, "id": "test:saw/half", "machine": "test:saw",
              "inputs": [{ "type": "item", "code": "test:casting" }],
              "outputs": [{ "type": "item", "code": "test:half" }],
              "byproducts": [{ "type": "item", "code": "iiex:cuttings-castiron", "quantity": 2 }],
              "work": { "step": "cut" } }
            """
          ),
        ],
        out _,
        jobs
      )
    );
    var world = Substitute.For<IWorldAccessor>();
    var casting = new Item { Code = new AssetLocation("test:mold") };
    JToken mold = JToken.Parse(
      """
      { "units": 100, "metals": ["iiex:ingot-castiron"], "output": { "type": "item", "code": "test:casting" },
        "stations": [{ "size": "smallflask", "shape": "iiex:casting/smallflask-filling-castprobe", "pieces": 1,
          "cavity": [{ "x1": 3, "y1": 1, "z1": 3, "x2": 13, "y2": 4, "z2": 13 }] }] }
      """
    );
    TestFillings.Declare(mold);
    CastingTestJobs.PressOnce("test:mold", mold);
    world.Collectibles.Returns([casting]);

    Assert.Equal(
      100 - CastIronParts.LostTo("iiex:cuttings-castiron", 2),
      CastIronParts.ReadFrom(world, jobs)["test:half"]
    );
  }

  // Fails when the cupola asks only the scrap role (mutant: the parts clause dropped from IsChargeItem).
  [Fact]
  public void The_cupola_charges_a_part_at_its_units_and_the_box_refuses_it() {
    var rig = new CupolaRig(charge: -1).WithTunnelDoor();
    ItemStack blank = Part(rig, Blank);

    Assert.True(rig.Furnace.IsChargeItem(blank));
    Assert.True(rig.Furnace.IsChargeCode(Blank));
    Assert.Equal(
      CastIronParts.UnitsOf(Blank),
      rig.Furnace.ChargeUnitsOf(blank)
    );
    Assert.False(ItemChargingBox.IsStock(blank));
    Assert.False(rig.Furnace.IsChargeItem(Part(rig, "iiex:bush-brass")));
  }

  // Fails when a part larger than one block's room is held back (mutant: the drip stalls on perItem over
  // ChargeUnitsPerBlock).
  [Fact]
  public void A_part_larger_than_a_block_goes_down_over_the_column() {
    var rig = new CupolaRig(charge: -1).WithTunnelDoor();
    ItemStack blank = Part(rig, Blank);
    int units = CastIronParts.UnitsOf(Blank);
    Assert.True(units > rig.Furnace.ChargeUnitsPerBlock);

    Assert.True(rig.Door!.TryDeposit(blank));
    for (int i = 0; i < 20 && rig.Door.TankCount > 0; i++)
      ReflectionHelpers.Invoke(rig.Door, "OnServerTick", 1f);

    Assert.Equal(0, rig.Door.TankCount);
    ChargeColumn column = rig.Furnace.ShaftColumns.Values.Single();
    Assert.Equal(units, column.TotalUnits);
    Assert.Equal(
      2,
      ChargeColumn.BlocksTall(
        column.TotalUnits,
        rig.Furnace.ChargeUnitsPerBlock
      )
    );
  }
}

[Collection(FurnaceConfigCollection.Name)]
public class CastIronPartsAtTheDoorTests {
  private const string Blank = "iiex:castrollerblank";

  private static CupolaRig Rig(int charge = -1) {
    var rig = new CupolaRig(charge: charge).WithTunnelDoor();
    rig.Stock("game:coke");
    rig.Stock("iiex:chargingbox");
    return rig;
  }

  private static (
    IServerPlayer Player,
    ItemSlot Slot,
    List<string> Errors
  ) Holding(ItemStack held, bool ctrl = false) {
    var errors = new List<string>();
    var slot = new DummySlot(held);
    var player = Substitute.For<IServerPlayer>();
    var entity = Substitute.For<EntityPlayer>();
    entity.Controls.CtrlKey = ctrl;
    player.Entity.Returns(entity);
    var inventory = Substitute.For<IPlayerInventoryManager>();
    inventory.ActiveHotbarSlot.Returns(slot);
    player.InventoryManager.Returns(inventory);
    player
      .When(p =>
        p.SendIngameError(
          Arg.Any<string>(),
          Arg.Any<string>(),
          Arg.Any<object[]>()
        )
      )
      .Do(c => errors.Add(c.ArgAt<string>(0)));
    return (player, slot, errors);
  }

  private static ItemStack Held(CupolaRig rig, string code, int count = 1) =>
    new(rig.Stock(code), count);

  private static void Click(CupolaRig rig, IPlayer player) =>
    rig.Door!.Block.OnBlockInteractStart(
      rig.Door.Api.World,
      player,
      new BlockSelection {
        Position = rig.Door.Pos.Copy(),
        Face = BlockFacing.UP,
        SelectionBoxId = "tunneldoor",
      }
    );

  private static void Drip(CupolaRig rig) {
    for (int i = 0; i < 20 && rig.Door!.TankCount > 0; i++)
      ReflectionHelpers.Invoke(rig.Door, "OnServerTick", 1f);
  }

  private static int ShaftUnits(CupolaRig rig) =>
    rig.Furnace.ShaftColumns.Values.Sum(c => c.TotalUnits);

  private static void TipCoke(CupolaRig rig) {
    var box = new ItemStack(rig.Stock("iiex:chargingbox"));
    ItemChargingBox.Fill(
      rig.World.World,
      box,
      new DummySlot(Held(rig, "game:coke", ItemChargingBox.ItemMeasure)),
      out _
    );
    var (player, _, errors) = Holding(box);
    Click(rig, player);
    Assert.Empty(errors);
  }

  private static void WithSmallDoor(Action test) {
    int capacity = IiexValues.TunnelDoorCapacity;
    try {
      IiexValues.Edit(c => c.TunnelDoorCapacity = 10);
      test();
    } finally {
      IiexValues.Edit(c => c.TunnelDoorCapacity = capacity);
    }
  }

  // Fails when a piece of metal or fuel is refused from the hand (mutant: TakesByHand asks CastIronParts alone) or
  // a click takes the stack (mutant: StackSize = 1 left out of UseByHand).
  [Theory]
  [InlineData("iiex:pig", ItemPig.PigUnits)]
  [InlineData("iiex:metalchunk-pigiron", 25)]
  [InlineData("iiex:metalbit-pigiron", 5)]
  [InlineData(Blank, 0)]
  [InlineData("game:coke", 0)]
  public void A_cupola_takes_one_piece_a_click_from_the_hand(
    string code,
    int materialUnits
  ) {
    CupolaRig rig = Rig();
    rig.Stock(code, materialUnits);
    var (player, slot, errors) = Holding(Held(rig, code, 16));
    int units = rig.Furnace.ChargeUnitsOf(Held(rig, code));

    Click(rig, player);

    Assert.Empty(errors);
    Assert.Equal(15, slot.StackSize);
    Assert.Equal(1, rig.Door!.TankCount);
    Assert.Equal(units, rig.Door.TankUnits);
    HandSounds.AssertSounded(rig.World.World, IiexSounds.Tumble, player, 1);
  }

  // Fails when pigs by hand are counted by the piece (mutant: _droppedUnits += 1 in OnTakenByHand).
  [Fact]
  public void Ten_pigs_by_hand_read_as_one_metal_box() {
    CupolaRig rig = Rig();
    rig.Stock("iiex:pig", ItemPig.PigUnits);
    var (player, _, errors) = Holding(Held(rig, "iiex:pig", 10));

    for (int i = 0; i < 9; i++)
      Click(rig, player);
    Assert.Equal(0, rig.Door!.DroppedBurdenBoxes);
    Click(rig, player);

    Assert.Empty(errors);
    Assert.Equal(1, rig.Door.DroppedBurdenBoxes);
    Assert.Equal(0, rig.Door.DroppedFuelBoxes);
  }

  // Fails when fuel goes through the metal sum or is counted by the piece (mutant: the fuel arm dropped from
  // OnTakenByHand), or what is over a box is lost or kept whole (mutant: _droppedCoke not reset).
  [Fact]
  public void Twelve_coke_by_hand_read_as_one_coke_box_and_eleven_as_none() {
    CupolaRig rig = Rig();
    var (player, _, errors) = Holding(Held(rig, "game:coke", 24));

    for (int i = 0; i < 11; i++)
      Click(rig, player);
    Assert.Equal(0, rig.Door!.DroppedFuelBoxes);
    Assert.Equal(0, rig.Door.DroppedBurdenBoxes);
    Click(rig, player);
    Assert.Equal(1, rig.Door.DroppedFuelBoxes);
    for (int i = 0; i < 11; i++)
      Click(rig, player);
    Assert.Equal(1, rig.Door.DroppedFuelBoxes);
    Click(rig, player);

    Assert.Empty(errors);
    Assert.Equal(2, rig.Door.DroppedFuelBoxes);
    Assert.Equal(0, rig.Door.DroppedBurdenBoxes);
  }

  // Fails when a coke box made up by hand keeps the metal's remainder (mutant: OnBoxTipped not called for the
  // twelfth coke, the count of fuel boxes raised alone).
  [Fact]
  public void A_coke_box_by_hand_starts_the_metal_over() {
    CupolaRig rig = Rig();
    rig.Stock("iiex:pig", ItemPig.PigUnits);
    var (pigs, _, _) = Holding(Held(rig, "iiex:pig", 20));
    var (coke, _, errors) = Holding(Held(rig, "game:coke", 12));
    for (int i = 0; i < 15; i++)
      Click(rig, pigs);
    Assert.Equal(1, rig.Door!.DroppedBurdenBoxes);
    Drip(rig);

    for (int i = 0; i < 12; i++)
      Click(rig, coke);
    Drip(rig);
    for (int i = 0; i < 5; i++)
      Click(rig, pigs);

    Assert.Empty(errors);
    Assert.Equal(0, rig.Door.DroppedBurdenBoxes);
    Assert.Equal(1, rig.Door.DroppedFuelBoxes);
  }

  // Fails when the coke count is not saved (mutant: [Persist("droppedcoke")] dropped).
  [Fact]
  public void The_coke_by_hand_not_yet_a_box_is_saved() {
    CupolaRig rig = Rig();
    var (player, _, _) = Holding(Held(rig, "game:coke", 3));
    for (int i = 0; i < 3; i++)
      Click(rig, player);
    var tree = new TreeAttribute();

    rig.Door!.ToTreeAttributes(tree);

    Assert.Equal(3, tree.GetInt("droppedcoke"));
  }

  // Fails when a pig put in by hand is counted at other units than the column digs it out at (mutant: DigBand
  // counts an item at twice its ChargeUnitsOf).
  [Fact]
  public void A_pig_put_in_by_hand_is_dug_out_whole() {
    CupolaRig rig = Rig();
    rig.Stock("iiex:pig", ItemPig.PigUnits);
    var (player, _, _) = Holding(Held(rig, "iiex:pig"));
    Click(rig, player);
    Drip(rig);

    ItemStack? dug = BlockEntityChargePile.DigBand(
      rig.World.World,
      rig.Furnace,
      rig.Furnace.ShaftColumns.Values.Single(),
      0,
      out _
    );

    Assert.Equal("iiex:pig", dug?.Collectible.Code.ToString());
    Assert.Equal(1, dug!.StackSize);
    Assert.Equal(0, ShaftUnits(rig));
  }

  // Fails when a click takes the stack (mutant: StackSize = 1 left out of UseByHand), or others hear a box's load
  // (mutant: UseByHand plays FillSound).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_cold_cupola_takes_one_part_a_click_from_the_hand(bool ctrl) {
    CupolaRig rig = Rig();
    var (player, slot, errors) = Holding(Held(rig, Blank, 3), ctrl);

    Click(rig, player);

    Assert.Empty(errors);
    Assert.Equal(2, slot.StackSize);
    Assert.Equal(1, rig.Door!.TankCount);
    Assert.Equal(CastIronParts.UnitsOf(Blank), rig.Door.TankUnits);
    HandSounds.AssertSounded(rig.World.World, IiexSounds.Tumble, player, 1);

    Click(rig, player);

    Assert.Equal(1, slot.StackSize);
    Assert.Equal(2 * CastIronParts.UnitsOf(Blank), rig.Door.TankUnits);
  }

  // Fails when an empty tank keeps a part over its measure out (mutant: the `_tank == null` arm dropped from
  // HandRefusal), or a held load takes a part it has not the room for (mutant: the noroom arm dropped).
  [Fact]
  public void An_empty_door_takes_a_part_over_its_measure_and_no_more_until_it_drips() =>
    WithSmallDoor(() => {
      CupolaRig rig = Rig();
      int units = CastIronParts.UnitsOf(Blank);
      Assert.True(units > rig.Door!.CapacityUnits);
      var (player, slot, errors) = Holding(Held(rig, Blank, 3));

      Click(rig, player);
      Click(rig, player);

      Assert.Equal(["iiex-tunneldoor-noroom"], errors);
      Assert.Equal(2, slot.StackSize);
      Assert.Equal(units, rig.Door.TankUnits);

      Drip(rig);

      Assert.Equal(0, rig.Door.TankCount);
      Assert.Equal(units, ShaftUnits(rig));
    });

  // Fails when a part is laid past the column's room (mutant: the drip's `room < perItem` stall dropped).
  [Fact]
  public void A_part_over_a_full_column_waits_in_the_door() {
    CupolaRig rig = Rig();
    rig.ChargeWithoutCoke(rig.ShaftCapacityUnits - 100);
    int full = ShaftUnits(rig);
    var (player, slot, errors) = Holding(Held(rig, Blank, 2));

    Click(rig, player);
    Drip(rig);

    Assert.Empty(errors);
    Assert.Equal(1, slot.StackSize);
    Assert.Equal(CastIronParts.UnitsOf(Blank), rig.Door!.TankUnits);
    Assert.Equal(full, ShaftUnits(rig));
  }

  // Fails when a shut door takes the part (mutant: DepositRefusal dropped from HandRefusal).
  [Fact]
  public void A_shut_door_refuses_a_part() {
    CupolaRig rig = Rig();
    rig.Door!.Toggle();
    var (player, slot, errors) = Holding(Held(rig, Blank));

    Click(rig, player);

    Assert.Equal(["iiex-tunneldoor-shut"], errors);
    Assert.Equal(1, slot.StackSize);
    Assert.Equal(0, rig.Door.TankCount);
  }

  // Fails when a part goes in behind fuel (mutant: the Follows arm dropped from HandRefusal).
  [Fact]
  public void A_door_holding_coke_refuses_a_part() {
    CupolaRig rig = Rig();
    Assert.True(rig.Door!.TryDeposit(Held(rig, "game:coke", 2)));
    var (player, slot, errors) = Holding(Held(rig, Blank));

    Click(rig, player);

    Assert.Equal(["iiex-tunneldoor-wronggrade"], errors);
    Assert.Equal(1, slot.StackSize);
    Assert.Equal(2, rig.Door.TankCount);
  }

  // Fails when brass or wrought stock is told of the boxes (mutant: the cupola arm dropped from UseBox's loose line).
  [Theory]
  [InlineData("iiex:bush-brass")]
  [InlineData("iiex:feedscrew")]
  public void A_brass_or_wrought_part_gets_the_cupolas_own_line(string code) {
    CupolaRig rig = Rig();
    var (player, slot, errors) = Holding(Held(rig, code));

    Click(rig, player);

    Assert.Equal(["iiex-tunneldoor-cupola-refuses"], errors);
    Assert.Equal(1, slot.StackSize);
    Assert.Equal(0, rig.Door!.TankCount);
  }

  // Fails when TakesOnClient answers true for a part the server refuses or drops its hand arm, or when the client
  // sounds a part as a box's load (mutant: the Tumble arm dropped from Use).
  [Theory]
  [InlineData(0, true, 1)]
  [InlineData(0, false, 0)]
  [InlineData(1, true, 0)]
  public void The_client_sounds_a_part_only_when_the_door_will_take_it(
    int held,
    bool open,
    int sounds
  ) =>
    WithSmallDoor(() => {
      CupolaRig rig = Rig();
      if (held > 0)
        Assert.True(TakesOne(rig));
      if (!open)
        rig.Door!.Toggle();
      rig.Door!.Api.World.Side.Returns(EnumAppSide.Client);
      rig.Door.Api.Side.Returns(EnumAppSide.Client);
      var (server, _, _) = Holding(Held(rig, Blank));
      EntityPlayer entity = server.Entity;
      IPlayerInventoryManager inventory = server.InventoryManager;
      var player = Substitute.For<IClientPlayer>();
      player.Entity.Returns(entity);
      player.InventoryManager.Returns(inventory);
      rig.World.World.ClearReceivedCalls();

      Click(rig, player);

      HandSounds.AssertSounded(
        rig.World.World,
        IiexSounds.Tumble,
        player,
        sounds
      );
      HandSounds.AssertSounded(rig.World.World, null, player, sounds);
    });

  private static bool TakesOne(CupolaRig rig) {
    var (player, slot, _) = Holding(Held(rig, Blank));
    Click(rig, player);
    return slot.Empty;
  }

  // Fails when hand parts leave the board alone (mutant: OnTakenByHand empty), drop what is over 750 u (mutant:
  // _droppedUnits set to 0 after a count), or a coke box keeps it (mutant: the clear dropped from OnBoxTipped).
  [Fact]
  public void The_board_counts_a_metal_box_for_each_750_units_of_parts() {
    CupolaRig rig = Rig();
    int measure = ItemChargingBox.MetalMeasure;
    int blank = CastIronParts.UnitsOf(Blank);
    int over = 2 * blank % measure;
    // A part under a box that carries what is left of the blanks past one.
    var (smallCode, _) = CastIronParts
      .All.OrderBy(p => p.Key)
      .First(p => p.Value >= measure - over && p.Value < measure);
    Assert.True(2 * blank / measure > 2 * (blank / measure));
    var (player, _, _) = Holding(Held(rig, Blank, 2));

    Click(rig, player);
    Assert.Equal(blank / measure, rig.Door!.DroppedBurdenBoxes);
    Click(rig, player);
    Assert.Equal(2 * blank / measure, rig.Door.DroppedBurdenBoxes);
    Assert.Equal(
      2 * blank / measure % (1 + BlockEntityTunnelDoor.BurdenBoxesFor(null)),
      (int)
        typeof(BlockEntityTunnelDoor)
          .GetField("_tipped", BindingFlags.NonPublic | BindingFlags.Instance)!
          .GetValue(rig.Door)!
    );

    Drip(rig);
    TipCoke(rig);
    Drip(rig);
    var (after, _, _) = Holding(Held(rig, smallCode));
    Click(rig, after);

    Assert.Equal(0, rig.Door.DroppedBurdenBoxes);
  }

  // Fails when the part sum is not saved (mutant: [Persist("droppedunits")] dropped).
  [Fact]
  public void The_sum_of_parts_not_yet_a_box_is_saved() {
    CupolaRig rig = Rig();
    var (player, _, _) = Holding(Held(rig, Blank));
    Click(rig, player);
    var tree = new TreeAttribute();

    rig.Door!.ToTreeAttributes(tree);

    Assert.Equal(
      CastIronParts.UnitsOf(Blank) % ItemChargingBox.MetalMeasure,
      tree.GetInt("droppedunits")
    );
  }

  // Fails when the door help names nothing to drop in, leaves out the cast blocks (Blocks arm) or the fuel
  // (TakesByHand asks CastIronParts alone), or names one while shut.
  [Fact]
  public void The_door_help_names_the_parts_to_drop_in_while_the_shutter_is_up() {
    CupolaRig rig = Rig();
    rig.Stock(Blank);
    rig.World.Register(
      new Block {
        Code = new AssetLocation("iiex:castiron-beam-n"),
        BlockId = 9000,
      }
    );
    var (player, _, _) = Holding(Held(rig, "game:coke"));

    string[] codes = [.. PartsNamed(rig, player)];

    Assert.Equal(
      ["game:coke", "iiex:castiron-beam-n", Blank, "iiex:metalchunk-pigiron"],
      codes.Order()
    );

    rig.Door!.Toggle();

    Assert.Empty(PartsNamed(rig, player));
  }

  private static IEnumerable<string> PartsNamed(
    CupolaRig rig,
    IPlayer player
  ) =>
    rig.Door!.Block.GetPlacedBlockInteractionHelp(
        rig.Door.Api.World,
        new BlockSelection {
          Position = rig.Door.Pos.Copy(),
          Face = BlockFacing.UP,
          SelectionBoxId = "tunneldoor",
        },
        player
      )
      .Where(line => line.ActionLangCode == "iiex:tunneldoor-help-part")
      .SelectMany(line => line.Itemstacks)
      .Select(stack => stack.Collectible.Code.ToString());
}

[Collection(SharedIiex.Name)]
public class CastIronPartsWorldTests {
  // Fails when a loaded world gives other parts than the shipped specs (mutant: the machine-tool steps dropped from
  // ReadFrom).
  [Fact]
  public void A_loaded_world_gives_the_same_parts_as_the_shipped_specs() {
    var read = CastIronParts.ReadFrom(SharedIiex.Get().World);

    Assert.Equal(
      CastIronParts.All.OrderBy(p => p.Key),
      read.OrderBy(p => p.Key)
    );
  }
}

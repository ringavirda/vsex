using System;
using System.Linq;
using System.Text;
using ExpandedLib.Catalogues;
using ExpandedLib.Machines;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The horn's routes as the loaded game declares them: which blank takes which, their blow counts, the
/// stations that turn them away and the orders a runner lays, and a blow through the registered routes.</summary>
[Collection(ItemViewsCollection.Name)]
public class CastAnvilHornRouteTests(WorkbenchSequenceTests.BenchWorld shared)
  : IClassFixture<WorkbenchSequenceTests.BenchWorld>,
    IDisposable {
  private const string OldHoop = "iiex:hoop (at the horn)";
  private const string OldThin = "iiex:thin hoop (at the horn)";
  private const string OldBand = "iiex:band (at the horn)";
  private const string OldCone = "iiex:cupola hat cone (at the horn)";
  private const string OldBowl = "iiex:shank ladle bowl (at the horn)";
  private const string Hoop = "iiex:castanvil-horn/hoop";
  private const string Thin = "iiex:castanvil-horn/thin-hoop";
  private const string Band = "iiex:castanvil-horn/band";
  private const string Cone = "iiex:castanvil-horn/cupola-hat-cone";
  private const string Bowl = "iiex:castanvil-horn/shank-ladle-bowl";

  private readonly TestWorld _world = shared.World;
  private readonly BlockPos _pos = new(9, 1, 9);

  private readonly System.Func<
    IWorldAccessor,
    ItemStack,
    System.Collections.Generic.IReadOnlyList<HornRoute>
  > _routes = CastAnvilHorn.Routes;

  public void Dispose() {
    CastAnvilHorn.Routes = _routes;
    Claims(true);
  }

  private ItemStack Stack(string code, int count = 1) =>
    new(_world.World.GetItem(new AssetLocation(code)), count);

  private ItemStack Hot(string code, int count, float temperature) {
    ItemStack stack = Stack(code, count);
    stack.Collectible.SetTemperature(_world.World, stack, temperature);
    return stack;
  }

  private static string[] Names(
    System.Collections.Generic.IEnumerable<ResolvedJob> routes
  ) => [.. routes.Select(r => r.Job.Id).Order()];

  // Fails when a job is not filed under the horn, or the rod, one plate and two plates lose a route.
  [Fact]
  public void The_rod_takes_three_routes_a_plate_one_and_two_plates_the_cone_too() {
    IWorldAccessor world = _world.World;

    Assert.Equal(
      [Band, Hoop, Thin],
      Names(HornRoutes.For(world, Stack("game:rod-iron")))
    );
    Assert.Equal(
      [Bowl],
      Names(HornRoutes.For(world, Stack("game:metalplate-iron")))
    );
    Assert.Equal(
      [Cone, Bowl],
      Names(HornRoutes.For(world, Stack("game:metalplate-iron", 2)))
    );
    Assert.Empty(HornRoutes.For(world, Stack("game:ingot-iron")));
    Assert.Empty(HornRoutes.For(world, null));
  }

  // Fails when a step's hits are changed: the route's blows are 5, 5, 7, 7 and 5 + 3 + 2.
  [Fact]
  public void The_routes_carry_the_page_s_blow_counts() {
    Assert.Equal([5], Hits(Hoop));
    Assert.Equal([5], Hits(Thin));
    Assert.Equal([7], Hits(Band));
    Assert.Equal([7], Hits(Cone));
    Assert.Equal([5, 3, 2], Hits(Bowl));
    Assert.All(
      CraftSequenceRegistry.Shared.Sequences(HornRoutes.Machine),
      s =>
        Assert.All(
          s.Steps,
          step => {
            Assert.Equal("game:hammer-*", step.Tool);
            Assert.NotNull(step.Help);
          }
        )
    );
  }

  private static int[] Hits(string recipe) =>
    [.. HornRoutes.Sequence(recipe)!.Steps.Select(s => s.Hits)];

  // Fails when the horn's sequences are not filed under the horn under each job's id and older name, or a grid recipe
  // still makes a route's part from its blank.
  [Fact]
  public void Each_route_is_a_job_that_answers_to_its_older_name_and_no_grid_recipe() {
    Assert.All(
      new[] { Hoop, Thin, Band, Cone, Bowl }.Zip([
        OldHoop,
        OldThin,
        OldBand,
        OldCone,
        OldBowl,
      ]),
      pair => {
        Assert.Equal(pair.First, JobRegistry.Shared.Find(pair.Second)?.Id);
        Assert.NotNull(HornRoutes.Sequence(pair.First));
        Assert.NotNull(HornRoutes.Sequence(pair.Second));
      }
    );
    Assert.DoesNotContain(
      _world.World.GridRecipes,
      r => r.Name.ToString().EndsWith("(at the horn)")
    );
  }

  // Fails when the order's slot, button, output or job is changed: the anvil has no window, so no press.
  [Fact]
  public void Orders_lay_the_blank_on_the_horn_and_press_nothing() {
    var orders = new BlockEntityCastAnvil().Orders(_world.World);

    Assert.Equal(
      new[] { Hoop, Thin, Band, Cone, Bowl }.Order(),
      orders.Select(o => o.Recipe).Order()
    );
    foreach (CraftOrder order in orders) {
      Assert.Null(order.PressId);
      Assert.Equal([BlockEntityCastAnvil.HornOrderSlot], order.OutputSlots);
      Assert.Equal(
        BlockEntityCastAnvil.HornOrderSlot,
        Assert.Single(order.Inputs).Slot
      );
      Assert.Null(order.Grid);
    }
    CraftOrder cone = orders.Single(o => o.Recipe == Cone);
    Assert.Equal(2, cone.Inputs[0].Ingredient.Quantity);
    Assert.Equal(
      "iiex:cupolahat-cone",
      cone.Product.Collectible.Code.ToString()
    );
  }

  // Fails when the unfaced anvil's description leaves out the horn, or the horn waits for a face.
  [Theory]
  [InlineData("en", "horn works")]
  [InlineData("ru", "только рог")]
  [InlineData("uk", "лише ріг")]
  public void The_unfaced_anvil_says_its_horn_works(string locale, string says) {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    player.Hold(Hot("game:rod-iron", 1, 1000f));
    Assert.True(Seat(player, player.ActiveSlot.Itemstack!));
    Pick(anvil, player, Hoop);
    Arm(player);

    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Crafted,
      Blows(anvil, player, 5)
    );
    Assert.Contains(
      says,
      (string)
        Newtonsoft.Json.Linq.JObject.Parse(
          System.IO.File.ReadAllText(
            System.IO.Path.Combine(
              RepoPaths.Assets("iiex"),
              "lang",
              locale + ".json"
            )
          )
        )["blockdesc-castanvil-bare"]!
    );
  }

  // Fails when the bench lists a horn route as one of its orders, which the craft walk then presses at the bench.
  [Fact]
  public void The_bench_lists_no_horn_route() {
    string[] orders =
    [
      .. new BlockEntityWorkbench().Orders(_world.World).Select(o => o.Recipe),
    ];

    Assert.NotEmpty(orders);
    Assert.DoesNotContain(orders, r => r.StartsWith("iiex:castanvil-horn/"));
  }

  private BlockEntityCastAnvil Anvil(out TestPlayer player) {
    var anvil = new BlockEntityCastAnvil();
    _world.Place(
      _pos,
      _world.World.GetBlock(new AssetLocation("iiex:castanvil-bare")),
      anvil
    );
    _world.Initialize(anvil);
    player = _world.Player();
    return anvil;
  }

  private bool Seat(TestPlayer player, ItemStack blank) =>
    player.UseControl(_pos, BlockCastAnvil.HornControl, blank, sneak: true);

  private void Pick(
    BlockEntityCastAnvil anvil,
    TestPlayer player,
    string recipe
  ) {
    player.LookAt(_pos, BlockCastAnvil.HornControl);
    Send(anvil, player, recipe);
  }

  private static void Send(
    BlockEntityCastAnvil anvil,
    TestPlayer player,
    string recipe
  ) =>
    anvil.OnReceivedClientPacket(
      player.Player,
      CastAnvilHorn.SeatPacket,
      Encoding.UTF8.GetBytes(recipe)
    );

  private void Arm(TestPlayer player) {
    player.Hold(
      new ItemStack(
        new Item {
          Code = new AssetLocation("game:hammer-iron"),
          ItemId = 9100,
          Tool = EnumTool.Hammer,
          Durability = 100,
        }
      )
    );
    player.LookAt(_pos, BlockCastAnvil.HornControl);
  }

  private static BlockEntityCastAnvil.HornBlowResult Blows(
    BlockEntityCastAnvil anvil,
    TestPlayer player,
    int count
  ) {
    BlockEntityCastAnvil.HornBlowResult result = default;
    for (int i = 0; i < count; i++)
      result = anvil.Blow(player.Player);
    return result;
  }

  private void Claims(bool allowed) =>
    _world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(allowed);

  // Fails when the registry's routes are not what the horn reads unless something assigns them.
  [Fact]
  public void The_horn_reads_the_registered_routes_with_nothing_assigned() {
    Assert.Equal(
      [Band, Hoop, Thin],
      CastAnvilHorn
        .Routes(_world.World, Stack("game:rod-iron"))
        .Select(r => r.Sequence.Recipe)
        .Order()
    );
    Assert.Equal(
      [1, 2],
      CastAnvilHorn
        .Routes(_world.World, Stack("game:metalplate-iron", 2))
        .Select(r => r.Blank)
        .Order()
    );
  }

  // Fails when a rod is seated with no pick, or the pick is not written on the piece, or the picked route is not the
  // one the blows run: the thin hoop's part comes out, not the hoop's.
  [Fact]
  public void A_rod_waits_for_the_picker_and_the_picked_route_is_blown() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    player.HoldOffHand(
      new ItemStack(
        new Item {
          Code = new AssetLocation("game:tongs"),
          ItemId = 9101,
          StorageFlags =
            EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand,
          Attributes = new JsonObject(JToken.Parse("{ heatResistant: true }")),
        }
      )
    );

    Assert.True(Seat(player, Hot("game:rod-iron", 3, 800f)));
    Assert.True(anvil.HornSlot.Empty);
    Assert.Equal(3, player.ActiveSlot.StackSize);

    Pick(anvil, player, Thin);

    Assert.Equal(1, anvil.HornSlot.StackSize);
    Assert.Equal(
      new HornWork(Thin, 1, 0),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
    Assert.Equal(2, player.ActiveSlot.StackSize);
    Arm(player);
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Crafted,
      Blows(anvil, player, 5)
    );
    Assert.Equal(
      HornRoutes
        .Of(_world.World, Stack("game:rod-iron"))
        .Single(r => r.Sequence.Recipe == Thin)
        .Output.Collectible.Code,
      anvil.HornSlot.Itemstack!.Collectible.Code
    );
  }

  // Fails when a taken-off piece is seated again through the picker's path with its progress wiped, or offered the
  // picker: a hoop taken off at 3 blows goes back on by sneak and right-click and finishes in 2.
  [Fact]
  public void A_hoop_taken_off_at_three_blows_and_reseated_by_a_click_finishes_in_two() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    Assert.True(Seat(player, Hot("game:rod-iron", 1, 800f)));
    Pick(anvil, player, Hoop);
    Assert.Equal(1, anvil.HornSlot.StackSize);
    Arm(player);
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Counted,
      Blows(anvil, player, 3)
    );

    anvil.HornSlot.Itemstack!.Collectible.SetTemperature(
      _world.World,
      anvil.HornSlot.Itemstack,
      200f
    );
    player.Hold(null);
    Assert.True(player.UseControl(_pos, BlockCastAnvil.HornControl));
    Assert.True(anvil.HornSlot.Empty);
    ItemStack taken = player
      .Hotbar.Select(h => h.Itemstack)
      .OfType<ItemStack>()
      .Concat(_world.Drops)
      .Single();
    Assert.Equal(new HornWork(Hoop, 1, 3), HornWork.Of(taken));
    taken.Collectible.SetTemperature(_world.World, taken, 800f);

    Assert.True(Seat(player, taken));

    Assert.Equal(1, anvil.HornSlot.StackSize);
    Assert.Equal(
      new HornWork(Hoop, 1, 3),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
    Arm(player);
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Counted,
      anvil.Blow(player.Player)
    );
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Crafted,
      anvil.Blow(player.Player)
    );
  }

  // Fails when a blank carrying a route's progress is offered every route: a part-raised cone in hand offers the
  // bowl, and a pick of the bowl takes one of its two plates.
  [Fact]
  public void A_part_raised_cone_in_hand_offers_no_bowl_and_a_pick_of_it_takes_nothing() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    ItemStack plates = Hot("game:metalplate-iron", 2, 800f);
    new HornWork(Cone, 1, 4).WriteTo(plates);

    Assert.Equal(
      [Cone],
      CastAnvilHorn.Offered(_world.World, plates).Select(r => r.Sequence.Recipe)
    );
    player.Hold(plates);
    Pick(anvil, player, Bowl);
    Assert.True(anvil.HornSlot.Empty);
    Assert.Equal(2, player.ActiveSlot.StackSize);

    Assert.True(Seat(player, plates));
    Assert.Equal(2, anvil.HornSlot.StackSize);
    Assert.Equal(
      new HornWork(Cone, 1, 4),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
  }

  // Fails when a pick overwrites the progress a blank carries: a hoop's 3 blows, picked again, go back to none.
  [Fact]
  public void A_pick_of_the_carried_route_keeps_its_progress() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    ItemStack rod = Hot("game:rod-iron", 1, 800f);
    new HornWork(Hoop, 1, 3).WriteTo(rod);
    player.Hold(rod);

    Pick(anvil, player, Hoop);

    Assert.Equal(
      new HornWork(Hoop, 1, 3),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
  }

  // Fails when a job loses its 'aliases', or the horn matches a stored key against the job's id alone: a bowl part-bent
  // under the old name, saved on the horn, rings instead of counting its third blow.
  [Fact]
  public void A_bowl_saved_on_the_horn_under_its_old_name_keeps_its_progress() {
    BlockEntityCastAnvil saved = Anvil(out _);
    ItemStack plate = Hot("game:metalplate-iron", 1, 800f);
    new HornWork(OldBowl, 2, 2).WriteTo(plate);
    saved.HornSlot.Itemstack = plate;
    var tree = new TreeAttribute();
    saved.ToTreeAttributes(tree);

    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    anvil.FromTreeAttributes(tree, _world.World);
    Arm(player);

    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.StepDone,
      anvil.Blow(player.Player)
    );
    Assert.Equal(
      new HornWork(Bowl, 3, 0),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
  }

  // Fails when a piece carrying the old name is offered nothing or every route in hand, or a pick by that name is
  // refused.
  [Fact]
  public void A_hoop_carried_under_its_old_name_seats_by_hoop_alone() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    ItemStack rod = Hot("game:rod-iron", 1, 800f);
    new HornWork(OldHoop, 1, 3).WriteTo(rod);

    Assert.Equal(
      [Hoop],
      CastAnvilHorn.Offered(_world.World, rod).Select(r => r.Sequence.Recipe)
    );
    player.Hold(rod);
    Pick(anvil, player, OldHoop);
    Arm(player);
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Crafted,
      Blows(anvil, player, 2)
    );
  }

  // The lang keys the anvil's info asked for, each with its arguments: the test world translates nothing.
  private static string[] Said(BlockEntityCastAnvil anvil, TestPlayer player) {
    TestLang.Service.ClearReceivedCalls();
    anvil.GetBlockInfo(player.Player, new StringBuilder());
    return
    [
      .. TestLang
        .Service.ReceivedCalls()
        .Select(c => c.GetArguments())
        .Where(a => a.Length == 2 && a[1] is object[])
        .Select(a => string.Join("|", [a[0], .. (object[])a[1]!])),
    ];
  }

  // Fails when the step line is not the current step's 'help', or a finished part still reads as worked.
  [Fact]
  public void The_horn_info_reads_the_step_s_help() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    ItemStack plate = Hot("game:metalplate-iron", 1, 800f);
    new HornWork(OldBowl, 2, 2).WriteTo(plate);
    anvil.HornSlot.Itemstack = plate;
    string[] said = Said(anvil, player);

    Assert.Contains(
      "iiex:castanvil-info-hornwork|iiex:craftstep-hornbowl-2|2",
      said
    );
    Assert.DoesNotContain("iiex:castanvil-info-hornbent", said);
  }

  // Fails when the info or the blow indexes the route's steps by the saved step as it stands.
  [Theory]
  [InlineData(9, "iiex:craftstep-hornbowl-3", 3)]
  [InlineData(0, "iiex:craftstep-hornbowl-1", 1)]
  [InlineData(-4, "iiex:craftstep-hornbowl-1", 1)]
  public void A_step_the_route_does_not_have_is_read_as_its_nearest(
    int saved,
    string help,
    int step
  ) {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    ItemStack plate = Hot("game:metalplate-iron", 1, 800f);
    new HornWork(Bowl, saved, 0).WriteTo(plate);
    anvil.HornSlot.Itemstack = plate;

    Assert.Contains(
      $"iiex:castanvil-info-hornwork|{help}|0",
      Said(anvil, player)
    );
    Arm(player);
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Counted,
      anvil.Blow(player.Player)
    );
    Assert.Equal(
      new HornWork(Bowl, step, 1),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
  }

  // Fails when the blanks are a fixed list: a rod or plate is lost, or a stack no job takes is taken, or a blank of
  // another mod's horn job is not.
  [Fact]
  public void The_horn_takes_the_blanks_of_its_jobs() {
    IWorldAccessor world = _world.World;
    Assert.True(CastAnvilHorn.Takes(world, Stack("game:rod-iron")));
    Assert.True(CastAnvilHorn.Takes(world, Stack("game:metalplate-iron")));
    Assert.False(CastAnvilHorn.Takes(world, Stack("game:ingot-iron")));
    Assert.False(CastAnvilHorn.Takes(world, null));
    try {
      Assert.Empty(
        JobRegistry.Shared.Contribute([
          new Job(
            "test:castanvil-horn/strip",
            HornRoutes.Machine,
            [new JobStack("item", "game:ingot-iron")],
            [new JobStack("item", "iiex:hoop")],
            [],
            JobNeeds.None,
            JobShow.None,
            JsonObject.FromJson(
              "{ \"steps\": [{ \"tool\": \"game:hammer-*\", \"hits\": 1 }] }"
            ),
            []
          ),
        ])
      );

      Assert.True(CastAnvilHorn.Takes(world, Stack("game:ingot-iron")));
    } finally {
      CraftSequenceLoader.Load(_world.Api);
      JobLoader.Load(_world.Api);
    }
  }

  // Fails when the seat packet skips the look check: a player looking at the cell above, at the anvil's key, or at
  // nothing seats the blank on this anvil.
  [Fact]
  public void The_seat_packet_seats_nothing_for_a_player_not_looking_at_the_horn() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    player.Hold(Hot("game:rod-iron", 2, 800f));

    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = _pos.UpCopy(),
        SelectionBoxId = BlockCastAnvil.HornControl,
      }
    );
    Send(anvil, player, Hoop);
    Assert.True(anvil.HornSlot.Empty);

    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = _pos,
        SelectionBoxId = BlockCastAnvil.KeyControl,
      }
    );
    Send(anvil, player, Hoop);
    Assert.True(anvil.HornSlot.Empty);

    player.Player.CurrentBlockSelection.Returns((BlockSelection)null!);
    Send(anvil, player, Hoop);
    Assert.True(anvil.HornSlot.Empty);
    Assert.Equal(2, player.ActiveSlot.StackSize);

    player.LookAt(_pos, BlockCastAnvil.HornControl);
    Send(anvil, player, Hoop);
    Assert.Equal(1, anvil.HornSlot.StackSize);
  }

  // Fails when the seat packet takes the blank from anywhere but the sender's active slot: the rod lies in another
  // slot and a hammer is in hand.
  [Fact]
  public void The_seat_packet_takes_only_the_blank_in_the_active_slot() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    player.Hotbar[1].Itemstack = Hot("game:rod-iron", 2, 800f);
    Arm(player);

    Send(anvil, player, Hoop);

    Assert.True(anvil.HornSlot.Empty);
    Assert.Equal(2, player.Hotbar[1].StackSize);
  }

  // Fails when a route is seated from fewer blanks than it takes, leaving the horn holding a part-blank.
  [Fact]
  public void A_route_is_not_seated_from_fewer_blanks_than_it_takes() {
    BlockEntityCastAnvil anvil = Anvil(out _);
    HornRoute cone = HornRoutes
      .Of(_world.World, Stack("game:metalplate-iron", 2))
      .Single(r => r.Sequence.Recipe == Cone);
    var hand = new DummySlot(Stack("game:metalplate-iron"));

    Assert.False(anvil.SeatHorn(hand, cone));

    Assert.True(anvil.HornSlot.Empty);
    Assert.Equal(1, hand.StackSize);
  }

  // Fails when a pick the hand cannot pay seats the cone, or a pick of a route the blank does not take seats anything.
  [Fact]
  public void A_pick_the_hand_cannot_make_seats_nothing() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    player.Hold(Hot("game:metalplate-iron", 1, 800f));

    Pick(anvil, player, Cone);
    Assert.True(anvil.HornSlot.Empty);
    Assert.Equal(1, player.ActiveSlot.StackSize);

    player.Hold(Hot("game:rod-iron", 1, 800f));
    Pick(anvil, player, Bowl);
    Assert.True(anvil.HornSlot.Empty);
    Assert.Equal(1, player.ActiveSlot.StackSize);
  }

  // Fails when the single plate opens the picker or is seated with a pick written, or when the bowl's three steps run
  // out of order or short, or when its part is not the bowl.
  [Fact]
  public void A_plate_seats_with_no_picker_and_is_blown_into_the_bowl_in_ten_blows() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);

    Assert.True(Seat(player, Hot("game:metalplate-iron", 1, 800f)));

    Assert.Equal(1, anvil.HornSlot.StackSize);
    Assert.True(player.ActiveSlot.Empty);
    Assert.Null(HornWork.Of(anvil.HornSlot.Itemstack));
    Arm(player);
    Blows(anvil, player, 9);
    Assert.Equal(
      new HornWork(Bowl, 3, 1),
      HornWork.Of(anvil.HornSlot.Itemstack)
    );
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Crafted,
      anvil.Blow(player.Player)
    );
    Assert.Equal(
      "iiex:shankladle-bowl",
      anvil.HornSlot.Itemstack!.Collectible.Code.ToString()
    );
  }

  // Fails when the cone seats one plate, is not the two-plate route, or its seventh blow does not make it.
  [Fact]
  public void Two_plates_picked_for_the_cone_leave_the_hand_and_make_it_in_seven_blows() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);

    Assert.True(Seat(player, Hot("game:metalplate-iron", 2, 800f)));
    Assert.True(anvil.HornSlot.Empty);
    Pick(anvil, player, Cone);

    Assert.Equal(2, anvil.HornSlot.StackSize);
    Assert.True(player.ActiveSlot.Empty);
    Arm(player);
    Blows(anvil, player, 6);
    Assert.Equal(
      "metalplate-iron",
      anvil.HornSlot.Itemstack!.Collectible.Code.Path
    );
    Assert.Equal(
      BlockEntityCastAnvil.HornBlowResult.Crafted,
      anvil.Blow(player.Player)
    );
    Assert.Equal(
      "iiex:cupolahat-cone",
      anvil.HornSlot.Itemstack!.Collectible.Code.ToString()
    );
  }

  // Fails when either packet skips the claim check: a player without Use access seats a blank or strikes the piece.
  [Fact]
  public void The_packets_of_a_player_without_claim_access_change_nothing() {
    BlockEntityCastAnvil anvil = Anvil(out TestPlayer player);
    player.Hold(Hot("game:rod-iron", 2, 800f));
    try {
      Claims(false);
      Pick(anvil, player, Hoop);
      Assert.True(anvil.HornSlot.Empty);

      Claims(true);
      Pick(anvil, player, Hoop);
      Assert.Equal(1, anvil.HornSlot.StackSize);
      Arm(player);
      ItemSlot hand = player.ActiveSlot;

      Claims(false);
      anvil.OnReceivedClientPacket(
        player.Player,
        CastAnvilHorn.BlowPacket,
        null!
      );
      Assert.Equal(
        new HornWork(Hoop, 1, 0),
        HornWork.Of(anvil.HornSlot.Itemstack)
      );
      Assert.Equal(
        100,
        hand.Itemstack.Collectible.GetRemainingDurability(hand.Itemstack)
      );

      Claims(true);
      anvil.OnReceivedClientPacket(
        player.Player,
        CastAnvilHorn.BlowPacket,
        null!
      );
      Assert.Equal(
        new HornWork(Hoop, 1, 1),
        HornWork.Of(anvil.HornSlot.Itemstack)
      );
    } finally {
      Claims(true);
    }
  }
}

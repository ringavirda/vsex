using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Recipes.Grid.Machines;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The screw plate threads the bolt blanks of the off hand into bolts, one per held two seconds, and the
/// vice screw blanks into vice screws, one per held <see cref="ItemScrewPlate.ViceScrewHoldSeconds"/>.</summary>
public class ItemScrewPlateTests {
  private const float Tick = 0.5f;

  private sealed class Rig {
    public TestWorld World { get; } = new();
    public TestPlayer Player { get; }
    public ItemScrewPlate Plate { get; } =
      new() {
        Code = new AssetLocation("iiex:screwplate-iron"),
        ItemId = 960,
        Durability = 100,
        HeldSounds = new HeldSounds(),
      };
    public Item Blank { get; }
    public Item Bolt { get; }
    public Item ScrewBlank { get; }
    public Item Screw { get; }

    public Rig() {
      Blank = OffHandItem("iiex:boltblank");
      Bolt = World.RegisterItem("iiex:bolt");
      ScrewBlank = OffHandItem("iiex:vicescrewblank");
      Screw = World.RegisterItem("iiex:vicescrew");
      World.Register(Plate);
      Player = World.Player();
    }

    public Item OffHandItem(string code) {
      Item item = World.RegisterItem(code);
      item.StorageFlags =
        EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand;
      return item;
    }

    public void Arm(int blanks, int remaining = 100, Item? blank = null) {
      var plate = new ItemStack(Plate);
      plate.Attributes.SetInt("durability", remaining);
      Player.Hold(plate);
      Player.HoldOffHand(
        blanks > 0 ? new ItemStack(blank ?? Blank, blanks) : null
      );
    }

    public int Screws =>
      Player
        .Hotbar.Where(s => s.Itemstack?.Collectible == Screw)
        .Sum(s => s.StackSize)
      + World.Drops.Where(s => s.Collectible == Screw).Sum(s => s.StackSize);

    public int Blanks => Player.OffHandSlot.Itemstack?.StackSize ?? 0;

    public int Bolts =>
      Player
        .Hotbar.Where(s => s.Itemstack?.Collectible == Bolt)
        .Sum(s => s.StackSize)
      + World.Drops.Where(s => s.Collectible == Bolt).Sum(s => s.StackSize);

    public int Remaining =>
      Player.ActiveSlot.Empty
        ? 0
        : Plate.GetRemainingDurability(Player.ActiveSlot.Itemstack);

    /// <summary>Puts the player's entity in the client's world.</summary>
    public ICoreClientAPI OnClient() {
      IClientWorldAccessor world = World.ClientApi.World;
      world.PlayerByUid(Player.Entity.PlayerUID).Returns(Player.Player);
      Player.Entity.World = world;
      return World.ClientApi;
    }

    public EnumHandHandling Start() {
      var handling = EnumHandHandling.NotHandled;
      Plate.OnHeldInteractStart(
        Player.ActiveSlot,
        Player.Entity,
        null,
        null,
        true,
        ref handling
      );
      return handling;
    }

    public bool Step(float seconds) =>
      Plate.OnHeldInteractStep(
        seconds,
        Player.ActiveSlot,
        Player.Entity,
        null,
        null
      );

    public bool Stop(float seconds) {
      Plate.OnHeldInteractStop(
        seconds,
        Player.ActiveSlot,
        Player.Entity,
        null,
        null
      );
      return true;
    }

    public float Hold(float seconds) {
      Start();
      float used = 0f;
      while (used < seconds) {
        used += Tick;
        if (!Step(used))
          break;
      }
      Stop(used);
      return used;
    }
  }

  // Fails when the wear constant is 0 or the blank is not taken or the bolt not given.
  [Fact]
  public void A_full_hold_turns_one_blank_into_one_bolt_and_wears_the_plate_four() {
    var rig = new Rig();
    rig.Arm(3);

    rig.Hold(ItemScrewPlate.HoldSeconds);

    Assert.Equal(2, rig.Blanks);
    Assert.Equal(1, rig.Bolts);
    Assert.Equal(
      100 - FormingRecipeDefinitions.HandThreadingWear,
      rig.Remaining
    );
    Assert.Equal(96, rig.Remaining);
  }

  // Fails when the plate's last wear throws or loses a bolt: the break reads the player entity's selection box.
  [Fact]
  public void A_plate_worn_out_by_threading_breaks_cleanly_and_keeps_the_bolts_made() {
    var rig = new Rig();
    int threads = 100 / FormingRecipeDefinitions.HandThreadingWear;
    rig.Arm(threads + 5);

    rig.Hold((threads + 5) * ItemScrewPlate.HoldSeconds);

    Assert.True(rig.Player.ActiveSlot.Empty);
    Assert.Equal(threads, rig.Bolts);
    Assert.Equal(5, rig.Blanks);
  }

  // Fails when the bolt is made at the default 20 (the carry in Thread removed): the blank was 800.
  [Fact]
  public void A_hot_blank_threads_into_a_hot_bolt() {
    var rig = new Rig();
    rig.Arm(1);
    ItemStack blank = rig.Player.OffHandSlot.Itemstack;
    blank.Collectible.SetTemperature(rig.World.World, blank, 800f, false);

    rig.Hold(ItemScrewPlate.HoldSeconds);

    ItemStack bolt = Assert
      .Single(
        rig.Player.Hotbar.Where(s => s.Itemstack?.Collectible == rig.Bolt),
        s => true
      )
      .Itemstack;
    Assert.Equal(
      800f,
      bolt.Collectible.GetTemperature(rig.World.World, bolt),
      1
    );
  }

  // Fails when a hold shorter than the two seconds threads a blank.
  [Fact]
  public void A_short_hold_threads_nothing() {
    var rig = new Rig();
    rig.Arm(3);

    rig.Hold(ItemScrewPlate.HoldSeconds - Tick);

    Assert.Equal(3, rig.Blanks);
    Assert.Equal(0, rig.Bolts);
    Assert.Equal(100, rig.Remaining);
  }

  // Fails when a blank the bolt cutter has begun is threaded (mutant: ThreadingOf ignores the strokes) or is refused
  // without saying where it goes (mutant: the client's code always NoBlankCode).
  [Fact]
  public void A_part_worked_blank_stays_in_the_off_hand() {
    var rig = new Rig();
    BenchDies.Register(rig.World);
    rig.Arm(3);
    rig.Player.OffHandSlot.Itemstack.Attributes.SetInt(
      BlockEntityFastenerBench.StrokesDoneKey,
      2
    );
    ICoreClientAPI client = rig.OnClient();

    EnumHandHandling handling = rig.Start();
    bool goesOn = rig.Step(ItemScrewPlate.HoldSeconds);
    rig.Stop(ItemScrewPlate.HoldSeconds);

    Assert.Equal(EnumHandHandling.NotHandled, handling);
    Assert.False(goesOn);
    Assert.Equal(3, rig.Blanks);
    Assert.Equal(0, rig.Bolts);
    client
      .Received(1)
      .TriggerIngameError(
        rig.Plate,
        "iiex-partworked-boltcutter",
        Arg.Any<string>()
      );
    Assert.Single(
      client.ReceivedCalls(),
      c => c.GetMethodInfo().Name == "TriggerIngameError"
    );
  }

  // Fails when the server sends the line of a click the client left unhandled (mutant: the send put back beside
  // the client's), which would show it twice on a server that did hear the click.
  [Fact]
  public void The_server_sends_no_line_for_a_refused_click() {
    var rig = new Rig();
    rig.Arm(0);

    rig.Start();

    Assert.DoesNotContain(
      rig.Player.ServerPlayer!.ReceivedCalls(),
      c => c.GetMethodInfo().Name == "SendIngameError"
    );
  }

  // Fails when the off-hand check is skipped: an empty off hand or one holding other stock must change nothing.
  // Fails when the client shows no line for the refused click (mutant: the client's branch removed).
  [Fact]
  public void No_blank_in_the_off_hand_changes_nothing() {
    var rig = new Rig();
    rig.Arm(0);
    ICoreClientAPI client = rig.OnClient();

    EnumHandHandling handling = rig.Start();
    bool goesOn = rig.Step(ItemScrewPlate.HoldSeconds);
    rig.Stop(ItemScrewPlate.HoldSeconds);

    Assert.Equal(EnumHandHandling.NotHandled, handling);
    Assert.False(goesOn);
    Assert.Equal(0, rig.Bolts);
    Assert.Equal(100, rig.Remaining);
    client
      .Received(1)
      .TriggerIngameError(
        rig.Plate,
        ItemScrewPlate.NoBlankCode,
        Arg.Any<string>()
      );

    rig.Player.OffHandSlot.Itemstack = new ItemStack(rig.Bolt, 2);
    rig.Hold(ItemScrewPlate.HoldSeconds);
    Assert.Equal(2, rig.Blanks);
    Assert.Equal(100, rig.Remaining);
  }

  // Fails when the hold stops after one blank, or runs on with none left.
  [Fact]
  public void The_hold_goes_on_to_the_next_blank_while_blanks_last() {
    var rig = new Rig();
    rig.Arm(2);

    rig.Hold(3 * ItemScrewPlate.HoldSeconds);

    Assert.Equal(0, rig.Blanks);
    Assert.Equal(2, rig.Bolts);
    Assert.Equal(92, rig.Remaining);
  }

  // Fails when the hold counts from the start of the click, so 1.5 holds thread a second blank on the next step.
  [Fact]
  public void A_hold_of_one_and_a_half_times_the_seconds_threads_exactly_one_blank() {
    var rig = new Rig();
    rig.Arm(3);

    rig.Hold(1.5f * ItemScrewPlate.HoldSeconds);

    Assert.Equal(2, rig.Blanks);
    Assert.Equal(1, rig.Bolts);
  }

  // Fails when a click's count survives the release, so the second hold owes less than its two seconds.
  [Fact]
  public void Two_separate_holds_thread_one_blank_each() {
    var rig = new Rig();
    rig.Arm(3);

    rig.Hold(ItemScrewPlate.HoldSeconds);
    rig.Hold(ItemScrewPlate.HoldSeconds);

    Assert.Equal(1, rig.Blanks);
    Assert.Equal(2, rig.Bolts);
  }

  // Fails when a started hold answers other than PreventDefault, which plays the swing of a build click.
  [Fact]
  public void A_started_hold_prevents_the_default_click() {
    var rig = new Rig();
    rig.Arm(1);

    Assert.Equal(EnumHandHandling.PreventDefault, rig.Start());
  }

  // Fails when a held right click repeating the begin-use shows the no-blank error each time.
  [Fact]
  public void The_no_blank_error_is_sent_on_the_first_event_only() {
    var rig = new Rig();
    rig.Arm(0);
    ICoreClientAPI client = rig.OnClient();
    var handling = EnumHandHandling.NotHandled;

    rig.Plate.OnHeldInteractStart(
      rig.Player.ActiveSlot,
      rig.Player.Entity,
      null,
      null,
      false,
      ref handling
    );

    client
      .DidNotReceive()
      .TriggerIngameError(
        Arg.Any<object>(),
        Arg.Any<string>(),
        Arg.Any<string>()
      );
  }

  // Fails when a blank of another domain passes for iiex's: that off hand must change nothing.
  [Fact]
  public void A_blank_of_another_domain_is_refused() {
    var rig = new Rig();
    rig.Arm(0);
    Item other = rig.OffHandItem("other:boltblank");
    rig.Player.HoldOffHand(new ItemStack(other, 2));

    rig.Hold(ItemScrewPlate.HoldSeconds);

    Assert.Equal(2, rig.Blanks);
    Assert.Equal(0, rig.Bolts);
    Assert.Equal(100, rig.Remaining);
  }

  // Fails when a broken plate keeps the hold going: the last step answers false and the next blank stays.
  [Fact]
  public void A_plate_that_breaks_ends_the_hold() {
    var rig = new Rig();
    rig.Arm(3, remaining: FormingRecipeDefinitions.HandThreadingWear);
    rig.Start();

    bool goesOn = rig.Step(ItemScrewPlate.HoldSeconds);

    Assert.False(goesOn);
    Assert.True(rig.Player.ActiveSlot.Empty);
    Assert.Equal(2, rig.Blanks);
    Assert.Equal(1, rig.Bolts);
  }

  // Fails when the held help drops the off-hand line.
  [Fact]
  public void The_help_names_the_thread_action() {
    var rig = new Rig();
    rig.Arm(1);

    var help = rig.Plate.GetHeldInteractionHelp(rig.Player.ActiveSlot);

    Assert.Contains(
      help,
      h => h.ActionLangCode == "iiex:screwplate-help-thread"
    );
  }

  // Fails when a vice screw blank is not taken, the screw not given, the wear not the bolt's 4 or the blank answered
  // with a bolt.
  [Fact]
  public void A_full_hold_turns_one_vice_screw_blank_into_the_screw_and_wears_the_plate_four() {
    var rig = new Rig();
    rig.Arm(2, blank: rig.ScrewBlank);

    rig.Hold(ItemScrewPlate.ViceScrewHoldSeconds);

    Assert.Equal(1, rig.Blanks);
    Assert.Equal(1, rig.Screws);
    Assert.Equal(0, rig.Bolts);
    Assert.Equal(
      100 - FormingRecipeDefinitions.HandThreadingWear,
      rig.Remaining
    );
  }

  // Fails when the screw is threaded in a bolt's two seconds: the screw's time is the bolt's scaled by the units.
  [Fact]
  public void A_bolt_length_hold_threads_no_vice_screw() {
    var rig = new Rig();
    rig.Arm(2, blank: rig.ScrewBlank);

    rig.Hold(ItemScrewPlate.HoldSeconds);

    Assert.Equal(2, rig.Blanks);
    Assert.Equal(0, rig.Screws);
    Assert.Equal(100, rig.Remaining);
    Assert.Equal(8.16f, ItemScrewPlate.ViceScrewHoldSeconds, 0.001f);
  }
}

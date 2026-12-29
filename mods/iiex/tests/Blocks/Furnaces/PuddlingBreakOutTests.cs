using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using IronIndustryExpanded.Items;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Xunit;
using Rig = IronIndustryExpanded.Tests.PuddlingTapTests.Rig;

namespace IronIndustryExpanded.Tests;

/// <summary>A set puddling bath broken out piece by piece with chisel and hammer: the piece each hit takes, the
/// hold on the bed and at the door, the refusals and the sinking surface.</summary>
[Collection("RccSettings")]
public class PuddlingBreakOutTests {
  private const string Lump = "iiex:metallump-pigiron";
  private const string Chunk = "iiex:metalchunk-pigiron";
  private const string Bit = "iiex:metalbit-pigiron";
  private const string Cinder = "iiex:tapcinder";

  private sealed class Rolls(params double[] rolls) : Random {
    private int _next;

    public override double NextDouble() => rolls[_next++ % rolls.Length];
  }

  // A set bath of 300 u less what is lost, over a world whose clock stands past the wait between hits.
  private static Rig SetBath(float carbon = 1f, float lost = 0f) {
    Rig rig = PuddlingTapTests.Stood();
    foreach (string code in new[] { Lump, Chunk, Bit })
      rig.World.RegisterItem(code);
    rig.World.World.ElapsedMilliseconds.Returns(10000L);
    Assert.True(rig.Bed.TryFettle());
    for (int i = 0; i < 4; i++)
      Assert.True(rig.Bed.TryChargePig(i / 2));
    Assert.True(rig.Bed.MeltDown(1f));
    ReflectionHelpers.SetField(rig.Bed, "_carbon", carbon);
    ReflectionHelpers.SetField(rig.Bed, "_lostUnits", lost);
    rig.Bed.FreezeBath();
    return rig;
  }

  private static string? Hit(Rig rig, params double[] rolls) {
    Assert.True(rig.Bed.TryBreakOut(new Rolls(rolls), out string? piece));
    return piece;
  }

  // Fails when the lump's chance does not fall with the units left (mutant: the flat 0.75): 300 u give 0.1.
  [Theory]
  [InlineData(0.09, 0.9, "metallump-pigiron", 225)]
  [InlineData(0.11, 0.49, "metalchunk-pigiron", 275)]
  [InlineData(0.11, 0.5, "metalbit-pigiron", 295)]
  public void A_hit_takes_a_lump_else_a_chunk_else_a_bit(
    double first,
    double second,
    string piece,
    int left
  ) {
    Rig rig = SetBath();

    Assert.Equal(piece, Hit(rig, first, second));
    Assert.Equal(left, rig.Bed.IronUnits);
  }

  // Fails when a piece larger than what is left comes out (mutants: either units guard dropped).
  [Theory]
  [InlineData(250f, "metalchunk-pigiron")]
  [InlineData(280f, "metalbit-pigiron")]
  public void No_piece_is_larger_than_the_iron_left(float lost, string piece) {
    Rig rig = SetBath(lost: lost);

    Assert.Equal(piece, Hit(rig, 0.0));
  }

  // Fails when the boil's start counts as pig (mutant: > made >=).
  [Theory]
  [InlineData(0.71f, "metalbit-pigiron")]
  [InlineData(0.7f, "metalbit-decarburizediron")]
  public void A_bath_set_in_the_boil_breaks_out_decarburized(
    float carbon,
    string piece
  ) {
    Rig rig = SetBath(carbon);

    Assert.Equal(piece, Hit(rig, 0.9));
  }

  // Fails when a remainder under a bit holds the bed (mutant: cleared only at nothing left).
  [Theory]
  [InlineData(292f, "metalbit-pigiron")]
  [InlineData(297f, null)]
  public void Under_a_bit_the_bed_is_clear(float lost, string? piece) {
    Rig rig = SetBath(lost: lost);

    Assert.Equal(piece, Hit(rig, 0.9));
    Assert.False(rig.Bed.HasBath);
    Assert.True(rig.Bed.NeedsFettle);
  }

  // Fails when a live bath is chiselled out (mutant: the frozen check gone).
  [Fact]
  public void A_live_bath_gives_nothing() {
    Rig rig = PuddlingTapTests.Stood();
    PuddlingTapTests.WorkedOut(rig.Bed);

    Assert.False(rig.Bed.TryBreakOut(new Rolls(0.0), out _));
    Assert.True(rig.Bed.HasBath);
  }

  // Fails when brokenOut is not saved, or an old save without it reads anything but the whole bath.
  [Fact]
  public void What_was_broken_out_survives_a_tree_round_trip() {
    Rig rig = SetBath();
    Hit(rig, 0.0);
    var tree = new TreeAttribute();
    rig.Furnace.ToTreeAttributes(tree);

    Rig other = PuddlingTapTests.Stood();
    other.Furnace.FromTreeAttributes(tree, other.World.World);
    Assert.Equal(225, other.Bed.IronUnits);

    tree.RemoveAttribute("brokenOut");
    other.Furnace.FromTreeAttributes(tree, other.World.World);
    Assert.Equal(300, other.Bed.IronUnits);
  }

  // Fails when clearing the bed keeps brokenOut: the next heat is short of what the last one gave.
  [Fact]
  public void The_next_heat_has_its_whole_iron() {
    Rig rig = SetBath();
    while (rig.Bed.HasBath)
      Hit(rig, 0.0);

    PuddlingTapTests.WorkedOut(rig.Bed);
    rig.Bed.ClearBed();
    Assert.True(rig.Bed.TryFettle());
    Assert.True(rig.Bed.TryChargePig(0));
    Assert.True(rig.Bed.MeltDown(1f));

    Assert.Equal(ItemPig.PigUnits, rig.Bed.IronUnits);
  }

  // A broken tool leaves its slot empty, without the game's sound and particles.
  private sealed class Vanishes(CollectibleObject item)
    : CollectibleBehavior(item) {
    public override void OnDestroyItem(
      IWorldAccessor world,
      Entity byEntity,
      ItemSlot itemSlot,
      ref EnumHandling handling
    ) {
      itemSlot.Itemstack = null;
      handling = EnumHandling.PreventDefault;
    }
  }

  private sealed record Hands(
    IServerPlayer Player,
    ItemSlot Chisel,
    List<string> Got
  );

  private static Hands Tools(Rig rig, bool hammer = true) {
    Item chisel = rig.World.RegisterItem("game:chisel-iron");
    chisel.Tool = EnumTool.Chisel;
    chisel.Durability = 100;
    Item mallet = rig.World.RegisterItem("game:hammer-iron");
    mallet.Tool = EnumTool.Hammer;
    IServerPlayer player = PuddlingTapTests.Player(new ItemStack(chisel));
    var off = new DummySlot(hammer ? new ItemStack(mallet) : null);
    player.Entity.LeftHandItemSlot.Returns(off);
    var got = new List<string>();
    player
      .InventoryManager.TryGiveItemstack(
        Arg.Do<ItemStack>(s => got.Add(s.Collectible.Code.ToString()))
      )
      .Returns(call => {
        call.Arg<ItemStack>().StackSize = 0;
        return true;
      });
    return new Hands(player, player.InventoryManager.ActiveHotbarSlot, got);
  }

  private static bool Step(Rig rig, IPlayer player) =>
    StepAt(rig, player, rig.Furnace.Pos, BlockPuddlingHearth.BedControl);

  private static bool StepAt(
    Rig rig,
    IPlayer player,
    BlockPos cell,
    string? box = null
  ) =>
    ((IFillerInteractionTarget)rig.Furnace.Block).OnFillerInteractStep(
      0.5f,
      rig.World.World,
      player,
      new BlockSelection {
        Position = rig.Furnace.Pos.Copy(),
        SelectionBoxId = box,
      },
      cell
    );

  private static void Later(Rig rig, long ms) =>
    rig.World.World.ElapsedMilliseconds.Returns(10000L + ms);

  private static Rig OpenSetBath(float lost = 0f) {
    Rig rig = SetBath(lost: lost);
    rig.World.World.Rand.Returns(new Rolls(0.9));
    rig.Furnace.ToggleMain();
    return rig;
  }

  // Fails when the hold takes a piece a step whatever the clock (mutant: no wait), or none after the first, or
  // the chisel is not worn.
  [Fact]
  public void A_held_chisel_takes_a_piece_each_half_second() {
    Rig rig = OpenSetBath();
    Hands hands = Tools(rig);

    Assert.True(PuddlingTapTests.ClickBed(rig, hands.Player));
    Later(rig, 400);
    Assert.True(Step(rig, hands.Player));
    Assert.Equal([Bit], hands.Got);

    Later(rig, 500);
    Assert.True(Step(rig, hands.Player));

    Assert.Equal([Bit, Bit], hands.Got);
    Assert.Equal(
      98,
      hands.Chisel.Itemstack!.Collectible.GetRemainingDurability(
        hands.Chisel.Itemstack
      )
    );
  }

  // Fails when the last hit gives no tap cinder, or the hold takes more from the cleared bed.
  [Fact]
  public void The_last_hit_gives_the_tap_cinder_and_ends_the_hold() {
    Rig rig = OpenSetBath(lost: 290f);
    Hands hands = Tools(rig);

    Assert.True(PuddlingTapTests.ClickBed(rig, hands.Player));
    Later(rig, 500);
    Assert.True(Step(rig, hands.Player));

    Assert.Equal([Bit, Bit, Cinder], hands.Got);
    Later(rig, 1000);
    Assert.True(Step(rig, hands.Player));
    Assert.Equal([Bit, Bit, Cinder], hands.Got);
  }

  // Fails when the step over the cleared bed declines: the game clicks again and the chisel shuts the door.
  [Fact]
  public void A_hold_carried_past_the_last_hit_leaves_the_door_open() {
    Rig rig = OpenSetBath(lost: 290f);
    Hands hands = Tools(rig);
    BlockPos opening = rig.Furnace.Pos.UpCopy();

    Assert.True(ClickCell(rig, hands.Player, opening));
    for (int i = 1; i <= 3; i++) {
      Later(rig, 500 * i);
      if (!StepAt(rig, hands.Player, opening))
        ClickCell(rig, hands.Player, opening);
    }

    Assert.False(rig.Bed.HasBath);
    Assert.True(rig.Furnace.MainDoorOpen);
  }

  // Fails when only the server spends the press: the client's step declines over the cleared bed.
  [Fact]
  public void The_client_spends_its_press_over_a_cleared_bed() {
    Rig rig = OpenSetBath(lost: 297f);
    Hands hands = Tools(rig);
    Hit(rig, 0.9);
    rig.World.World.Side.Returns(EnumAppSide.Client);

    Assert.True(Step(rig, hands.Player));
    Assert.True(ControlPress.Holds(hands.Player, rig.Furnace.Pos));
  }

  // Fails when a hold on the tap or the board spends the press over a cleared bed.
  [Theory]
  [InlineData(BlockPuddlingHearth.TapControl)]
  [InlineData(BlockPuddlingHearth.BoardControl)]
  public void A_hold_off_the_bed_spends_no_press(string box) {
    Rig rig = OpenSetBath(lost: 297f);
    Hands hands = Tools(rig);
    Hit(rig, 0.9);

    Assert.False(StepAt(rig, hands.Player, rig.Furnace.Pos, box));
    Assert.False(ControlPress.Holds(hands.Player, rig.Furnace.Pos));
  }

  // Fails when a chisel that breaks on the last hit leaves the press unspent: the step declines, the game clicks
  // again and the empty hand shuts the door (mutants: the spent press gone; the click not remembered).
  [Fact]
  public void A_chisel_broken_on_the_last_hit_leaves_the_door_open() {
    Rig rig = OpenSetBath(lost: 290f);
    Hands hands = Tools(rig);
    hands.Chisel.Itemstack!.Attributes.SetInt("durability", 2);
    Item chisel = hands.Chisel.Itemstack.Item;
    chisel.CollectibleBehaviors = [new Vanishes(chisel)];
    BlockPos opening = rig.Furnace.Pos.UpCopy();

    Assert.True(ClickCell(rig, hands.Player, opening));
    for (int i = 1; i <= 3; i++) {
      Later(rig, 500 * i);
      if (!StepAt(rig, hands.Player, opening))
        ClickCell(rig, hands.Player, opening);
    }

    Assert.True(hands.Chisel.Empty);
    Assert.False(rig.Bed.HasBath);
    Assert.True(rig.Furnace.MainDoorOpen);
  }

  // Fails when a tool gone mid-hold leaves the client's press unspent, the bath not yet synced as cleared.
  [Theory]
  [InlineData("chisel")]
  [InlineData("hammer")]
  public void The_client_spends_its_press_when_a_tool_is_gone(string tool) {
    Rig rig = OpenSetBath();
    Hands hands = Tools(rig);
    rig.World.World.Side.Returns(EnumAppSide.Client);
    BlockPos opening = rig.Furnace.Pos.UpCopy();
    Assert.True(ClickCell(rig, hands.Player, opening));

    Drop(hands, tool);

    Assert.True(StepAt(rig, hands.Player, opening));
    Assert.True(ControlPress.Holds(hands.Player, rig.Furnace.Pos));
  }

  // Fails when a hammer gone mid-hold leaves the server's press unspent.
  [Fact]
  public void The_server_spends_its_press_when_the_hammer_is_gone() {
    Rig rig = OpenSetBath();
    Hands hands = Tools(rig);
    Assert.True(PuddlingTapTests.ClickBed(rig, hands.Player));

    Drop(hands, "hammer");

    Assert.True(Step(rig, hands.Player));
    Assert.True(ControlPress.Holds(hands.Player, rig.Furnace.Pos));
  }

  // Fails when the chisel hold outlives its release (mutant: the stop keeps it) or another hotbar slot
  // (mutant: the slot not compared).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_chisel_hold_ends_with_its_release_and_its_slot(bool released) {
    Rig rig = OpenSetBath();
    Hands hands = Tools(rig);
    Assert.True(PuddlingTapTests.ClickBed(rig, hands.Player));

    if (released)
      ((IFillerInteractionTarget)rig.Furnace.Block).OnFillerInteractStop(
        1f,
        rig.World.World,
        hands.Player,
        new BlockSelection { Position = rig.Furnace.Pos.Copy() },
        rig.Furnace.Pos
      );
    else
      hands.Player.InventoryManager.ActiveHotbarSlotNumber.Returns(1);
    Drop(hands, "chisel");

    Assert.False(Step(rig, hands.Player));
    Assert.False(ControlPress.Holds(hands.Player, rig.Furnace.Pos));
  }

  private static void Drop(Hands hands, string tool) =>
    (
      tool == "chisel" ? hands.Chisel : hands.Player.Entity.LeftHandItemSlot
    ).Itemstack = null;

  // Fails when the opening offers the plain shut where an empty hand works the bed (mutants: no sneak key; the
  // key on every door cell).
  [Theory]
  [InlineData(true, 1, "shift")]
  [InlineData(true, 2, null)]
  [InlineData(false, 1, null)]
  public void The_shut_verb_takes_the_sneak_key_where_the_empty_hand_works_the_bed(
    bool set,
    int up,
    string? key
  ) {
    Rig rig = OpenSetBath();
    if (!set)
      ReflectionHelpers.SetField(rig.Bed, "_frozen", false);
    IServerPlayer player = PuddlingTapTests.Player();

    WorldInteraction shut = ((IFillerInteractionTarget)rig.Furnace.Block)
      .GetFillerInteractionHelp(
        rig.World.World,
        new BlockSelection { Position = rig.Furnace.Pos.Copy() },
        player,
        rig.Furnace.Pos.UpCopy(up)
      )
      .Single(v => v.ActionLangCode == IiexLang.ChargedoorHelpShut);

    Assert.Equal(key, shut.HotKeyCode);
  }

  // Fails when the chisel needs no hammer: the click is taken, where the item should have it.
  [Fact]
  public void A_chisel_without_a_hammer_passes() {
    Rig rig = OpenSetBath();
    Hands hands = Tools(rig, hammer: false);

    Assert.False(PuddlingTapTests.ClickBed(rig, hands.Player));
    Assert.Empty(hands.Got);
  }

  // Fails when the door opening takes the chisel as a pull on the door: the leaf moves and nothing comes out.
  [Fact]
  public void The_door_opening_takes_the_chisel_through_to_the_bed() {
    Rig rig = OpenSetBath();
    Hands hands = Tools(rig);

    Assert.True(
      ((IFillerInteractionTarget)rig.Furnace.Block).OnFillerInteractStart(
        rig.World.World,
        hands.Player,
        new BlockSelection { Position = rig.Furnace.Pos.Copy() },
        rig.Furnace.Pos.UpCopy()
      )
    );

    Assert.True(rig.Furnace.MainDoorOpen);
    Assert.Equal([Bit], hands.Got);
  }

  // Fails when the door, ball or live-bath refusal is dropped from the hit.
  [Theory]
  [InlineData("iiex-hearth-mainshut")]
  [InlineData("iiex-hearth-ballstodraw")]
  [InlineData("iiex-hearth-bathlive")]
  public void A_hit_is_refused_with_its_line(string error) {
    Rig rig = OpenSetBath();
    if (error == "iiex-hearth-mainshut")
      rig.Furnace.ToggleMain();
    if (error == "iiex-hearth-ballstodraw") {
      var tree = new TreeAttribute();
      rig.Furnace.ToTreeAttributes(tree);
      tree.SetInt("ballsMade", 1);
      tree.SetInt("balls", 1);
      rig.Furnace.FromTreeAttributes(tree, rig.World.World);
    }
    if (error == "iiex-hearth-bathlive")
      ReflectionHelpers.SetField(rig.Bed, "_frozen", false);
    Hands hands = Tools(rig);

    Assert.True(PuddlingTapTests.ClickBed(rig, hands.Player));

    hands.Player.Received(1).SendIngameError(error);
    Assert.Empty(hands.Got);
  }

  // Fails when an empty hand on a set bath says nothing, or the line also meets casing iron or a live bath.
  [Fact]
  public void An_empty_hand_on_a_set_bath_says_it_has_set() {
    Rig rig = OpenSetBath();
    IServerPlayer player = PuddlingTapTests.Player();

    Assert.True(PuddlingTapTests.ClickBed(rig, player));
    player.Received(1).SendIngameError("iiex-hearth-bathfrozen");

    IServerPlayer iron = PuddlingTapTests.Player(
      new ItemStack(rig.World.RegisterItem("iiex:band"))
    );
    Assert.True(PuddlingTapTests.ClickBed(rig, iron));
    ReflectionHelpers.SetField(rig.Bed, "_frozen", false);
    player.ClearReceivedCalls();
    PuddlingTapTests.ClickBed(rig, player);

    iron.DidNotReceive().SendIngameError("iiex-hearth-bathfrozen");
    player.DidNotReceive().SendIngameError("iiex-hearth-bathfrozen");
  }

  // Fails when an empty hand at the open door of a set bath shuts the leaf, or the lifted leaf no longer does.
  [Fact]
  public void An_empty_hand_through_the_open_door_of_a_set_bath_says_it_has_set() {
    Rig rig = OpenSetBath();
    IServerPlayer player = PuddlingTapTests.Player();

    Assert.True(ClickCell(rig, player, rig.Furnace.Pos.UpCopy()));
    player.Received(1).SendIngameError("iiex-hearth-bathfrozen");
    Assert.True(rig.Furnace.MainDoorOpen);

    Assert.True(ClickCell(rig, player, rig.Furnace.Pos.UpCopy(2)));
    Assert.False(rig.Furnace.MainDoorOpen);
  }

  private static bool ClickCell(Rig rig, IPlayer player, BlockPos cell) =>
    ((IFillerInteractionTarget)rig.Furnace.Block).OnFillerInteractStart(
      rig.World.World,
      player,
      new BlockSelection { Position = rig.Furnace.Pos.Copy() },
      cell
    );

  private static double BathTop(Shape shape) {
    ShapeElement fire = shape
      .Elements.Single(e => e.Name == "Bath")
      .Children!.Single(e => e.Name == "BathFire");
    return fire.To![1] - fire.From![1];
  }

  // Fails when the surface does not sink with what is broken out, or the mesh key does not follow it.
  [Fact]
  public void The_set_surface_sinks_as_the_iron_comes_out() {
    Rig rig = SetBath();
    Shape shape = PuddlingTapTests.HearthShape();
    double full = BathTop(rig.Furnace.DrawnShape(shape));
    string key = rig.Furnace.MeshKey;

    Hit(rig, 0.0);
    Hit(rig, 0.0);

    Assert.Equal(full / 2, BathTop(rig.Furnace.DrawnShape(shape)), 6);
    Assert.Equal(full, BathTop(shape));
    Assert.NotEqual(key, rig.Furnace.MeshKey);
  }
}

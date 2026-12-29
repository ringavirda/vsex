using System.Linq;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A lit torch held on a shaft hearth's tap, with Shift or without.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class HearthHeldFlameTests {
  private const float HoldSeconds = 3.2f;

  private sealed record Scene(
    TestWorld World,
    BlockEntityShaftFurnace Furnace,
    FurnaceTapHole Tap
  );

  private static Scene Cupola(int charge = 0, bool blower = true) {
    var rig = new CupolaRig(charge: charge, tuyereBlocks: false);
    return Fire(rig.World, rig.Furnace, rig.Furnace.IronHole, blower);
  }

  private static Scene ColdBlast(bool blower = true) {
    var rig = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();
    return Fire(rig.World, rig.Core, rig.IronTap, blower);
  }

  /// <summary>A charged hearth, unlit, on a main that feeds it for as long as the world runs.</summary>
  private static Scene Blown(bool cupola) {
    if (cupola) {
      var rig = new CupolaRig().FeedBlast();
      rig.Tick(2);
      return Fire(rig.World, rig.Furnace, rig.Furnace.IronHole, blower: true);
    }
    var blast = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();
    blast.RunLive(2);
    return Fire(blast.World, blast.Core, blast.IronTap, blower: true);
  }

  private static Scene Fire(
    TestWorld world,
    BlockEntityShaftFurnace furnace,
    FurnaceTapHole tap,
    bool blower
  ) {
    BlowInRig.StandFiller(world, tap);
    ReflectionHelpers.SetField(furnace, "_blastPassing", blower);
    return new Scene(world, furnace, tap);
  }

  /// <summary>Holds the lit torch for <see cref="HoldSeconds"/> at the tap, as a player looking at it with Shift down.</summary>
  private static TestPlayer Hold(
    Scene scene,
    BlockPos? looking = null,
    float seconds = HoldSeconds,
    ItemStack? torch = null
  ) {
    TestPlayer player = scene.World.Player();
    Press(scene, player, looking, seconds, torch);
    return player;
  }

  private static void Press(
    Scene scene,
    TestPlayer player,
    BlockPos? looking = null,
    float seconds = HoldSeconds,
    ItemStack? torch = null
  ) {
    BlockPos cell = looking ?? scene.Tap.Pos.Copy();
    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = cell, Face = BlockFacing.NORTH }
    );
    player.UseHeld(
      cell,
      torch ?? BlowInRig.LitTorch(scene.World),
      null,
      BlockFacing.NORTH,
      sneak: true,
      ctrl: false,
      seconds
    );
  }

  /// <summary>Holds the button down for <paramref name="ms"/> at the tap: the client starts a use the hearth refused
  /// again every 250 ms.</summary>
  private static void KeepPressing(Scene scene, TestPlayer player, int ms) {
    for (int held = 0; held < ms; held += 250) {
      scene.World.AdvanceBlockEntityTime(250);
      Press(scene, player);
    }
  }

  private static int Said(TestPlayer player, string code) =>
    player
      .ServerPlayer!.ReceivedCalls()
      .Count(c =>
        c.GetMethodInfo().Name == "SendIngameError"
        && (string)c.GetArguments()[0]! == code
      );

  private static bool FireStands(Scene scene) =>
    scene
      .World.Accessor.GetBlock(scene.Tap.Pos.AddCopy(BlockFacing.NORTH))
      .Code?.ToShortString() == "game:fire";

  // Fails when the hearth answers no IIgnitable: vanilla then sets a fire block and never reaches the tap.
  [Fact]
  public void A_shifted_torch_held_on_the_open_cupola_tap_blows_it_in() {
    Scene scene = Cupola();
    scene.Tap.SetPlugged(false);

    Hold(scene);

    Assert.True(scene.Furnace.BlownIn);
    Assert.False(FireStands(scene));
  }

  [Fact]
  public void A_shifted_torch_held_on_the_plugged_cupola_tap_names_the_plug() {
    Scene scene = Cupola();
    Assert.True(scene.Tap.IsPlugged);

    TestPlayer player = Hold(scene);

    Assert.False(scene.Furnace.BlownIn);
    Assert.False(FireStands(scene));
    AssertSaid(player, "iiex-tap-plugneedsrabble");
  }

  // Fails when the hold is judged by the principal's cell instead of the cell looked at.
  [Fact]
  public void A_shifted_torch_held_off_the_cupola_tap_blows_nothing_in() {
    Scene scene = Cupola();
    scene.Tap.SetPlugged(false);

    Hold(scene, looking: scene.Furnace.Pos.Copy());

    Assert.False(scene.Furnace.BlownIn);
  }

  // Fails when the tap's light waits past the end of vanilla's torch hold (mutant: IgniteOver returns under
  // IgniteHoldSeconds - 0.05f): the hold ends at 3.2 s and lights at once.
  [Fact]
  public void A_shifted_torch_lights_the_cupola_where_vanillas_hold_ends() {
    Scene scene = Cupola();
    scene.Tap.SetPlugged(false);

    Hold(scene, seconds: 3.2f);

    Assert.True(scene.Furnace.BlownIn);
  }

  [Fact]
  public void A_shifted_torch_held_on_the_open_cold_blast_tap_blows_it_in() {
    Scene scene = ColdBlast();
    scene.Tap.SetPlugged(false);

    Hold(scene);

    Assert.True(scene.Furnace.BlownIn);
    Assert.False(FireStands(scene));
  }

  [Fact]
  public void A_shifted_torch_held_on_the_plugged_cold_blast_tap_names_the_plug() {
    Scene scene = ColdBlast();
    Assert.True(scene.Tap.IsPlugged);

    TestPlayer player = Hold(scene);

    Assert.False(scene.Furnace.BlownIn);
    Assert.False(FireStands(scene));
    AssertSaid(player, "iiex-tap-plugneedsrabble");
  }

  // Fails when the hold answers for any held item: a firestarter then blows the cupola in.
  [Fact]
  public void A_firestarter_on_the_open_cupola_tap_is_not_ignitable() {
    Scene scene = Cupola();
    scene.Tap.SetPlugged(false);

    Assert.Equal(EnumIgniteState.NotIgnitable, Firestarter(scene));
  }

  [Fact]
  public void A_firestarter_on_the_open_cold_blast_tap_is_not_ignitable() {
    Scene scene = ColdBlast();
    scene.Tap.SetPlugged(false);

    Assert.Equal(EnumIgniteState.NotIgnitable, Firestarter(scene));
  }

  // Fails when the filler keeps a flame's plain click from the held torch (mutant: FireAnswers answers false).
  [Theory]
  [InlineData(true, false)]
  [InlineData(true, true)]
  [InlineData(false, false)]
  [InlineData(false, true)]
  public void A_torch_clicked_and_held_on_an_open_tap_lights_it(
    bool cupola,
    bool sneak
  ) {
    Scene scene = Kind(cupola, blower: true);
    scene.Tap.SetPlugged(false);
    TestPlayer player = scene.World.Player();
    player.Hold(BlowInRig.LitTorch(scene.World));
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);

    player.Click(
      new BlockSelection {
        Position = scene.Tap.Pos.Copy(),
        Face = BlockFacing.NORTH,
        HitPosition = new Vec3d(0.5, 0.5, 0),
      },
      sneak,
      ctrl: false,
      sprint: false,
      seconds: HoldSeconds,
      slices: null
    );

    Assert.True(scene.Furnace.BlownIn);
    Assert.False(FireStands(scene));
  }

  // The hearth's own answer to the click lights nothing: the flame is the held item's. Fails when a plain click
  // lights the tap through the block (mutant: Interact lights through the click again) or says anything.
  [Fact]
  public void A_torch_click_on_an_open_cupola_tap_does_nothing() {
    Scene scene = Cupola();
    scene.Tap.SetPlugged(false);

    TestPlayer player = Click(scene);

    Assert.False(scene.Furnace.BlownIn);
    DidNotSay(player, "iiex-tapnocoke");
    DidNotSay(player, "iiex-tapalreadylit");
  }

  // Fails when a click lights the cold blast tap (mutant: Interact lights through the click again).
  [Fact]
  public void A_torch_click_on_an_open_cold_blast_tap_does_nothing() {
    Scene scene = ColdBlast();
    scene.Tap.SetPlugged(false);

    Click(scene);

    Assert.False(scene.Furnace.BlownIn);
  }

  // Fails when a hold begun on a blown in furnace goes unanswered (mutant: the Say call in
  // TryIgnite removed) or a fresh hold says "nocoke" for it.
  [Fact]
  public void A_second_torch_hold_on_a_blown_in_cupola_says_it_is_blown_in() {
    Scene scene = Cupola();
    scene.Tap.SetPlugged(false);
    Hold(scene);
    Assert.True(scene.Furnace.BlownIn);

    TestPlayer player = Hold(scene);

    AssertSaid(player, "iiex-tapalreadylit");
    DidNotSay(player, "iiex-tapnocoke");
  }

  // Fails when a lit furnace's plugged tap asks for the plug to be broken.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_torch_on_a_lit_plugged_tap_says_it_is_blown_in(bool cupola) {
    Scene scene = Blown(cupola);
    scene.Tap.SetPlugged(false);
    Hold(scene);
    Assert.True(scene.Furnace.BlownIn);
    scene.Tap.SetPlugged(true);

    TestPlayer player = Hold(scene);

    AssertSaid(player, "iiex-tapalreadylit");
    DidNotSay(player, "iiex-tap-plugneedsrabble");
  }

  // Fails when the hold that lights the furnace is answered "already blown in" while the button stays down (mutant:
  // the Skip call in IgniteOver removed), or a press after a pause is not answered.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_torch_held_on_past_the_light_is_not_told_it_is_blown_in(
    bool cupola
  ) {
    Scene scene = Blown(cupola);
    scene.Tap.SetPlugged(false);
    TestPlayer player = Hold(scene);
    Assert.True(scene.Furnace.BlownIn);

    KeepPressing(scene, player, 3000);
    Assert.True(scene.Furnace.BlownIn);
    Assert.Equal(0, Said(player, "iiex-tapalreadylit"));

    scene.World.AdvanceBlockEntityTime(1000);
    Press(scene, player);
    Assert.Equal(1, Said(player, "iiex-tapalreadylit"));
  }

  // Fails when a held flame on an open tap of an empty cupola is not refused by name.
  [Fact]
  public void A_shifted_torch_held_on_an_empty_cupola_names_the_coke_it_lacks() {
    Scene scene = Cupola(charge: -1);
    scene.Tap.SetPlugged(false);

    TestPlayer player = Hold(scene);

    Assert.False(scene.Furnace.BlownIn);
    Assert.False(FireStands(scene));
    AssertSaid(player, "iiex-tapnocoke");
  }

  #region No blast

  private static Scene Kind(bool cupola, bool blower) =>
    cupola ? Cupola(blower: blower) : ColdBlast(blower);

  private static float Charge(Scene scene) =>
    scene.Furnace.ShaftColumns.Values.Sum(column => column.TotalUnits);

  // Fails when the light ignores the blast (mutant: CanBlowIn without LacksBlast), or the refusal leaves the flame set
  // as a fire block, spends the torch, or burns charge.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_torch_held_on_a_cold_furnace_with_no_blast_is_refused_and_leaves_all_as_it_was(
    bool cupola
  ) {
    Scene scene = Kind(cupola, blower: false);
    scene.Tap.SetPlugged(false);
    ItemStack torch = BlowInRig.LitTorch(scene.World);
    float charge = Charge(scene);
    float carbon = scene.Furnace.ShaftCarbonUnits;

    TestPlayer player = Hold(scene, torch: torch);

    Assert.False(scene.Furnace.BlownIn);
    Assert.Equal(FurnaceState.Idle, scene.Furnace.State);
    Assert.False(FireStands(scene));
    Assert.Equal(1, torch.StackSize);
    Assert.Equal(charge, Charge(scene));
    Assert.Equal(carbon, scene.Furnace.ShaftCarbonUnits);
    AssertSaid(player, "iiex-tapnoblast");
    DidNotSay(player, "iiex-tapnocoke");
  }

  // Fails when the refusal waits for a call at second 0 (mutant: Say behind secondsIgniting <= 0), repeats while the
  // button stays down (mutant: Mark answers true), or is not told to a later press (mutant: Mark answers !known).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_torch_held_down_with_no_blast_is_told_once_and_a_later_press_again(
    bool cupola
  ) {
    Scene scene = Kind(cupola, blower: false);
    scene.Tap.SetPlugged(false);
    TestPlayer player = Hold(scene);
    Assert.Equal(1, Said(player, "iiex-tapnoblast"));

    KeepPressing(scene, player, 3000);
    Assert.Equal(1, Said(player, "iiex-tapnoblast"));

    scene.World.AdvanceBlockEntityTime(1000);
    Press(scene, player);
    Assert.Equal(2, Said(player, "iiex-tapnoblast"));
  }

  // Fails when a changed reason is held back with the old one (mutant: Mark compares no text).
  [Fact]
  public void A_reason_that_changes_under_the_held_torch_is_told_at_once() {
    Scene scene = Cupola(charge: -1, blower: false);
    scene.Tap.SetPlugged(false);
    TestPlayer player = Hold(scene);
    Assert.Equal(1, Said(player, "iiex-tapnocoke"));

    foreach (ChargeColumn column in scene.Furnace.ShaftColumns.Values)
      column.Push("coke", 40, 20f, default);
    Press(scene, player);

    Assert.Equal(1, Said(player, "iiex-tapnoblast"));
  }

  // Fails when a blast that stops part way through the hold is not told (mutant: Say behind secondsIgniting <= 0).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_blast_that_stops_under_the_held_torch_is_told(bool cupola) {
    Scene scene = Kind(cupola, blower: true);
    scene.Tap.SetPlugged(false);
    TestPlayer player = Hold(scene, seconds: 0f);
    Assert.Equal(
      EnumIgniteState.Ignitable,
      FurnaceTapVerbs.TryIgnite(player.Entity, scene.Furnace.Pos, 1.9f)
    );

    ReflectionHelpers.SetField(scene.Furnace, "_blastPassing", false);

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      FurnaceTapVerbs.TryIgnite(player.Entity, scene.Furnace.Pos, 2f)
    );
    Assert.Equal(1, Said(player, "iiex-tapnoblast"));
  }

  // Fails when a refused hold leaves anything behind that refuses the next one (mutant: TryIgnite keeps the refused
  // flame holders and answers them NotIgnitablePreventDefault from then on).
  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(false, false)]
  public void The_same_player_lights_a_tap_that_refused_the_hold_before(
    bool cupola,
    bool shut
  ) {
    Scene scene = Kind(cupola, blower: shut);
    scene.Tap.SetPlugged(shut);
    ItemStack torch = BlowInRig.LitTorch(scene.World);
    TestPlayer player = Hold(scene, torch: torch);
    Assert.False(scene.Furnace.BlownIn);

    scene.Tap.SetPlugged(false);
    ReflectionHelpers.SetField(scene.Furnace, "_blastPassing", true);
    Press(scene, player, torch: torch);

    Assert.True(scene.Furnace.BlownIn);
  }

  // The client's side of the same: it answers the hold and lights nothing. Fails as the test above does.
  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(false, false)]
  public void The_client_takes_the_hold_at_a_tap_that_refused_it_before(
    bool cupola,
    bool shut
  ) {
    Scene scene = Kind(cupola, blower: shut);
    scene.Tap.SetPlugged(shut);
    TestPlayer player = Hold(scene, seconds: 0f);
    scene.World.World.Side.Returns(EnumAppSide.Client);
    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      FurnaceTapVerbs.TryIgnite(player.Entity, scene.Furnace.Pos, 1f)
    );

    scene.Tap.SetPlugged(false);
    ReflectionHelpers.SetField(scene.Furnace, "_blastPassing", true);

    Assert.Equal(
      EnumIgniteState.IgniteNow,
      FurnaceTapVerbs.TryIgnite(
        player.Entity,
        scene.Furnace.Pos,
        FurnaceTapVerbs.IgniteHoldSeconds
      )
    );
    var handling = EnumHandling.PassThrough;
    FurnaceTapVerbs.IgniteOver(
      player.Entity,
      scene.Furnace.Pos,
      FurnaceTapVerbs.IgniteHoldSeconds,
      ref handling
    );
    Assert.False(scene.Furnace.BlownIn);
  }

  // Fails when the refusal lives in the hold alone (mutant: the check moved out of TryLightFromTap): the direct light
  // lands.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_light_at_the_tap_is_refused_with_no_blast(bool cupola) {
    Scene scene = Kind(cupola, blower: false);

    Assert.False(scene.Furnace.TryLightFromTap(scene.Tap.Pos));
    Assert.False(scene.Furnace.BlownIn);
  }

  // Fails when a running blower does not suffice (mutant: LacksBlast reads BlastFlowLps, which an unlit furnace
  // keeps at 0).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void A_torch_held_on_a_cold_furnace_with_blast_lights_it(bool cupola) {
    Scene scene = Kind(cupola, blower: true);
    scene.Tap.SetPlugged(false);

    TestPlayer player = Hold(scene);

    Assert.True(scene.Furnace.BlownIn);
    DidNotSay(player, "iiex-tapnoblast");
  }

  // Fails when the reading is a flag set by hand rather than the furnace's own tick (mutant: BlastPassing replaced by
  // a blast the tuyeres took last tick, which is 0 until lit).
  [Fact]
  public void A_blower_just_started_is_enough_on_a_cupola() {
    var rig = new CupolaRig().FeedBlast();
    Assert.False(rig.Furnace.TryLightFromTap(rig.Furnace.Pos));

    rig.Tick(2);

    Assert.True(rig.Furnace.BlastPassing);
    Assert.True(rig.Furnace.TryLightFromTap(rig.Furnace.Pos));
  }

  [Fact]
  public void A_blower_just_started_is_enough_on_a_cold_blast_furnace() {
    var rig = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();
    Assert.False(rig.Core.TryLightFromTap(rig.Core.Pos));

    rig.RunLive(2);

    Assert.True(rig.Core.BlastPassing);
    Assert.True(rig.Core.TryLightFromTap(rig.Core.Pos));
  }

  // Fails when the chamber is not read (mutant: the BankOutTemp test dropped, a hot hearth refused) or the line moves
  // (mutant: <= BankOutTemp).
  [Theory]
  [InlineData(true, 100f, true)]
  [InlineData(true, 0f, true)]
  [InlineData(true, -1f, false)]
  [InlineData(false, 100f, true)]
  [InlineData(false, 0f, true)]
  [InlineData(false, -1f, false)]
  public void A_hearth_over_the_bank_out_line_lights_with_no_blast(
    bool cupola,
    float over,
    bool lights
  ) {
    Scene scene = Kind(cupola, blower: false);
    scene.Tap.SetPlugged(false);
    ReflectionHelpers.SetProperty(
      scene.Furnace,
      "_internalTemp",
      IiexValues.BankOutTemp + over
    );

    Hold(scene);

    Assert.Equal(lights, scene.Furnace.BlownIn);
  }

  // Fails when the blast is named before the charge (mutant: the ChargeWouldCatch refusal moved above the flooded and
  // coke refusals).
  [Theory]
  [InlineData(true, "iiex-tapnocoke")]
  [InlineData(false, "iiex-tapnocoke-columns")]
  public void A_missing_charge_is_named_before_the_blast(
    bool cupola,
    string said
  ) {
    Scene scene = cupola ? Cupola(charge: -1, blower: false) : ColdBlastEmpty();
    scene.Tap.SetPlugged(false);

    TestPlayer player = Hold(scene);

    AssertSaid(player, said);
    DidNotSay(player, "iiex-tapnoblast");
  }

  private static Scene ColdBlastEmpty() {
    var rig = new ColdBlastFurnaceRig(charge: -1).PressuriseBlast();
    return Fire(rig.World, rig.Core, rig.IronTap, blower: false);
  }

  #endregion

  // Fails when the shared tap help drops the blow-in or its Shift hotkey; both hearths read it from there.
  [Fact]
  public void An_open_cupola_tap_lists_the_blow_in_on_shift() {
    Scene scene = Cupola();
    scene.Tap.SetPlugged(false);

    AssertBlowInOnShift(HelpAt(scene));
  }

  [Fact]
  public void An_open_cold_blast_tap_lists_the_blow_in_on_shift() {
    Scene scene = ColdBlast();
    scene.Tap.SetPlugged(false);

    AssertBlowInOnShift(HelpAt(scene));
  }

  [Fact]
  public void A_plugged_cupola_tap_lists_no_blow_in() {
    Scene scene = Cupola();

    Assert.DoesNotContain(HelpAt(scene), h => h.ActionLangCode == BlowInHelp);
  }

  [Fact]
  public void The_handbook_lists_the_blow_in_on_shift() {
    Scene scene = Cupola();

    AssertBlowInOnShift(
      FurnaceTapVerbs.HandbookTapHelp(scene.World.World, "iiex")
    );
  }

  private const string BlowInHelp = "iiex:blockhelp-tap-blowin";

  private static WorldInteraction[] HelpAt(Scene scene) =>
    ((IFillerInteractionTarget)scene.Tap.Block).GetFillerInteractionHelp(
      scene.World.World,
      new BlockSelection { Position = scene.Furnace.Pos.Copy() },
      scene.World.Player().Player,
      scene.Tap.Pos
    );

  private static void AssertBlowInOnShift(WorldInteraction[] help) {
    WorldInteraction verb = Assert.Single(
      help,
      h => h.ActionLangCode == BlowInHelp
    );
    Assert.Equal("shift", verb.HotKeyCode);
  }

  /// <summary>The hearth's answer to a firestarter held past the ignite time at the tap, as vanilla's firestarter asks it.</summary>
  private static EnumIgniteState Firestarter(Scene scene) {
    TestPlayer player = scene.World.Player();
    player.Hold(
      new ItemStack(
        new ItemFirestarter {
          Code = new AssetLocation("game:firestarter"),
          ItemId = 7001,
        }
      )
    );
    player.Player.CurrentBlockSelection.Returns(
      new BlockSelection {
        Position = scene.Tap.Pos.Copy(),
        Face = BlockFacing.NORTH,
      }
    );
    return ((IIgnitable)scene.Furnace.Block).OnTryIgniteBlock(
      player.Entity,
      scene.Furnace.Pos,
      HoldSeconds
    );
  }

  private static TestPlayer Click(Scene scene) {
    TestPlayer player = scene.World.Player();
    player.Hold(BlowInRig.LitTorch(scene.World));
    ((IFillerInteractionTarget)scene.Tap.Block).OnFillerInteractStart(
      scene.World.World,
      player.Player,
      new BlockSelection { Position = scene.Furnace.Pos.Copy() },
      scene.Tap.Pos.Copy()
    );
    return player;
  }

  private static void AssertSaid(TestPlayer player, string code) =>
    player
      .ServerPlayer!.Received()
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());

  private static void DidNotSay(TestPlayer player, string code) =>
    player
      .ServerPlayer!.DidNotReceive()
      .SendIngameError(code, Arg.Any<string>(), Arg.Any<object[]>());
}

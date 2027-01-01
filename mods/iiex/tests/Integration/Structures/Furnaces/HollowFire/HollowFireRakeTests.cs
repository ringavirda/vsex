using System;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's coke bed raked with a shovel: broken as the server breaks a struck filler cell, the button
/// and the break told through the events the engine raises, and mined as the client's break loop does.</summary>
public class HollowFireRakeTests {
  private const float GravelResistance = 2.4f;
  private const float GravelSpeed = 3f;
  private const float RakeSeconds = GravelResistance / GravelSpeed;

  // What a finished fire gives back beside its bricks; a break in survival looks each of them up.
  private static readonly string[] Parts =
  [
    "iiex:cast-hollowfire-reducer",
    "iiex:cast-hollowfire-cock",
    "iiex:cast-hollowfire-nozzle",
    "iiex:cast-hollowfire-tueiron",
    "iiex:cast-hollowfire-hearthplates",
    "iiex:cast-hollowfire-upright",
    "iiex:cast-hollowfire-frame",
    "iiex:cast-hollowfire-roofplate",
    "iiex:cast-hollowfire-front",
    "iiex:cast-hollowfire-doorpost",
    "iiex:bolt",
    "game:mortar",
    "iiex:lever",
    "iiex:chain-iron",
    "game:rod-iron",
    "game:metalplate-iron",
    "game:clay-fire",
  ];

  private static readonly BlockPos Bed = HollowFireBlockTests.Origin.AddCopy(
    0,
    1,
    1
  );

  private static readonly BlockPos Opening =
    HollowFireBlockTests.Origin.AddCopy(0, 0, 1);

  private static readonly BlockPos EastLeaf =
    HollowFireBlockTests.Origin.AddCopy(1, 1, 1);

  private sealed record Scene(
    HollowFireBlockTests.Rig Rig,
    BlockBreakDelegate Breaks,
    OnEntityAction? Button
  ) {
    public BlockEntityHollowFire Fire => Rig.Fire;

    public ItemSlot Held => Rig.Player.ActiveSlot;

    public bool Stands => StandsAt(HollowFireBlockTests.Origin);

    public bool StandsAt(BlockPos origin) =>
      Rig.World.Accessor.GetBlock(origin) is BlockHollowFire;

    public BlockSelection Aim(BlockPos cell, string control) =>
      ControlAim.Selection(Rig.World.Accessor, cell, control, null);

    public void Strike(BlockPos cell, string control) =>
      Strike(Aim(cell, control));

    // The box's id is left out, as the client's packet carries its index alone.
    public void Strike(BlockSelection aim) {
      BlockSelection sent = aim.Clone();
      sent.SelectionBoxId = null;
      sent.Block = Rig.World.Accessor.GetBlock(sent.Position);
      float drops = 1f;
      EnumHandling handling = EnumHandling.PassThrough;
      Breaks(Rig.Player.ServerPlayer!, sent, ref drops, ref handling);
      Assert.Equal(EnumHandling.PassThrough, handling);
      if (Held.Itemstack is { } stack)
        stack.Collectible.OnBlockBrokenWith(
          Rig.World.World,
          Rig.Player.Entity,
          Held,
          sent
        );
      else
        sent.Block.OnBlockBroken(
          Rig.World.World,
          sent.Position,
          Rig.Player.Player
        );
    }

    public void Raise(EnumEntityAction action, bool on) {
      EnumHandling handling = EnumHandling.PassThrough;
      Button?.Invoke(action, on, ref handling);
      Assert.Equal(EnumHandling.PassThrough, handling);
    }

    public void LetGo() => Raise(EnumEntityAction.LeftMouseDown, false);

    public void TakePickaxe() {
      Item pickaxe = Rig.World.RegisterItem("game:pickaxe-iron");
      pickaxe.Tool = EnumTool.Pickaxe;
      Rig.Player.Hold(new ItemStack(pickaxe));
    }

    // The seconds the client's countdown takes on the box, or the limit when it does not end.
    public float Mine(BlockPos cell, string control, float limit = 4f) =>
      Mine(Aim(cell, control), limit);

    public float Mine(BlockSelection aim, float limit = 4f) {
      const float Step = 0.04f;
      Rig.Player.Player.CurrentBlockSelection.Returns(aim);
      Block struck = Rig.World.Accessor.GetBlock(aim.Position);
      float left = struck.GetResistance(Rig.World.Accessor, aim.Position);
      float seconds = 0f;
      for (int i = 0; left > 0f && seconds < limit; i++) {
        left = struck.OnGettingBroken(
          Rig.Player.Player,
          aim,
          Held,
          left,
          Step,
          i
        );
        seconds += Step;
      }
      return seconds;
    }
  }

  // A flued fire: its leaves shut, its cleaning door open or shut.
  private static Scene Flued(EnumGameMode mode, bool clear, int fuel = 2) {
    Scene scene = Fuelled(mode, fuel, flue: true);
    scene.Fire.ToggleWest();
    if (clear)
      scene.Fire.ToggleStopping();
    Assert.Equal(clear, scene.Fire.StoppingOut);
    return scene;
  }

  private static Scene Fuelled(
    EnumGameMode mode,
    int fuel = 2,
    bool lit = true,
    bool flue = false
  ) {
    var rig = HollowFireBlockTests.Stand();
    if (flue)
      new HollowFireSite(rig).Pay(HollowFireSite.Tools.Length);
    rig.Player.GameMode = mode;
    foreach (string part in Parts)
      if (rig.World.GetItem(new AssetLocation(part)) == null)
        rig.World.RegisterItem(part);
    rig.Fire.ToggleWest();
    for (int i = 0; i < fuel; i++)
      rig.Fire.TryAddFuel(new DummySlot(HollowFireFireTests.Coke(rig, 1)));
    if (lit)
      rig.Fire.TryLight();
    rig.World.Register(
      new Block {
        Code = new AssetLocation("game:gravel-granite"),
        BlockId = 9150,
        BlockMaterial = EnumBlockMaterial.Gravel,
        Resistance = GravelResistance,
      }
    );
    Item shovel = rig.World.RegisterItem("game:shovel-iron");
    shovel.Tool = EnumTool.Shovel;
    shovel.Durability = 100;
    shovel.DamagedBy = [EnumItemDamageSource.BlockBreaking];
    shovel.MiningSpeed = new() { [EnumBlockMaterial.Gravel] = GravelSpeed };
    rig.Player.Hold(new ItemStack(shovel));

    var sapi = Substitute.For<ICoreServerAPI>();
    BlockBreakDelegate? breaks = null;
    sapi.Event.When(e => e.BreakBlock += Arg.Any<BlockBreakDelegate>())
      .Do(call => breaks = call.Arg<BlockBreakDelegate>());
    PlayerDelegate? playing = null;
    sapi.Event.When(e => e.PlayerNowPlaying += Arg.Any<PlayerDelegate>())
      .Do(call => playing = call.Arg<PlayerDelegate>());
    OnEntityAction? button = null;
    IServerPlayer player = rig.Player.ServerPlayer!;
    player
      .When(p => p.InWorldAction += Arg.Any<OnEntityAction>())
      .Do(call => button = call.Arg<OnEntityAction>());
    new ShovelDigModSystem().StartServerSide(sapi);
    playing!(player);
    return new Scene(rig, breaks!, button);
  }

  // The client's tick with the left button of its mouse up or down. No action is raised, as none is for a mounted player.
  private static Action<bool> ClientTick(Scene scene) {
    var player = Substitute.For<IClientPlayer>();
    player.Entity.Returns(scene.Rig.Player.Entity);
    var world = Substitute.For<IClientWorldAccessor>();
    world.Player.Returns(player);
    var capi = Substitute.For<ICoreClientAPI>();
    capi.World.Returns(world);
    var mouse = new MouseButtonState();
    capi.Input.InWorldMouseButton.Returns(mouse);
    Action<float>? tick = null;
    capi.Event.RegisterGameTickListener(
        Arg.Do<Action<float>>(listener => tick = listener),
        Arg.Any<int>()
      )
      .Returns(1L);
    new ShovelDigModSystem().StartClientSide(capi);
    return held => {
      mouse.Left = held;
      tick?.Invoke(0.02f);
    };
  }

  #region Breaking

  // Fails when the rake leaves the fire lit at an empty heap, and when a break on the bed reaches the structure.
  [Theory]
  [InlineData(EnumGameMode.Survival)]
  [InlineData(EnumGameMode.Creative)]
  public void Each_strike_rakes_one_fuel_and_the_last_puts_the_fire_out(
    EnumGameMode mode
  ) {
    Scene scene = Fuelled(mode);

    scene.Strike(Bed, "fuel");
    Assert.Equal(1f, scene.Fire.Coke);
    Assert.True(scene.Fire.Lit);

    scene.Strike(Bed, "fuel");
    Assert.Equal(0f, scene.Fire.Coke);
    Assert.False(scene.Fire.Lit);

    scene.Strike(Bed, "fuel");
    Assert.True(scene.Stands);
    Assert.Equal(
      2,
      scene.Rig.World.Drops.Count(d => d.Collectible.Code.Path == "coke")
    );
  }

  // Fails when the break does not ask for the press: the hold that raked the last fuel then breaks the forge at its leaf.
  // Fails when the server does not hook the button: the forge then stands after the release too.
  [Theory]
  [InlineData(EnumGameMode.Survival)]
  [InlineData(EnumGameMode.Creative)]
  public void A_press_that_raked_breaks_nothing_until_it_is_let_go(
    EnumGameMode mode
  ) {
    Scene scene = Fuelled(mode, fuel: 1);
    scene.Strike(Bed, "fuel");
    scene.TakePickaxe();

    scene.Strike(EastLeaf, "doorE");
    Assert.True(scene.Stands);

    scene.LetGo();
    scene.Strike(EastLeaf, "doorE");
    Assert.False(scene.Stands);
  }

  // Fails when any raised action ends the press, not the left button's release alone.
  [Theory]
  [InlineData(EnumEntityAction.LeftMouseDown, true)]
  [InlineData(EnumEntityAction.RightMouseDown, false)]
  [InlineData(EnumEntityAction.Sneak, false)]
  public void Another_action_does_not_end_the_press(
    EnumEntityAction action,
    bool on
  ) {
    Scene scene = Fuelled(EnumGameMode.Creative);
    scene.Strike(Bed, "fuel");
    scene.TakePickaxe();

    scene.Raise(action, on);
    scene.Strike(EastLeaf, "doorE");

    Assert.True(scene.Stands);
  }

  // Fails when the press is kept for one forge alone: slid along two that stand abreast it breaks the second.
  [Fact]
  public void A_press_that_raked_one_forge_breaks_no_other() {
    Scene scene = Fuelled(EnumGameMode.Creative);
    BlockPos other = HollowFireBlockTests.Origin.AddCopy(6, 0, 0);
    HollowFireBlockTests.Stand(scene.Rig.World, other, BlockFacing.SOUTH);
    // The second forge's placer took the scene's player's uid.
    scene.Rig.World.AddPlayer("test", scene.Rig.Player.Player);
    scene.Strike(Bed, "fuel");
    scene.TakePickaxe();

    scene.Strike(other.AddCopy(1, 1, 1), "doorE");
    Assert.True(scene.StandsAt(other));

    scene.LetGo();
    scene.Strike(other.AddCopy(1, 1, 1), "doorE");
    Assert.False(scene.StandsAt(other));
  }

  // Fails when a shovel's break off the bed reaches the structure.
  [Theory]
  [InlineData(EnumGameMode.Survival, 2)]
  [InlineData(EnumGameMode.Survival, 0)]
  [InlineData(EnumGameMode.Creative, 2)]
  [InlineData(EnumGameMode.Creative, 0)]
  public void A_shovel_on_a_part_that_is_not_the_fuel_breaks_nothing(
    EnumGameMode mode,
    int fuel
  ) {
    Scene scene = Fuelled(mode, fuel);

    scene.Strike(EastLeaf, "doorE");
    scene.Strike(
      new BlockSelection {
        Position = HollowFireBlockTests.Origin.Copy(),
        Face = BlockFacing.NORTH,
        HitPosition = new Vec3d(0.5, 0.5, 0),
      }
    );

    Assert.True(scene.Stands);
    Assert.Equal(fuel, scene.Fire.Coke);
  }

  // Fails when the client takes the block away itself: its break off the bed reaches the structure.
  [Theory]
  [InlineData(EnumGameMode.Survival)]
  [InlineData(EnumGameMode.Creative)]
  public void The_client_keeps_a_forge_a_shovel_strikes(EnumGameMode mode) {
    Scene scene = Fuelled(mode);
    scene.Rig.World.World.Side.Returns(EnumAppSide.Client);
    BlockSelection aim = scene.Aim(EastLeaf, "doorE");
    scene.Rig.Player.Player.CurrentBlockSelection.Returns(aim);

    scene
      .Rig.World.Accessor.GetBlock(EastLeaf)
      .OnBlockBroken(scene.Rig.World.World, EastLeaf, scene.Rig.Player.Player);

    Assert.True(scene.Stands);
  }

  // Fails when a tool that is not a shovel is held off the forge too.
  [Theory]
  [InlineData(EnumGameMode.Survival)]
  [InlineData(EnumGameMode.Creative)]
  public void A_pickaxe_breaks_the_forge(EnumGameMode mode) {
    Scene scene = Fuelled(mode);
    scene.TakePickaxe();

    Assert.InRange(scene.Mine(EastLeaf, "doorE"), 0.04f, 3f);
    scene.Strike(EastLeaf, "doorE");

    Assert.False(scene.Stands);
  }

  // Fails when the press that raked a built forge holds an unbuilt one as it holds the built.
  [Fact]
  public void A_shovel_breaks_an_unbuilt_forge() {
    Scene scene = Fuelled(EnumGameMode.Creative);
    BlockPos other = HollowFireBlockTests.Origin.AddCopy(6, 0, 0);
    HollowFireBlockTests.Rig unbuilt = HollowFireBlockTests.Stand(
      scene.Rig.World,
      other,
      BlockFacing.SOUTH,
      completed: 2
    );
    Assert.False(unbuilt.Fire.IsConstructed);
    // The second forge's placer took the scene's player's uid.
    scene.Rig.World.AddPlayer("test", scene.Rig.Player.Player);
    var aim = new BlockSelection {
      Position = other,
      Face = BlockFacing.NORTH,
      HitPosition = new Vec3d(0.5, 0.5, 0),
    };
    scene.Strike(Bed, "fuel");

    Assert.InRange(scene.Mine(aim), 0.04f, 3f);
    scene.Strike(aim);

    Assert.False(scene.StandsAt(other));
    Assert.True(scene.Stands);
  }

  // Fails when the press is asked only with a shovel in the hand: the bare hand left by a worn-out one breaks the forge.
  [Theory]
  [InlineData(EnumGameMode.Survival)]
  [InlineData(EnumGameMode.Creative)]
  public void A_shovel_that_wears_out_under_the_press_leaves_the_forge(
    EnumGameMode mode
  ) {
    Scene scene = Fuelled(mode);
    scene.Held.Itemstack!.Collectible.Durability = 1;

    scene.Strike(Bed, "fuel");
    Assert.Null(scene.Held.Itemstack);
    Assert.Equal(1f, scene.Fire.Coke);

    scene.Strike(Bed, "fuel");
    scene.Strike(EastLeaf, "doorE");
    Assert.Equal(1f, scene.Fire.Coke);
    Assert.True(scene.Stands);
  }

  // Fails when the server's own ray is read before the selection the client sent.
  [Fact]
  public void The_sent_aim_goes_before_the_servers_own() {
    Scene scene = Fuelled(EnumGameMode.Creative);
    BlockSelection leaf = scene.Aim(EastLeaf, "doorE");
    scene.Rig.Player.Player.CurrentBlockSelection.Returns(leaf);

    scene.Strike(Bed, "fuel");

    Assert.Equal(1f, scene.Fire.Coke);
    Assert.True(scene.Stands);
  }

  // Fails when the claim is not asked.
  [Fact]
  public void A_claim_that_refuses_keeps_the_fuel_and_the_forge() {
    Scene scene = Fuelled(EnumGameMode.Creative);
    scene
      .Rig.World.World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(false);

    scene.Strike(Bed, "fuel");

    Assert.Equal(2f, scene.Fire.Coke);
    Assert.True(scene.Stands);
  }

  // Fails when shut leaves do not hold the rake, and when the refusal is told at every break of one press.
  [Fact]
  public void Shut_leaves_keep_the_fuel_and_the_forge() {
    Scene scene = Fuelled(EnumGameMode.Creative);
    scene.Fire.ToggleWest();

    scene.Strike(Bed, "fuel");
    scene.Strike(Bed, "fuel");

    Assert.Equal(2f, scene.Fire.Coke);
    Assert.True(scene.Stands);
    Assert.Single(
      scene.Rig.Player.ServerPlayer!.ReceivedCalls(),
      c => c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
    );
  }

  // Fails when the opening is not raked (mutant: IsRakeHit without its StoppingControl line) and when the shut leaves
  // hold the shovel off it (mutant: RakeHeldBy without StoppingOut).
  [Theory]
  [InlineData(EnumGameMode.Survival, "stopping")]
  [InlineData(EnumGameMode.Creative, "stopping")]
  [InlineData(EnumGameMode.Survival, "fuel")]
  public void A_clear_opening_rakes_the_fire_out_under_shut_leaves(
    EnumGameMode mode,
    string control
  ) {
    Scene scene = Flued(mode, clear: true);
    BlockPos cell = control == "fuel" ? Bed : Opening;

    scene.Strike(cell, control);
    Assert.Equal(1f, scene.Fire.Coke);
    Assert.True(scene.Fire.Lit);

    scene.Strike(cell, control);
    scene.Strike(cell, control);
    Assert.Equal(0f, scene.Fire.Coke);
    Assert.False(scene.Fire.Lit);
    Assert.True(scene.Stands);
  }

  // Fails when a fire without a flue keeps its cleaning door shut (mutant: ToggleStopping or StoppingOut asks HasFlue), or
  // loses blast by it (mutant: X takes StoppingOut).
  [Fact]
  public void A_fire_without_a_flue_is_raked_at_its_opening_and_keeps_its_air() {
    Scene scene = Fuelled(EnumGameMode.Survival);
    scene.Fire.ToggleWest();
    scene.Fire.MainBlast = HollowFireLayout.MaxBlast;
    float air = scene.Fire.X;
    Assert.True(air > 0f);
    Assert.Equal(
      ControlState.Shown,
      scene.Fire.StateOf(BlockEntityHollowFire.StoppingControl)
    );

    scene.Fire.ToggleStopping();
    Assert.True(scene.Fire.StoppingOut);
    Assert.Equal(air, scene.Fire.X);
    Assert.False(scene.Fire.SparksInFront);

    scene.Strike(Opening, "stopping");
    Assert.Equal(1f, scene.Fire.Coke);
    Assert.True(scene.Stands);
  }

  // Fails when the shut door is raked at (mutant: IsRakeHit true for StoppingControl whether the door is open or not).
  [Theory]
  [InlineData(EnumGameMode.Survival)]
  [InlineData(EnumGameMode.Creative)]
  public void A_shut_cleaning_door_is_not_raked_and_the_forge_stands(
    EnumGameMode mode
  ) {
    Scene scene = Flued(mode, clear: false);
    scene.Fire.ToggleWest();

    scene.Strike(Opening, "stopping");

    Assert.Equal(2f, scene.Fire.Coke);
    Assert.True(scene.Stands);
  }

  // Fails when a shovel rakes, makes progress or breaks the forge on the open leaf of the cleaning door (mutant:
  // IsRakeHit takes CleanLeafControl).
  [Theory]
  [InlineData(EnumGameMode.Survival)]
  [InlineData(EnumGameMode.Creative)]
  public void The_open_leaf_of_the_cleaning_door_is_not_raked(EnumGameMode mode) {
    Scene scene = Flued(mode, clear: true);

    Assert.Equal(4f, scene.Mine(Opening, "cleanleaf"), 0.05f);
    scene.Strike(Opening, "cleanleaf");

    Assert.Equal(2f, scene.Fire.Coke);
    Assert.True(scene.Stands);
  }

  // Fails when the rake row is left off the open cleaning opening, or shown on a shut or an empty one (mutant: the row added
  // without RakeHeldBy).
  [Theory]
  [InlineData(true, 1, true)]
  [InlineData(true, 0, false)]
  [InlineData(false, 1, false)]
  public void The_opening_hints_the_rake_while_its_door_is_open(
    bool clear,
    int fuel,
    bool hinted
  ) {
    Scene scene = Flued(EnumGameMode.Survival, clear, fuel);

    WorldInteraction[] rows = scene
      .Rig.World.Accessor.GetBlock(Opening)
      .GetPlacedBlockInteractionHelp(
        scene.Rig.World.World,
        scene.Aim(Opening, "stopping"),
        scene.Rig.Player.Player
      );

    Assert.Equal(
      hinted,
      rows.Any(r => r.ActionLangCode == "iiex:blockhelp-hollowfire-rake")
    );
  }

  #endregion

  #region Mining

  // Fails when the progress is scaled by the filler's own resistance, not by the forge's its break starts from: a rake is
  // then over in one step.
  [Fact]
  public void A_rake_takes_the_time_of_gravel() {
    Scene scene = Fuelled(EnumGameMode.Survival);

    Assert.Equal(RakeSeconds, scene.Mine(Bed, "fuel"), 0.05f);
  }

  // Fails when an empty bed or shut leaves do not stop the progress.
  [Theory]
  [InlineData(0, true)]
  [InlineData(2, false)]
  public void A_bed_that_cannot_be_raked_makes_no_progress(int fuel, bool open) {
    Scene scene = Fuelled(EnumGameMode.Survival, fuel, lit: false);
    if (!open)
      scene.Fire.ToggleWest();

    Assert.Equal(4f, scene.Mine(Bed, "fuel"), 0.05f);
  }

  // Fails when a shovel makes progress on a part that is not the fuel, which in survival ends in the break.
  [Theory]
  [InlineData(EnumGameMode.Survival, 2)]
  [InlineData(EnumGameMode.Survival, 0)]
  [InlineData(EnumGameMode.Creative, 2)]
  [InlineData(EnumGameMode.Creative, 0)]
  public void A_shovel_makes_no_progress_off_the_bed(
    EnumGameMode mode,
    int fuel
  ) {
    Scene scene = Fuelled(mode, fuel);

    Assert.Equal(4f, scene.Mine(EastLeaf, "doorE"), 0.05f);
  }

  // Fails when the progress does not ask for the press, when the client does not end it at the button's release, and when
  // the release is taken from the player's own controls or actions, which a mount leaves still.
  [Fact]
  public void A_hold_slid_from_the_bed_mines_no_leaf_until_it_is_let_go() {
    Scene scene = Fuelled(EnumGameMode.Survival);
    Action<bool> tick = ClientTick(scene);
    scene.Mine(Bed, "fuel");
    scene.TakePickaxe();

    Assert.Equal(4f, scene.Mine(EastLeaf, "doorE"), 0.05f);
    tick(true);
    Assert.Equal(4f, scene.Mine(EastLeaf, "doorE"), 0.05f);

    tick(false);
    Assert.InRange(scene.Mine(EastLeaf, "doorE"), 0.04f, 3f);
  }

  #endregion

  #region Sounds and hints

  // Fails when the shovel's sound is laid on a part that is not raked, or on a bed that cannot be.
  [Theory]
  [InlineData("fuel", 1, true)]
  [InlineData("fuel", 0, false)]
  [InlineData("doorE", 1, false)]
  public void Only_a_rake_sounds_like_gravel(
    string control,
    int fuel,
    bool gravel
  ) {
    Scene scene = Fuelled(EnumGameMode.Survival, fuel);
    BlockPos cell = control == "fuel" ? Bed : EastLeaf;
    IBlockAccessor blocks = scene.Rig.World.Accessor;

    BlockSounds sounds = blocks
      .GetBlock(cell)
      .GetSounds(blocks, scene.Aim(cell, control));

    IPlayer player = scene.Rig.Player.Player;
    foreach (
      SoundAttributes sound in new[]
      {
        sounds.GetHitSound(player),
        sounds.GetBreakSound(player),
      }
    )
      Assert.Equal(gravel, sound.Location == IiexSounds.Gravel);
  }

  // Fails when the hint is shown on a bed that cannot be raked, or is left out of one that can.
  [Theory]
  [InlineData(1, true, true)]
  [InlineData(0, true, false)]
  [InlineData(1, false, false)]
  public void The_rake_is_hinted_where_it_can_be_done(
    int fuel,
    bool open,
    bool hinted
  ) {
    Scene scene = Fuelled(EnumGameMode.Survival, fuel);
    if (!open)
      scene.Fire.ToggleWest();

    WorldInteraction[] rows = scene
      .Rig.World.Accessor.GetBlock(Bed)
      .GetPlacedBlockInteractionHelp(
        scene.Rig.World.World,
        scene.Aim(Bed, "fuel"),
        scene.Rig.Player.Player
      );

    WorldInteraction? rake = Array.Find(
      rows,
      r => r.ActionLangCode == "iiex:blockhelp-hollowfire-rake"
    );
    Assert.Equal(hinted, rake != null);
    if (rake != null)
      Assert.Equal(EnumMouseButton.Left, rake.MouseButton);
  }

  #endregion
}

using System.Linq;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Pins the shaft furnace's blow-in: it does not catch on its own, and lighting it is once per campaign.</summary>
[Collection(FurnaceConfigCollection.Name)]
public class FurnaceBlowInTests {
  #region The gate

  [Fact]
  public void A_charged_blown_furnace_that_nobody_lit_stays_dark() {
    var scene = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();

    Assert.True(
      scene.Core.StructureComplete,
      "the furnace should have completed its own structure"
    );
    Assert.False(scene.Core.BlownIn);

    bool everLit = false;
    scene.RunLive(60, s => everLit |= s.State != FurnaceState.Idle);

    Assert.False(
      everLit,
      "a furnace nobody has lit must never catch, however well charged and blown"
    );
  }

  [Fact]
  public void A_torch_through_an_open_tap_lights_it() {
    var scene = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();

    scene.BlowIn();

    Assert.True(scene.Core.BlownIn);
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0,
      "a lit furnace should catch on the next tick"
    );
    Assert.True(scene.IronTap.IsPlugged);
  }

  [Fact]
  public void A_plugged_tap_cannot_be_lit_through() {
    var scene = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();

    Assert.True(scene.IronTap.IsPlugged);
    scene.TorchIronTap();

    Assert.False(scene.Core.BlownIn);
    bool everLit = false;
    scene.RunLive(30, s => everLit |= s.State != FurnaceState.Idle);
    Assert.False(everLit);
  }

  #endregion

  #region What lighting does and does not decide

  // Fails when the torch lights a furnace whose burden stands on no carbon at all.
  [Fact]
  public void A_torch_on_a_shaft_with_no_carbon_at_its_raceway_is_refused() {
    var scene = ColdBlastFurnaceScenes.NoCokeAtTheRaceway();

    Assert.False(
      scene.Core.BlownIn,
      "a shaft with no carbon in it has nothing for the flame to catch"
    );

    bool everLit = false;
    scene.RunLive(60, s => everLit |= s.State != FurnaceState.Idle);

    Assert.False(everLit);
  }

  // Fails when the torch lights the furnace on any one column's carbon instead of every column's.
  [Fact]
  public void A_torch_with_one_raceway_column_short_of_carbon_is_refused() {
    var scene = new ColdBlastFurnaceRig(
      charge: -1,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();
    foreach (var (x, z) in scene.ColumnKeys.SkipLast(1))
      scene.LayCourseInto(
        x,
        z,
        ColdBlastFurnaceRig.UnitsPerFuelItem,
        ColdBlastFurnaceRig.UnitsPerFuelItem
      );
    scene.BlowIn();

    Assert.False(scene.Core.BlownIn);
    bool everLit = false;
    scene.RunLive(60, s => everLit |= s.State != FurnaceState.Idle);
    Assert.False(everLit, "one short column should keep the flame out");

    var (lastX, lastZ) = scene.ColumnKeys[^1];
    scene
      .LayCourseInto(
        lastX,
        lastZ,
        ColdBlastFurnaceRig.UnitsPerFuelItem,
        ColdBlastFurnaceRig.UnitsPerFuelItem
      )
      .BlowIn();
    Assert.True(scene.Core.BlownIn, "the control: every column now has fuel");
  }

  // Fails when a lit furnace goes out for lack of carbon in one column while the others still hold it.
  [Fact]
  public void A_lit_furnace_with_one_column_short_of_carbon_stays_lit() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0,
      "the furnace should have lit"
    );

    var (x, z) = scene.ColumnKeys[^1];
    var column = scene.Core.ChargeColumnAt(x, z)!;
    column.Take(column.TotalUnits);
    scene.Core.SyncChargeBlocks();

    bool wentOut = false;
    scene.RunLive(20, s => wentOut |= s.State == FurnaceState.Idle);
    Assert.False(
      wentOut,
      "a running furnace with an uneven column keeps burning"
    );
    Assert.True(scene.Core.BlownIn);
  }

  [Fact]
  public void Lighting_twice_is_refused_rather_than_repeated() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(scene.Core.BlownIn);

    Assert.False(
      scene.Core.TryLightFromTap(scene.Core.Pos),
      "an already-lit furnace should refuse a second flame"
    );
  }

  [Fact]
  public void A_hearth_cannot_be_lit_through_a_tap_because_it_has_none() {
    var puddling = new BlockEntityPuddlingFurnace();
    Assert.False(puddling.TryLightFromTap(new BlockPos(0, 16, 0)));
  }

  #endregion

  #region Once per campaign

  [Fact]
  public void Going_out_ends_the_blow_in_so_a_recharged_shaft_has_to_be_lit_again() {
    var scene = ColdBlastFurnaceScenes.StandardBurden();

    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Firing, 30) > 0,
      "the furnace should have lit"
    );
    Assert.True(
      scene.RunUntil(s => s.State == FurnaceState.Idle, 12000) > 0,
      "a chilled furnace should go out"
    );

    Assert.False(scene.Core.BlownIn);

    scene.Recharge(2 * 320);
    bool everLit = false;
    scene.RunLive(60, s => everLit |= s.State != FurnaceState.Idle);
    Assert.False(
      everLit,
      "a recharged furnace must not relight itself off a blow-in that is over"
    );
  }

  [Fact]
  public void The_blow_in_round_trips_through_the_tree() {
    var scene = ColdBlastFurnaceScenes.Complete();
    Assert.True(scene.Core.BlownIn);

    var tree = new TreeAttribute();
    scene.Core.ToTreeAttributes(tree);
    Assert.True(tree.GetBool("blownIn"));

    ColdBlastFurnaceRig reloaded = ColdBlastFurnaceScenes.Complete();
    reloaded.Core.FromTreeAttributes(tree, reloaded.World.World);
    Assert.True(reloaded.Core.BlownIn);
  }

  [Fact]
  public void A_furnace_saved_before_the_blow_in_existed_keeps_burning() {
    ColdBlastFurnaceRig scene = ColdBlastFurnaceScenes.Complete();

    var burning = new TreeAttribute();
    burning.SetInt("bfState", (int)FurnaceState.Melting);
    scene.Core.FromTreeAttributes(burning, scene.World.World);
    Assert.True(scene.Core.BlownIn);

    var dark = new TreeAttribute();
    dark.SetInt("bfState", (int)FurnaceState.Idle);
    scene.Core.FromTreeAttributes(dark, scene.World.World);
    Assert.False(scene.Core.BlownIn);
  }

  #endregion

  #region Help

  // Fails when an open tap of a formed furnace stops offering the blow-in.
  [Fact]
  public void An_open_tap_of_a_formed_furnace_offers_the_blow_in() {
    ColdBlastFurnaceRig scene = Formed();
    scene.IronTap.SetPlugged(false);
    scene.SlagTap.SetPlugged(false);

    Assert.Contains(BlowInHelp, HelpOf(scene.World, scene.IronTap));
    Assert.Contains(BlowInHelp, HelpOf(scene.World, scene.SlagTap));
  }

  // Fails when a furnace already blown in still offers the blow-in on its open taps.
  [Fact]
  public void A_lit_furnace_offers_no_blow_in() {
    ColdBlastFurnaceRig scene = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();
    scene.BlowIn();
    Assert.True(scene.Core.BlownIn);
    scene.IronTap.SetPlugged(false);
    scene.SlagTap.SetPlugged(false);

    Assert.DoesNotContain(BlowInHelp, HelpOf(scene.World, scene.IronTap));
    Assert.DoesNotContain(BlowInHelp, HelpOf(scene.World, scene.SlagTap));
  }

  // Fails when a shut tap's help stops opening with the rabble line.
  [Fact]
  public void A_plugged_tap_names_the_open_step_first() {
    ColdBlastFurnaceRig scene = Formed();
    scene.IronTap.SetPlugged(true);

    Assert.Equal(UnplugHelp, HelpOf(scene.World, scene.IronTap)[0]);
  }

  // Fails when a plugged tap of a formed furnace offers the blow-in, which the plug refuses.
  [Fact]
  public void A_plugged_tap_offers_no_blow_in() {
    ColdBlastFurnaceRig scene = Formed();
    scene.IronTap.SetPlugged(true);

    Assert.DoesNotContain(BlowInHelp, HelpOf(scene.World, scene.IronTap));
  }

  // Fails when a plugged tap offers the plug.
  [Fact]
  public void A_plugged_tap_offers_no_plug() {
    ColdBlastFurnaceRig scene = Formed();
    scene.IronTap.SetPlugged(true);

    Assert.DoesNotContain(PlugHelp, HelpOf(scene.World, scene.IronTap));
  }

  private const string BlowInHelp = "iiex:blockhelp-tap-blowin";

  private const string UnplugHelp = "iiex:blockhelp-tap-unplug";

  private const string PlugHelp = "iiex:blockhelp-tap-plug";

  private static ColdBlastFurnaceRig Formed() =>
    new(charge: 2 * 320, burden: ColdBlastFurnaceScenes.HighCoke);

  private static string[] HelpOf(TestWorld world, FurnaceTapHole tap) =>
    [
      .. ((IFillerInteractionTarget)tap.Block)
        .GetFillerInteractionHelp(
          world.World,
          new BlockSelection { Position = tap.Furnace!.Pos.Copy() },
          world.Player().Player,
          tap.Pos
        )
        .Select(h => h.ActionLangCode),
    ];

  #endregion

  #region Client side

  // Fails when the open tap takes a flame's plain click (mutant: a CanIgnite branch answering Taken in
  // FurnaceTapVerbs), so the torch is never asked and no hold lights the furnace.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_torch_click_on_an_open_tap_lights_the_furnace(bool sneak) {
    var scene = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();
    scene.IronTap.SetPlugged(false);
    scene.RunLive(2);
    BlowInRig.StandFiller(scene.World, scene.IronTap);
    Assert.False(scene.Core.BlownIn);
    var player = scene.World.Player();
    player.Hold(BlowInRig.LitTorch(scene.World));
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);

    player.Click(
      new BlockSelection {
        Position = scene.IronTap.Pos.Copy(),
        Face = BlockFacing.NORTH,
        HitPosition = new Vec3d(0.5, 0.5, 0),
      },
      sneak,
      ctrl: false,
      sprint: false,
      seconds: 3.2f,
      slices: null
    );

    Assert.True(scene.Core.BlownIn);
  }

  // Fails when the client cannot tell from the synced hearth that the charge would catch (mutant: blastPassing
  // left out of the tree), or the filler keeps the flame's click there (mutant: FireAnswers answers false).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_client_starts_the_hold_at_an_open_tap(bool cupola) {
    TestWorld world;
    BlockEntityShaftFurnace furnace;
    FurnaceTapHole tap;
    if (cupola) {
      var rig = new CupolaRig().FeedBlast().Tick(2);
      // The twin resolves its saved fuel band by code, which the rig leaves unregistered.
      rig.World.RegisterItem(CupolaRig.CokeCode);
      (world, furnace, tap) = (rig.World, rig.Furnace, rig.Furnace.IronHole);
    } else {
      var rig = new ColdBlastFurnaceRig(
        charge: 2 * 320,
        burden: ColdBlastFurnaceScenes.HighCoke
      )
        .PressuriseBlast()
        .RunLive(2);
      (world, furnace, tap) = (rig.World, rig.Core, rig.IronTap);
    }
    tap.SetPlugged(false);
    BlowInRig.StandFiller(world, tap);
    ItemStack torch = BlowInRig.LitTorch(world);
    var player = world.Player();
    player.Hold(torch);
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    var selection = new BlockSelection {
      Position = tap.Pos.Copy(),
      Face = BlockFacing.NORTH,
    };
    player.Player.CurrentBlockSelection.Returns(selection);
    ClientTwin.Stand(world, furnace, world.Accessor.GetBlockEntity(tap.Pos)!);
    IWorldAccessor client = world.ClientApi.World;
    player.Entity.World = client;
    var filler = (BlockStructureFiller)world.Accessor.GetBlock(tap.Pos);

    Assert.False(
      filler.OnBlockInteractStart(client, player.Player, selection),
      "the filler kept the flame's click"
    );
    Assert.Equal(
      EnumIgniteState.Ignitable,
      filler
        .GetInterface<IIgnitable>(client, tap.Pos)
        .OnTryIgniteBlock(player.Entity, tap.Pos, 0f)
    );
    Assert.False(furnace.BlownIn);
  }

  // Fails when the filler's own ask refuses the flame on the server (mutant: FireAnswers asks OnTryIgniteBlock on
  // either side), so one click is told twice or a click the flame never reaches is told.
  [Fact]
  public void The_filler_asking_a_refusing_tap_sends_no_line() {
    var scene = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();
    scene.IronTap.SetPlugged(false);
    BlowInRig.StandFiller(scene.World, scene.IronTap);
    var player = scene.World.Player();
    player.Hold(BlowInRig.LitTorch(scene.World));
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);
    var selection = new BlockSelection {
      Position = scene.IronTap.Pos.Copy(),
      Face = BlockFacing.NORTH,
      HitPosition = new Vec3d(0.5, 0.5, 0),
    };
    player.Player.CurrentBlockSelection.Returns(selection);
    int Lines() =>
      player
        .Player.ReceivedCalls()
        .Count(c =>
          c.GetMethodInfo().Name == nameof(IServerPlayer.SendIngameError)
        );

    Assert.False(
      scene
        .World.Accessor.GetBlock(scene.IronTap.Pos)
        .OnBlockInteractStart(scene.World.World, player.Player, selection)
    );
    Assert.Equal(0, Lines());

    player.Click(
      selection,
      sneak: false,
      ctrl: false,
      sprint: false,
      seconds: 3.2f,
      slices: null
    );

    Assert.Equal(1, Lines());
    Assert.False(scene.Core.BlownIn);
  }

  // Fails when TryBlowIn's side check is dropped and the client lights the furnace itself.
  [Fact]
  public void A_client_torch_through_an_open_tap_leaves_the_furnace_dark() {
    var scene = new ColdBlastFurnaceRig(
      charge: 2 * 320,
      burden: ColdBlastFurnaceScenes.HighCoke
    ).PressuriseBlast();
    scene.IronTap.SetPlugged(false);
    var player = scene.World.Player();
    player.Hold(BlowInRig.LitTorch(scene.World));
    player.Entity.RightHandItemSlot.Returns(player.ActiveSlot);

    ClientTwin twin = ClientTwin.Stand(scene.World, scene.Core).Single();
    Assert.False(
      ((IFillerInteractionTarget)scene.Core.Block).OnFillerInteractStart(
        scene.World.ClientApi.World,
        player.Player,
        new BlockSelection { Position = scene.Core.Pos.Copy() },
        scene.IronTap.Pos
      )
    );
    Assert.False(scene.Core.BlownIn);
    Assert.False(((BlockEntityShaftFurnace)twin.Twin).BlownIn);
  }

  #endregion
}

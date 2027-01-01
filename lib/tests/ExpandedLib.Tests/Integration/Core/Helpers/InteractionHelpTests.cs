using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.Client.NoObf;
using Xunit;

namespace ExpandedLib.Tests;

/// <summary>The interaction help is composed again for the held item as a player changes it.</summary>
[Collection("WorldState")]
public class InteractionHelpTests {
  // Stands for the game's help HUD, which the mod system finds by its type's name.
  private sealed class HudElementInteractionHelp : GuiDialog {
    public int Composed;
    public Block? Aimed;

    // Named as the game's, which the mod system reads by its name.
    private readonly DrawWorldInteractionUtil wiUtil;

    public HudElementInteractionHelp(ICoreClientAPI capi)
      : base(capi) {
      Lines = new DlgComposers(this);
      wiUtil = new DrawWorldInteractionUtil(capi, Lines, "-placedBlock");
      Lines["worldInteractionHelp-placedBlock"] = (GuiComposer)
        RuntimeHelpers.GetUninitializedObject(typeof(GuiComposer));
    }

    public DlgComposers Lines { get; }

    public override string ToggleKeyCombinationCode => null!;

    private void ComposeBlockWorldInteractionHelp() {
      Composed++;
      Aimed?.GetPlacedBlockInteractionHelp(null!, null!, null!);
    }
  }

  private static Item Tool(ICoreAPI api, string path, int id) {
    var item = new Item {
      Code = new AssetLocation("exlib", path),
      ItemId = id,
    };
    ReflectionHelpers.SetField(item, "api", api);
    return item;
  }

  private sealed class Rig {
    public readonly TestWorld World = new();
    public readonly InventoryGeneric Hotbar;
    public readonly InteractionHelpModSystem System = new();
    public readonly HudElementInteractionHelp Hud;
    public int Active;

    public ICoreClientAPI Api => World.ClientApi;

    public Rig(bool hud = true) {
      Hotbar = TestInventory.Of(World, 12, "hotbar-help");
      Item tongs = Tool(Api, "testtongs", 90);
      Hotbar[0].Itemstack = new ItemStack(tongs);
      Hud = new HudElementInteractionHelp(Api);
      Api.Gui.LoadedGuis.Returns(hud ? [Hud] : []);
      IPlayerInventoryManager manager = Api.World.Player.InventoryManager;
      manager.GetHotbarInventory().Returns(Hotbar);
      manager.ActiveHotbarSlotNumber.Returns(_ => Active);
      manager.ActiveHotbarSlot.Returns(_ => Hotbar[Active]);
      System.StartClientSide(Api);
      Api.Event.LevelFinalize += Raise.Event<Action>();
    }

    public void Select(int slot) {
      int from = Active;
      Active = slot;
      Api.Event.AfterActiveSlotChanged += Raise.Event<
        Action<ActiveSlotChangeEventArgs>
      >(new ActiveSlotChangeEventArgs(from, slot));
    }
  }

  // Fails when the method's name, or the flags it is looked up by, miss the game's own.
  [Fact]
  public void The_game_help_has_the_method_composed() {
    Type game = Type.GetType(
      "Vintagestory.Client.NoObf.HudElementInteractionHelp, VintagestoryLib",
      throwOnError: true
    )!;
    object hud = RuntimeHelpers.GetUninitializedObject(game);

    Action? compose = InteractionHelpModSystem.Composer(hud);

    Assert.NotNull(compose);
    Assert.Same(hud, compose.Target);
    Assert.Equal("ComposeBlockWorldInteractionHelp", compose.Method.Name);
    Assert.Equal(
      typeof(DrawWorldInteractionUtil),
      game.GetField(
        "wiUtil",
        BindingFlags.NonPublic | BindingFlags.Instance
      )?.FieldType
    );
  }

  // Fails when AfterActiveSlotChanged is not hooked, or a second report of one change composes again.
  [Fact]
  public void A_slot_change_composes_once() {
    var rig = new Rig();

    rig.Select(1);
    Assert.Equal(1, rig.Hud.Composed);
    rig.Hotbar[1].MarkDirty();

    Assert.Equal(1, rig.Hud.Composed);
  }

  // Fails when SlotModified is not hooked.
  [Fact]
  public void A_change_of_the_held_stack_composes_once() {
    var rig = new Rig();
    rig.Hotbar[0].Itemstack = new ItemStack(Tool(rig.Api, "testhammer", 91));

    rig.Hotbar[0].MarkDirty();

    Assert.Equal(1, rig.Hud.Composed);
  }

  // Fails when the stacks are compared without the game's ignored attributes, or the level's finalizing does not
  // remember the stack held then.
  [Fact]
  public void A_change_of_temperature_composes_nothing() {
    var rig = new Rig();
    rig.Hotbar[0]
      .Itemstack.Attributes.GetOrAddTreeAttribute("temperature")
      .SetFloat("temperature", 800);

    rig.Hotbar[0].MarkDirty();

    Assert.Equal(0, rig.Hud.Composed);
  }

  // Fails when Dispose leaves either event hooked.
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void Disposed_it_composes_nothing(bool bySlot) {
    var rig = new Rig();
    rig.System.Dispose();

    if (bySlot)
      rig.Select(1);
    else {
      rig.Hotbar[0].Itemstack = null;
      rig.Hotbar[0].MarkDirty();
    }

    Assert.Equal(0, rig.Hud.Composed);
  }

  // Fails when a help HUD that is not there is composed all the same.
  [Fact]
  public void Without_the_help_hud_a_change_does_nothing() {
    var rig = new Rig(hud: false);

    rig.Select(1);

    Assert.Equal(0, rig.Hud.Composed);
  }

  // Fails when the help of a block that throws comes out of the slot event, which ends the client: the handlers
  // after it are not reached. The game asks on a new aim only, so an exception for one held item alone is met here.
  [Fact]
  public void A_block_whose_help_throws_is_logged_and_the_event_goes_on() {
    ILogger? before = ExDefinitions.Logger;
    var log = new RecordingLogger();
    log.Expect(EnumLogType.Error, "othermod:help");
    ExDefinitions.Logger = log;
    ForeignAsk.ResetForWorld();
    try {
      var rig = new Rig();
      rig.Hud.Aimed = TestBlocks.Configure(
        new ForeignAskTests.HostileBlock(),
        "othermod:help",
        95
      );
      rig.Api.World.Player.CurrentBlockSelection.Returns(
        new BlockSelection { Block = rig.Hud.Aimed }
      );
      rig.Api.World.Player.CurrentEntitySelection.Returns(
        (EntitySelection)null!
      );
      int after = 0;
      rig.Api.Event.AfterActiveSlotChanged += _ => after++;

      rig.Select(1);
      rig.Select(0);

      Assert.Equal(2, rig.Hud.Composed);
      Assert.Equal(2, after);
      Assert.False(
        rig.Hud.Lines.ContainsKey("worldInteractionHelp-placedBlock")
      );
      Assert.Single(
        log.Errors,
        e => e.Contains("The interaction help of othermod:help")
      );
    } finally {
      ExDefinitions.Logger = before;
      ForeignAsk.ResetForWorld();
    }
  }
}

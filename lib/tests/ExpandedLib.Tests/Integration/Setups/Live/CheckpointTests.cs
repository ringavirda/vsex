using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.DevTools;
using ExpandedLib.Scenarios;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.Common;
using Vintagestory.Server;
using Xunit;

namespace ExpandedLib.Tests.Scenarios.Live;

/// <summary>What a checkpoint holds beside the world, when one is written and which stay.</summary>
public class CheckpointTests {
  private const string Pack =
    """{ pack: { scope: "all", gathered: { "game:stone": 9 } } }""";

  private static T Unbuilt<T>() =>
    (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

  private sealed class Held {
    public LiveFixture Fixture { get; } = new();
    public ScenarioPlayer Player { get; }
    public EntityPlayer Body { get; }
    public InventoryGeneric Hotbar { get; }
    public InventoryGeneric Backpack { get; }
    public ScenarioContext Context => Fixture.Context;

    public Held(int backpackSlots = 6) {
      TestWorld test = Fixture.Test;
      test.Api.ModLoader.Returns(Substitute.For<IModLoader>());
      Body = new EntityPlayer { World = test.World, Api = test.Api };
      var data = Unbuilt<ServerWorldPlayerData>();
      data.EntityPlayer = Body;
      ReflectionHelpers.SetField(data, "PlayerUID", ScenarioPlayer.Uid);
      var server = Unbuilt<ServerPlayer>();
      ReflectionHelpers.SetField(server, "worlddata", data);
      Body.WatchedAttributes.SetString("playerUID", ScenarioPlayer.Uid);
      test.World.PlayerByUid(ScenarioPlayer.Uid).Returns(server);
      Hotbar = new InventoryGeneric(
        12,
        "hotbar-" + ScenarioPlayer.Uid,
        test.Api
      );
      Backpack = new InventoryGeneric(
        backpackSlots,
        "backpack-" + ScenarioPlayer.Uid,
        test.Api
      );
      var manager = Unbuilt<ServerPlayerInventoryManager>();
      manager.player = server;
      manager.Inventories =
        new Vintagestory.API.Datastructures.OrderedDictionary<
          string,
          InventoryBase
        > {
          [Hotbar.InventoryID] = Hotbar,
          [Backpack.InventoryID] = Backpack,
        };
      ReflectionHelpers.SetField(server, "inventoryMgr", manager);
      Player = Unbuilt<ScenarioPlayer>();
      ReflectionHelpers.SetField(Player, "_data", data);
      ReflectionHelpers.SetField(Player, "_kept", new KeptOffHand());
      ReflectionHelpers.SetField(Player, "<Player>k__BackingField", server);
      Context.Player = Player;
      Context.Pack = SetupPack.Start(
        LiveFixture.Case("[]", Pack).Model,
        _ => null
      );
    }
  }

  private static string Cells(IEnumerable<BlockPos> cells) =>
    string.Join(" ", cells.Select(c => $"{c.X},{c.Y},{c.Z}").Order());

  /// <summary>Fails when a name, a pack count, a stack of the hand, the off hand or a backpack, the
  /// active slot, the position or a kept off hand does not come back from what was written.</summary>
  [Fact]
  public void What_a_case_holds_comes_back_from_what_was_written() {
    var was = new Held();
    var item = new Item { Code = new AssetLocation("test:tongs"), ItemId = 7 };
    was.Fixture.Test.World.GetItem(item.Code).Returns(item);
    var cell = new BlockPos(101, 50, 102);
    was.Context.Setup.Place(
      "a",
      new SetupPlacement(cell, [cell, cell.UpCopy()], null)
    );
    was.Context.Placed.Add(cell);
    was.Context.Granted.Add("game:stick");
    was.Context.Pack!.Give("game:stone", 2);
    was.Hotbar[3].Itemstack = new ItemStack(item, 2);
    was.Hotbar[3].Itemstack.Attributes.SetString("metal", "iron");
    was.Hotbar[11].Itemstack = new ItemStack(item);
    was.Backpack[5].Itemstack = new ItemStack(was.Fixture.Stone, 4);
    was.Player.Player.ActiveSlot = 3;
    was.Body.ServerPos.SetPos(12.5, 50, 13.5);
    was.Body.ServerPos.Yaw = 1.5f;
    was.Player.KeepOffhand(() => { });

    JObject written = ScenarioFrom.Parse(
      HeldState.Write(was.Context).ToString()
    );
    var now = new Held();
    now.Fixture.Test.World.GetItem(item.Code).Returns(item);
    HeldState.Read(written, now.Context);

    SetupPlacement placed = now
      .Context.Setup.AllPlaced.Single(p => p.Key == "a")
      .Value;
    Assert.Equal(
      ("101,50,102", "101,50,102 101,51,102"),
      (Cells([placed.Cell]), Cells(placed.Cells))
    );
    Assert.Equal("101,50,102", Cells(now.Context.Placed));
    Assert.Contains("game:stick", now.Context.Granted);
    Assert.Equal(11, now.Context.Pack!.Held("game:stone"));
    Assert.Equal(
      ("test:tongs", 2, "iron"),
      (
        now.Hotbar[3].Itemstack.Collectible.Code.ToString(),
        now.Hotbar[3].StackSize,
        now.Hotbar[3].Itemstack.Attributes.GetString("metal")
      )
    );
    Assert.Equal(
      "test:tongs",
      now.Hotbar[11].Itemstack.Collectible.Code.ToString()
    );
    Assert.Equal(4, now.Backpack[5].StackSize);
    Assert.Equal(3, now.Player.Player.InventoryManager.ActiveHotbarSlotNumber);
    Assert.Equal(
      (12.5, 50.0, 13.5, 1.5f),
      (
        now.Body.ServerPos.X,
        now.Body.ServerPos.Y,
        now.Body.ServerPos.Z,
        now.Body.ServerPos.Yaw
      )
    );
    Assert.Null(now.Player.LentOffhand);
  }

  /// <summary>Fails when a stack in a slot the player no longer has is dropped without a word.</summary>
  [Fact]
  public void A_stack_in_a_missing_slot_is_refused_by_name() {
    var was = new Held();
    was.Backpack[5].Itemstack = new ItemStack(was.Fixture.Stone);
    JObject written = HeldState.Write(was.Context);

    var e = Assert.Throws<InvalidOperationException>(() =>
      HeldState.Read(written, new Held(backpackSlots: 4).Context)
    );

    Assert.Equal("the player's backpack has no slot 5.", e.Message);
  }

  /// <summary>One text and its hashes, which the tests of <c>Get-ScenarioFileHashes</c> read
  /// too.</summary>
  private const string HashedText =
    """{"setup":"x","mods":[],"seconds":6,"pack":{"scope":"all","ends":{}},"config":{"m":{"Level":7}},"record":{},"steps":[{"wait":1},{"say":"2024-01-01T00:00:00Z"}]}""";

  /// <summary>Fails when the hashes differ from the ones exmod computes: a late key or
  /// <c>pack.ends</c> counted in the head, a date string rewritten.</summary>
  [Fact]
  public void A_file_is_hashed_by_its_head_and_each_step() {
    var file = new ScenarioFileHashes(HashedText);

    Assert.Equal(HeadHash, file.Head);
    Assert.Equal([FirstHash, SecondHash], file.Steps);
  }

  private const string HeadHash =
    "45903E8FBCE1E5ABF509A482CFEFDBB1A4F00E91C541CBCE3B7A869EA2FC59C4";
  private const string FirstHash =
    "29F1481A6112C652A58E8C909973078FA5BAF85558F2F7BAD5B32ADACB536FBF";
  private const string SecondHash =
    "5C069AD381D170E07DE53A60B972C53237BF351CB23CE4FBF3E289353C1374A9";

  private sealed class Store : IWorldStore {
    public void Save() { }

    public void Copy(string path) => File.WriteAllText(path, "world");

    public void Dispose() { }
  }

  private sealed class Case : IDisposable {
    private int _count;

    public double Clock { get; set; }

    public string Folder { get; } =
      Path.Combine(
        Path.GetTempPath(),
        "exlib-checkpoints-" + Guid.NewGuid().ToString("N")
      );

    public ScenarioCheckpoints Start(bool keep = false) =>
      new(
        Folder,
        60,
        new Store(),
        () => Clock,
        () => 0,
        _ => new JObject {
          ["written"] = (++_count).ToString("D6", CultureInfo.InvariantCulture),
        },
        _ => { },
        keep
      );

    public string Kept =>
      string.Join(
        " ",
        Directory
          .GetDirectories(Folder)
          .Select(d => int.Parse(Path.GetFileName(d)["step-".Length..]))
          .Order()
      );

    public void Dispose() {
      if (Directory.Exists(Folder))
        Directory.Delete(Folder, true);
    }
  }

  /// <summary>Fails when one is written before the interval is over, or when more or fewer than the
  /// newest three and the last of each 600 s stay.</summary>
  [Fact]
  public void The_newest_three_stay_and_the_last_of_each_span() {
    using var run = new Case();
    using ScenarioCheckpoints checkpoints = run.Start();
    run.Clock = 59;
    checkpoints.Before(1);
    Assert.False(Directory.Exists(run.Folder));

    // One every 200 s: seconds 200 to 1600, steps 2 to 9.
    for (int step = 2; step <= 9; step++) {
      run.Clock += step == 2 ? 141 : 200;
      checkpoints.Before(step);
    }

    Assert.Equal("3 6 7 8 9", run.Kept);
  }

  /// <summary>Fails when a whole run keeps the setup's earlier checkpoints, or a run from one drops
  /// them.</summary>
  [Fact]
  public void A_whole_run_empties_the_setups_folder_and_a_run_from_a_checkpoint_does_not() {
    using var run = new Case();
    Directory.CreateDirectory(Path.Combine(run.Folder, "step-4"));

    run.Start(keep: true).Dispose();
    Assert.Equal("4", run.Kept);
    run.Start().Dispose();

    Assert.False(Directory.Exists(run.Folder));
  }
}

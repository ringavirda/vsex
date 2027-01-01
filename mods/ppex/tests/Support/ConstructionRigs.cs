using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Testing;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Xunit;

namespace PipesAndPowerExpanded.Tests;

/// <summary>Structures built stage by stage from their shipped JSON; a path is under
/// <see cref="ModTree.Root"/>.</summary>
internal static class ConstructionRigs {
  internal const string Pump = "ppex/assets/ppex/blocktypes/mpfluidpump.json";

  internal static JArray Stages(string path) {
    JToken root = JToken.Parse(
      File.ReadAllText(Path.Combine(ModTree.Root, path))
    );
    return (JArray)Properties(root)["stages"]!;
  }

  private static JObject Properties(JToken root) =>
    (JObject)
      root["entityBehaviors"]!.First(b =>
        (string?)b["name"] == "ExRightClickConstructable"
      )["properties"]!;

  /// <summary>
  /// One structure placed from <c>path</c> in a <see cref="TestWorld"/> whose registry holds the
  /// variants of one wood and one metal the two structures take, plus the iron support beam. The
  /// block entity is a bare host unless <c>makeEntity</c> supplies the production one. The host's
  /// code is the JSON <c>code</c> in <c>domain</c>, the game's when it is null.
  /// </summary>
  internal sealed class Rig {
    private readonly TestWorld _world = new();
    private readonly List<CollectibleObject> _collectibles = [];
    private readonly List<ItemSlot> _hotbar = [];
    private readonly IPlayer _player;
    private readonly EntityPlayer _agent;
    private readonly JArray _stages;
    private readonly string _metal;
    private int _nextBlockId = 100;
    private readonly BlockEntity _entity;

    public ExRightClickConstructable Behavior { get; }
    public List<ItemStack> Drops => _world.Drops;

    /// <summary>The world the structure stands in.</summary>
    public TestWorld World => _world;

    public Rig(
      string path,
      string wood = "oak",
      Func<BlockEntity>? makeEntity = null,
      string metal = "iron",
      string? domain = null
    ) {
      JToken root = JToken.Parse(
        File.ReadAllText(Path.Combine(ModTree.Root, path))
      );
      _stages = Stages(path);
      _metal = metal;

      Item("game:plank-" + wood, ("wood", wood));
      Item("game:rod-" + metal, ("metal", metal));
      Item("game:metalplate-" + metal, ("metal", metal));
      Item("game:metalnailsandstrips-" + metal, ("metal", metal));
      Item("game:burnedbrick-fire");
      Block("game:supportbeam-" + wood, ("wood", wood));
      Block("game:supportbeam-tarnishedmetal-iron", ("metal", "iron"));
      Block("game:woodenaxle-ud", ("type", "ud"));
      Block(
        "ppex:pipe-straight-ns-" + metal,
        ("type", "straight"),
        ("orientation", "ns"),
        ("material", metal)
      );
      _world.World.Collectibles.Returns(_collectibles);

      var host = TestBlocks.Configure(
        new Block(),
        (domain == null ? "" : domain + ":") + (string)root["code"]! + "-north",
        1,
        ("side", "north")
      );
      host.Shape = new CompositeShape {
        Base = new AssetLocation(host.Code.Domain, "shape"),
      };
      _entity = makeEntity?.Invoke() ?? new HostEntity();
      _world.Place(new BlockPos(0, 0, 0), host, _entity).Attach(_entity);
      Behavior = new ExRightClickConstructable(_entity);
      Behavior.Initialize(_world.Api, new JsonObject(Properties(root)));
      _entity.Behaviors.Add(Behavior);

      var hotbar = Substitute.For<IInventory>();
      ((IEnumerable<ItemSlot>)hotbar)
        .GetEnumerator()
        .Returns(_ => _hotbar.GetEnumerator());
      _player = Substitute.For<IPlayer>();
      _player.InventoryManager.GetHotbarInventory().Returns(hotbar);
      _player.WorldData.CurrentGameMode.Returns(EnumGameMode.Survival);
      _agent = Substitute.For<EntityPlayer>();
      _agent.World = _world.World;
      _agent.WatchedAttributes.SetString("playerUID", "tester");
      _agent.RightHandItemSlot.Returns(new DummySlot());
      _player.Entity.Returns(_agent);
      _world.World.PlayerByUid(Arg.Any<string>()).Returns(_player);
    }

    /// <summary>
    /// The stacks <paramref name="stage"/> costs, each ingredient paid with the one registered
    /// collectible other than the metal beam its code matches once <c>{metal}</c> is filled.
    /// </summary>
    public IEnumerable<ItemStack> Bill(int stage) {
      foreach (JToken ing in _stages[stage]["requireStacks"]!) {
        var code = new AssetLocation(
          ((string)ing["code"]!).Replace("{metal}", _metal)
        );
        bool block = (string?)ing["type"] == "block";
        CollectibleObject match = _collectibles.Single(c =>
          (c is Block) == block
          && c.Code.Domain == code.Domain
          && WildcardUtil.Match(code.Path, c.Code.Path)
          && !c.Code.Path.Contains("tarnishedmetal")
        );
        yield return match is Block b
          ? new ItemStack(b, (int)ing["quantity"]!)
          : new ItemStack((Item)match, (int)ing["quantity"]!);
      }
    }

    /// <summary>Pays <paramref name="stage"/> in full from the hotbar and returns what it took.</summary>
    public List<ItemStack> Pay(int stage) {
      var bill = Bill(stage).ToList();
      Hotbar(bill);
      Assert.True(Interact(), $"stage {stage} was not accepted");
      Assert.All(
        _hotbar,
        s => Assert.True(s.Empty, $"stage {stage} left {s.Itemstack}")
      );
      return bill.Select(s => s.Clone()).ToList();
    }

    /// <summary>The stacks left in the hotbar.</summary>
    public IEnumerable<ItemStack> Held =>
      _hotbar.Where(s => !s.Empty).Select(s => s.Itemstack);

    public void Hotbar(IEnumerable<ItemStack> stacks) {
      _hotbar.Clear();
      foreach (ItemStack s in stacks)
        _hotbar.Add(new DummySlot(s.Clone()));
    }

    /// <summary>Builds from here on as a creative player holding Ctrl, who pays nothing.</summary>
    public void Creative() {
      _player.WorldData.CurrentGameMode.Returns(EnumGameMode.Creative);
      _agent.Controls.CtrlKey = true;
    }

    /// <summary>Breaks the structure through its block entity, as a survival player does.</summary>
    public void Break() => _entity.OnBlockBroken(null);

    /// <summary>The construction state as the block entity saves it.</summary>
    public TreeAttribute Save() {
      var tree = new TreeAttribute();
      Behavior.ToTreeAttributes(tree);
      return tree;
    }

    /// <summary>Loads <paramref name="tree"/> through the block entity, as a chunk load does.</summary>
    public void Load(TreeAttribute tree) =>
      _entity.FromTreeAttributes(tree, _world.World);

    /// <summary>One right click; true when it completed the next stage.</summary>
    public bool Interact() {
      int before = Completed;
      var handling = EnumHandling.PassThrough;
      Behavior.OnBlockInteractStart(
        _world.World,
        _player,
        new BlockSelection { Position = new BlockPos(0, 0, 0) },
        ref handling
      );
      return Completed == before + 1;
    }

    /// <summary>The last construction stage completed.</summary>
    public int Completed =>
      (int)
        ReflectionHelpers.GetField(
          ReflectionHelpers.GetField(Behavior, "rcc")!,
          "CurrentCompletedStage"
        )!;

    public Block Block(string code, params (string, string)[] variants) {
      var block = _collectibles
        .OfType<Block>()
        .FirstOrDefault(b => b.Code.ToString() == code);
      if (block != null)
        return block;
      block = TestBlocks.Configure(new Block(), code, _nextBlockId++, variants);
      _world.Register(block);
      Add(block);
      return block;
    }

    private void Item(string code, params (string key, string value)[] variants) {
      Item item = _world.RegisterItem(code);
      foreach (var (key, value) in variants)
        item.VariantStrict[key] = value;
      item.Variant = new RelaxedReadOnlyDictionary<string, string>(
        item.VariantStrict
      );
      Add(item);
    }

    // Stack comparison reads the collectible's api, which the game sets on load.
    private void Add(CollectibleObject collectible) {
      ReflectionHelpers.SetField(collectible, "api", _world.Api);
      _collectibles.Add(collectible);
    }
  }

  private sealed class HostEntity : BlockEntity { }
}
